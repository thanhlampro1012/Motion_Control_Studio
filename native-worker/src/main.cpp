#include "blazepalm_math.hpp"
#include "camera_mf.hpp"
#include "onnx_hand_engine.hpp"

#include <windows.h>
#include <fcntl.h>
#include <io.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <condition_variable>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <iostream>
#include <mutex>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

namespace {

std::mutex g_stdoutMutex;
std::atomic<bool> g_stopRequested{false};
std::atomic<bool> g_startReceived{false};

struct StartConfig {
    std::string session;
    DWORD parentPid = 0;
    int cameraIndex = 0;
    std::string stableId;
    int width = 640;
    int height = 480;
    int fps = 15;
    std::string preferredHand = "right";
    bool twoHands = false;
    bool lowLightBoost = true;
};

StartConfig g_startCfg;
std::mutex g_startMutex;
std::condition_variable g_startCv;

std::string EscapeJson(const std::string& s) {
    std::string out;
    out.reserve(s.size() + 8);
    for (char c : s) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (static_cast<unsigned char>(c) >= 0x20) out.push_back(c);
                break;
        }
    }
    return out;
}

void EmitJsonLine(const std::string& line) {
    std::lock_guard<std::mutex> lk(g_stdoutMutex);
    std::fwrite(line.data(), 1, line.size(), stdout);
    std::fputc('\n', stdout);
    std::fflush(stdout);
}

// Lightweight zero-dep JSON field extractors for strict stdio JSONL v1 commands (start, ping, stop)
bool ExtractJsonString(const std::string& json, const std::string& key, std::string& outVal) {
    const std::string token = "\"" + key + "\"";
    auto pos = json.find(token);
    if (pos == std::string::npos) return false;
    auto colon = json.find(':', pos + token.size());
    if (colon == std::string::npos) return false;
    auto p = colon + 1;
    while (p < json.size() && (json[p] == ' ' || json[p] == '\t')) ++p;
    if (p >= json.size() || json[p] != '"') return false;
    ++p;
    std::string val;
    while (p < json.size() && json[p] != '"') {
        if (json[p] == '\\' && p + 1 < json.size()) {
            ++p;
            val.push_back(json[p++]);
        } else {
            val.push_back(json[p++]);
        }
    }
    outVal = val;
    return true;
}

bool ExtractJsonInt64(const std::string& json, const std::string& key, int64_t& outVal) {
    const std::string token = "\"" + key + "\"";
    auto pos = json.find(token);
    if (pos == std::string::npos) return false;
    auto colon = json.find(':', pos + token.size());
    if (colon == std::string::npos) return false;
    auto p = colon + 1;
    while (p < json.size() && (json[p] == ' ' || json[p] == '\t')) ++p;
    if (p >= json.size()) return false;
    char* endPtr = nullptr;
    long long v = std::strtoll(json.c_str() + p, &endPtr, 10);
    if (endPtr == json.c_str() + p) return false;
    outVal = static_cast<int64_t>(v);
    return true;
}

bool ExtractJsonBool(const std::string& json, const std::string& key, bool& outVal) {
    const std::string token = "\"" + key + "\"";
    auto pos = json.find(token);
    if (pos == std::string::npos) return false;
    auto colon = json.find(':', pos + token.size());
    if (colon == std::string::npos) return false;
    auto p = colon + 1;
    while (p < json.size() && (json[p] == ' ' || json[p] == '\t')) ++p;
    if (json.compare(p, 4, "true") == 0) { outVal = true; return true; }
    if (json.compare(p, 5, "false") == 0) { outVal = false; return true; }
    return false;
}

std::filesystem::path ResolveModelsDir() {
    wchar_t exePath[MAX_PATH] = {};
    GetModuleFileNameW(nullptr, exePath, MAX_PATH);
    auto exeDir = std::filesystem::path(exePath).parent_path();
    auto direct = exeDir / L"models";
    if (std::filesystem::exists(direct / L"hand_detector.onnx")) return direct;
    // Dev layout: native-worker/build/Release/motion_worker_native.exe -> native-worker/models/
    auto devModels = exeDir.parent_path().parent_path() / L"models";
    if (std::filesystem::exists(devModels / L"hand_detector.onnx")) return devModels;
    return direct;
}

std::string FormatPointsArray(const std::array<mcs::Landmark3D, 21>& pts) {
    std::string out = "[";
    out.reserve(512);
    char buf[64];
    for (int i = 0; i < 21; ++i) {
        if (i > 0) out.push_back(',');
        std::snprintf(buf, sizeof(buf), "[%.5f,%.5f,%.5f]", pts[i].x, pts[i].y, pts[i].z);
        out += buf;
    }
    out.push_back(']');
    return out;
}

void EmitError(const std::string& session, const std::string& code, const std::string& message) {
    std::ostringstream oss;
    oss << "{\"v\":1,\"type\":\"error\",\"session\":\"" << EscapeJson(session)
        << "\",\"code\":\"" << EscapeJson(code)
        << "\",\"message\":\"" << EscapeJson(message) << "\"}";
    EmitJsonLine(oss.str());
}

void EmitReady(const std::string& session, int w, int h, double fps) {
    char buf[256];
    std::snprintf(buf, sizeof(buf),
        "{\"v\":1,\"type\":\"ready\",\"session\":\"%s\",\"width\":%d,\"height\":%d,\"fps\":%.1f}",
        EscapeJson(session).c_str(), w, h, fps);
    EmitJsonLine(buf);
}

void EmitHeartbeat(const std::string& session, int64_t seq, double tMs) {
    char buf[256];
    std::snprintf(buf, sizeof(buf),
        "{\"v\":1,\"type\":\"heartbeat\",\"session\":\"%s\",\"seq\":%lld,\"tMs\":%.3f}",
        EscapeJson(session).c_str(), static_cast<long long>(seq), tMs);
    EmitJsonLine(buf);
}

void EmitStopped(const std::string& session) {
    std::ostringstream oss;
    oss << "{\"v\":1,\"type\":\"stopped\",\"session\":\"" << EscapeJson(session) << "\"}";
    EmitJsonLine(oss.str());
}

void StartParentWatchdog(DWORD parentPid) {
    if (parentPid == 0) return;
    std::thread([parentPid] {
        HANDLE hParent = OpenProcess(SYNCHRONIZE, FALSE, parentPid);
        if (!hParent) return;
        while (!g_stopRequested.load()) {
            DWORD waitRes = WaitForSingleObject(hParent, 250);
            if (waitRes == WAIT_OBJECT_0) {
                g_stopRequested.store(true);
                g_startCv.notify_all();
                break;
            }
        }
        CloseHandle(hParent);
    }).detach();
}

void StartStdinReader() {
    std::thread([] {
        std::string line;
        while (std::getline(std::cin, line)) {
            if (!line.empty() && line.back() == '\r') line.pop_back();
            if (line.empty()) continue;

            std::string type;
            if (!ExtractJsonString(line, "type", type)) continue;

            if (type == "ping") {
                const double recvMs = mcs::MonotonicNowMs();
                std::string sess;
                int64_t pingId = 0;
                ExtractJsonString(line, "session", sess);
                ExtractJsonInt64(line, "pingId", pingId);
                const double sendMs = mcs::MonotonicNowMs();
                char buf[320];
                std::snprintf(buf, sizeof(buf),
                    "{\"v\":1,\"type\":\"pong\",\"session\":\"%s\",\"pingId\":%lld,\"workerRecvMs\":%.3f,\"workerSendMs\":%.3f}",
                    EscapeJson(sess).c_str(), static_cast<long long>(pingId), recvMs, sendMs);
                EmitJsonLine(buf);
            } else if (type == "stop") {
                g_stopRequested.store(true);
                g_startCv.notify_all();
                break;
            } else if (type == "start") {
                StartConfig cfg;
                ExtractJsonString(line, "session", cfg.session);
                int64_t tmp = 0;
                if (ExtractJsonInt64(line, "parentPid", tmp) && tmp > 0) cfg.parentPid = static_cast<DWORD>(tmp);
                if (ExtractJsonInt64(line, "index", tmp)) cfg.cameraIndex = static_cast<int>(tmp);
                ExtractJsonString(line, "stableId", cfg.stableId);
                if (ExtractJsonInt64(line, "width", tmp) && tmp >= 160) cfg.width = static_cast<int>(tmp);
                if (ExtractJsonInt64(line, "height", tmp) && tmp >= 120) cfg.height = static_cast<int>(tmp);
                if (ExtractJsonInt64(line, "fps", tmp) && tmp >= 5) cfg.fps = static_cast<int>(tmp);
                ExtractJsonString(line, "hand", cfg.preferredHand);
                ExtractJsonBool(line, "twoHands", cfg.twoHands);
                ExtractJsonBool(line, "lowLightBoost", cfg.lowLightBoost);
                {
                    std::lock_guard<std::mutex> lk(g_startMutex);
                    g_startCfg = cfg;
                    g_startReceived.store(true);
                }
                g_startCv.notify_all();
            }
        }
        // Stdin closed by parent -> fail-closed exit immediately
        g_stopRequested.store(true);
        g_startCv.notify_all();
    }).detach();
}

int RunSyntheticSmokeMode() {
    StartStdinReader();
    {
        std::unique_lock<std::mutex> lk(g_startMutex);
        g_startCv.wait_for(lk, std::chrono::seconds(5), [] { return g_startReceived.load() || g_stopRequested.load(); });
    }
    if (g_stopRequested.load() || !g_startReceived.load()) return 0;

    StartConfig cfg;
    {
        std::lock_guard<std::mutex> lk(g_startMutex);
        cfg = g_startCfg;
    }
    StartParentWatchdog(cfg.parentPid);
    EmitReady(cfg.session, cfg.width, cfg.height, static_cast<double>(cfg.fps));

    // Deterministic synthetic 21-point open-palm + right-swipe cycle (matching RealSubprocessIntegrationTests)
    int64_t seq = 0;
    double lastHb = mcs::MonotonicNowMs();
    int tick = 0;
    while (!g_stopRequested.load()) {
        const double now = mcs::MonotonicNowMs();
        if (now - lastHb >= 500.0) {
            EmitHeartbeat(cfg.session, ++seq, now);
            lastHb = now;
        }

        const int phase = tick % 26;
        const float cx = (phase < 10) ? 0.45f : (phase < 18 ? 0.45f + 0.045f * (phase - 9) : 0.45f);
        const float rawCx = 1.0f - cx;
        const float cy = 0.55f;
        const float s = 0.22f;
        std::array<mcs::Landmark3D, 21> pts{};
        pts[0] = {rawCx, cy + 0.42f * s, 0.0f};
        pts[1] = {rawCx - 0.22f * s, cy + 0.24f * s, -0.01f};
        pts[2] = {rawCx - 0.30f * s, cy + 0.06f * s, -0.01f};
        pts[4] = {rawCx - 0.65f * s, cy - 0.35f * s, -0.02f};
        pts[3] = {(pts[2].x + pts[4].x) * 0.5f, (pts[2].y + pts[4].y) * 0.5f, -0.015f};
        const float mcpX[4] = {-0.20f, -0.06f, 0.08f, 0.22f};
        const float mcpY[4] = {-0.18f, -0.22f, -0.20f, -0.15f};
        const float ext[4] = {1.0f, 1.05f, 0.98f, 0.88f};
        for (int f = 0; f < 4; ++f) {
            int b = 5 + f * 4;
            float mx = rawCx + mcpX[f] * s;
            float my = cy + mcpY[f] * s;
            pts[b + 0] = {mx, my, 0.0f};
            pts[b + 1] = {mx, my - 0.24f * s, -0.005f};
            pts[b + 2] = {mx, my - 0.50f * ext[f] * s, -0.01f};
            pts[b + 3] = {mx, my - 0.78f * ext[f] * s, -0.015f};
        }

        char header[256];
        std::snprintf(header, sizeof(header),
            "{\"v\":1,\"type\":\"result\",\"session\":\"%s\",\"seq\":%lld,\"tMs\":%.3f,\"captureAgeMs\":8.0,\"hand\":\"right\",\"handednessScore\":0.98,\"luma\":132.0,\"points\":",
            EscapeJson(cfg.session).c_str(), static_cast<long long>(++seq), now);
        std::string line = std::string(header) + FormatPointsArray(pts) + "}";
        EmitJsonLine(line);
        ++tick;
        std::this_thread::sleep_for(std::chrono::milliseconds(55));
    }

    EmitStopped(cfg.session);
    return 0;
}

} // namespace

int wmain(int argc, wchar_t* argv[]) {
    _setmode(_fileno(stdout), _O_BINARY);
    _setmode(_fileno(stdin), _O_BINARY);
    setvbuf(stdout, nullptr, _IONBF, 0);

    bool selfCheckMode = false;
    bool syntheticSmokeMode = false;
    bool benchmarkDummyMode = false;
    for (int i = 1; i < argc; ++i) {
        if (wcscmp(argv[i], L"--self-check") == 0) selfCheckMode = true;
        else if (wcscmp(argv[i], L"--synthetic-smoke") == 0) syntheticSmokeMode = true;
        else if (wcscmp(argv[i], L"--benchmark-dummy") == 0) benchmarkDummyMode = true;
    }

    if (syntheticSmokeMode) {
        return RunSyntheticSmokeMode();
    }

    const auto modelsDir = ResolveModelsDir();
    mcs::OnnxHandEngine engine;
    std::string initErr;

    if (selfCheckMode || benchmarkDummyMode) {
        if (!engine.Initialize(modelsDir, initErr)) {
            std::cerr << "SELF_CHECK_FAILED: " << initErr << "\n";
            return 2;
        }
        std::string summary, checkErr;
        if (!engine.SelfCheck(summary, checkErr)) {
            std::cerr << "SELF_CHECK_FAILED: " << checkErr << "\n";
            return 3;
        }
        if (benchmarkDummyMode) {
            std::vector<uint8_t> dummy(640 * 480 * 3, 96);
            std::vector<double> times;
            times.reserve(15);
            for (int r = 0; r < 15; ++r) {
                const double t0 = mcs::MonotonicNowMs();
                (void)engine.ProcessRgbFrame(dummy.data(), 640, 480, 1);
                times.push_back(mcs::MonotonicNowMs() - t0);
            }
            std::sort(times.begin(), times.end());
            std::printf("%s|MEDIAN_CPU_MS=%.2f\n", summary.c_str(), times[times.size() / 2]);
            return 0;
        }
        std::printf("%s\n", summary.c_str());
        return 0;
    }

    // Standard production stdio JSONL v1 mode
    StartStdinReader();
    {
        std::unique_lock<std::mutex> lk(g_startMutex);
        g_startCv.wait_for(lk, std::chrono::seconds(8), [] { return g_startReceived.load() || g_stopRequested.load(); });
    }
    if (g_stopRequested.load() || !g_startReceived.load()) return 0;

    StartConfig cfg;
    {
        std::lock_guard<std::mutex> lk(g_startMutex);
        cfg = g_startCfg;
    }
    StartParentWatchdog(cfg.parentPid);

    if (!engine.Initialize(modelsDir, initErr)) {
        EmitError(cfg.session, "MODEL_LOAD_FAILED", initErr);
        EmitStopped(cfg.session);
        return 2;
    }

    mcs::MediaFoundationCamera camera;
    std::string camErrCode, camErrMsg;
    if (!camera.Start(cfg.cameraIndex, cfg.stableId, cfg.width, cfg.height, cfg.fps, camErrCode, camErrMsg)) {
        EmitError(cfg.session, camErrCode, camErrMsg);
        EmitStopped(cfg.session);
        return 3;
    }

    const int baseFps = std::clamp(cfg.fps, 10, 30);
    int currentFps = baseFps;
    EmitReady(cfg.session, camera.ActualWidth(), camera.ActualHeight(), static_cast<double>(currentFps));

    int64_t seq = 0;
    uint64_t lastFrameSeq = 0;
    double lastHeartbeatMs = mcs::MonotonicNowMs();
    double nextProcessMs = lastHeartbeatMs;
    int slowStreak = 0;
    int fastStreak = 0;

    mcs::CapturedFrame frame;
    while (!g_stopRequested.load()) {
        std::string rtCode, rtMsg;
        if (camera.HasRuntimeError(rtCode, rtMsg)) {
            EmitError(cfg.session, rtCode, rtMsg);
            break;
        }

        const double nowPre = mcs::MonotonicNowMs();
        if (nowPre - lastHeartbeatMs >= 500.0) {
            EmitHeartbeat(cfg.session, ++seq, nowPre);
            lastHeartbeatMs = nowPre;
        }

        const double intervalMs = 1000.0 / static_cast<double>(currentFps);
        const int waitBudget = std::clamp(static_cast<int>(nextProcessMs - nowPre), 10, 120);
        if (!camera.WaitNextFrame(frame, lastFrameSeq, waitBudget)) {
            continue;
        }
        lastFrameSeq = frame.frameSeq;

        const double tProcStart = mcs::MonotonicNowMs();
        const double luma = mcs::ComputeLumaAndOptionalBoost(frame.rgb, frame.width, frame.height, cfg.lowLightBoost);
        auto hands = engine.ProcessRgbFrame(frame.rgb.data(), frame.width, frame.height, cfg.twoHands ? 2 : 1);
        const double tProcEnd = mcs::MonotonicNowMs();
        const double procMs = tProcEnd - tProcStart;
        const double captureAgeMs = std::max(0.0, tProcEnd - frame.captureMonotonicMs);

        // Adaptive FPS hysteresis (drops smoothly under heavy CPU load, restores when cool)
        if (procMs > intervalMs * 0.85) {
            ++slowStreak;
            fastStreak = 0;
            if (slowStreak >= 6 && currentFps > 10) {
                currentFps = std::max(10, currentFps - 2);
                slowStreak = 0;
            }
        } else if (procMs < intervalMs * 0.45) {
            ++fastStreak;
            slowStreak = 0;
            if (fastStreak >= 20 && currentFps < baseFps) {
                currentFps = std::min(baseFps, currentFps + 1);
                fastStreak = 0;
            }
        }

        // Select preferred hand primary if two hands present
        int primaryIdx = 0;
        if (hands.size() >= 2 && !cfg.preferredHand.empty()) {
            if (hands[1].hand == cfg.preferredHand && hands[0].hand != cfg.preferredHand) {
                primaryIdx = 1;
            }
        }

        std::string line;
        line.reserve(1400);
        char hdr[320];
        if (hands.empty()) {
            std::snprintf(hdr, sizeof(hdr),
                "{\"v\":1,\"type\":\"result\",\"session\":\"%s\",\"seq\":%lld,\"tMs\":%.3f,\"captureAgeMs\":%.2f,\"hand\":null,\"luma\":%.1f,\"points\":[]}",
                EscapeJson(cfg.session).c_str(), static_cast<long long>(++seq), tProcEnd, captureAgeMs, luma);
            line = hdr;
        } else {
            const auto& h0 = hands[primaryIdx];
            std::snprintf(hdr, sizeof(hdr),
                "{\"v\":1,\"type\":\"result\",\"session\":\"%s\",\"seq\":%lld,\"tMs\":%.3f,\"captureAgeMs\":%.2f,\"hand\":\"%s\",\"handednessScore\":%.4f,\"luma\":%.1f,\"points\":",
                EscapeJson(cfg.session).c_str(), static_cast<long long>(++seq), tProcEnd, captureAgeMs,
                EscapeJson(h0.hand).c_str(), h0.handednessScore, luma);
            line = hdr + FormatPointsArray(h0.points);
            if (cfg.twoHands && hands.size() >= 2) {
                const auto& h1 = hands[primaryIdx == 0 ? 1 : 0];
                line += ",\"secondPoints\":" + FormatPointsArray(h1.points);
            }
            line.push_back('}');
        }

        EmitJsonLine(line);
        nextProcessMs = tProcEnd + (1000.0 / static_cast<double>(currentFps));
    }

    camera.Stop();
    EmitStopped(cfg.session);
    return 0;
}
