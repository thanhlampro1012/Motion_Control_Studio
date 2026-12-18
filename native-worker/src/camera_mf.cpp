#include "camera_mf.hpp"

#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <wrl/client.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstring>

using Microsoft::WRL::ComPtr;

namespace mcs {

double MonotonicNowMs() {
    static LARGE_INTEGER freq = [] {
        LARGE_INTEGER f{};
        QueryPerformanceFrequency(&f);
        return f;
    }();
    LARGE_INTEGER now{};
    QueryPerformanceCounter(&now);
    return (static_cast<double>(now.QuadPart) * 1000.0) / static_cast<double>(freq.QuadPart);
}

namespace {

std::string WideToUtf8(const wchar_t* wstr) {
    if (!wstr || !wstr[0]) return {};
    int needed = WideCharToMultiByte(CP_UTF8, 0, wstr, -1, nullptr, 0, nullptr, nullptr);
    if (needed <= 1) return {};
    std::string out(static_cast<size_t>(needed - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wstr, -1, out.data(), needed, nullptr, nullptr);
    return out;
}

bool ContainsInsensitive(const std::string& a, const std::string& b) {
    if (b.empty()) return false;
    std::string la = a, lb = b;
    std::transform(la.begin(), la.end(), la.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    std::transform(lb.begin(), lb.end(), lb.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    return la.find(lb) != std::string::npos;
}

} // namespace

bool MediaFoundationCamera::Start(
    int cameraIndex,
    const std::string& stableId,
    int requestedWidth,
    int requestedHeight,
    int requestedFps,
    std::string& outErrorCode,
    std::string& outErrorMessage) {
    Stop();
    stopRequested_.store(false);
    {
        std::lock_guard<std::mutex> lk(startMutex_);
        startCompleted_ = false;
        startSucceeded_ = false;
        startErrorCode_.clear();
        startErrorMsg_.clear();
    }
    {
        std::lock_guard<std::mutex> lk(frameMutex_);
        latestFrame_ = {};
        runtimeError_ = false;
        runtimeErrorCode_.clear();
        runtimeErrorMsg_.clear();
    }

    captureThread_ = std::thread(
        &MediaFoundationCamera::CaptureLoop, this, cameraIndex, stableId, requestedWidth, requestedHeight, requestedFps);

    std::unique_lock<std::mutex> lk(startMutex_);
    startCv_.wait_for(lk, std::chrono::seconds(6), [this] { return startCompleted_; });
    if (!startCompleted_ || !startSucceeded_) {
        outErrorCode = startErrorCode_.empty() ? "CAMERA_OPEN_FAILED" : startErrorCode_;
        outErrorMessage = startErrorMsg_.empty() ? "Timed out opening webcam via Media Foundation." : startErrorMsg_;
        Stop();
        return false;
    }
    return true;
}

void MediaFoundationCamera::Stop() {
    stopRequested_.store(true);
    frameCv_.notify_all();
    if (captureThread_.joinable()) {
        captureThread_.join();
    }
    running_.store(false);
}

bool MediaFoundationCamera::WaitNextFrame(CapturedFrame& outFrame, uint64_t lastSeenSeq, int timeoutMs) {
    std::unique_lock<std::mutex> lk(frameMutex_);
    const bool ready = frameCv_.wait_for(lk, std::chrono::milliseconds(timeoutMs), [&] {
        return stopRequested_.load() || runtimeError_ || latestFrame_.frameSeq > lastSeenSeq;
    });
    if (!ready || stopRequested_.load() || runtimeError_ || latestFrame_.frameSeq <= lastSeenSeq) {
        return false;
    }
    outFrame = latestFrame_;
    return true;
}

bool MediaFoundationCamera::HasRuntimeError(std::string& outCode, std::string& outMsg) {
    std::lock_guard<std::mutex> lk(frameMutex_);
    if (!runtimeError_) return false;
    outCode = runtimeErrorCode_;
    outMsg = runtimeErrorMsg_;
    return true;
}

void MediaFoundationCamera::CaptureLoop(int cameraIndex, std::string stableId, int reqW, int reqH, int reqFps) {
    const auto failStart = [&](const char* code, const std::string& msg) {
        std::lock_guard<std::mutex> lk(startMutex_);
        startErrorCode_ = code;
        startErrorMsg_ = msg;
        startSucceeded_ = false;
        startCompleted_ = true;
        startCv_.notify_all();
    };

    HRESULT hrCom = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool comInited = SUCCEEDED(hrCom);
    HRESULT hrMf = MFStartup(MF_VERSION, MFSTARTUP_NOSOCKET);
    if (FAILED(hrMf)) {
        failStart("CAMERA_OPEN_FAILED", "MFStartup failed.");
        if (comInited) CoUninitialize();
        return;
    }

    ComPtr<IMFAttributes> enumAttrs;
    IMFActivate** devices = nullptr;
    UINT32 count = 0;

    HRESULT hr = MFCreateAttributes(&enumAttrs, 1);
    if (SUCCEEDED(hr)) {
        hr = enumAttrs->SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID);
    }
    if (SUCCEEDED(hr)) {
        hr = MFEnumDeviceSources(enumAttrs.Get(), &devices, &count);
    }

    if (FAILED(hr) || count == 0) {
        if (devices) CoTaskMemFree(devices);
        failStart("CAMERA_NOT_FOUND", "No webcam device detected via Windows Media Foundation.");
        MFShutdown();
        if (comInited) CoUninitialize();
        return;
    }

    // Match by stableId first (Windows PnP symbolic link), then fall back to cameraIndex
    UINT32 chosen = (cameraIndex >= 0 && static_cast<UINT32>(cameraIndex) < count)
        ? static_cast<UINT32>(cameraIndex)
        : 0;
    if (!stableId.empty()) {
        for (UINT32 i = 0; i < count; ++i) {
            WCHAR* sym = nullptr;
            UINT32 symLen = 0;
            if (SUCCEEDED(devices[i]->GetAllocatedString(
                    MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK, &sym, &symLen)) && sym) {
                std::string symUtf8 = WideToUtf8(sym);
                CoTaskMemFree(sym);
                if (symUtf8 == stableId || ContainsInsensitive(symUtf8, stableId)) {
                    chosen = i;
                    break;
                }
            }
        }
    }

    ComPtr<IMFMediaSource> source;
    hr = devices[chosen]->ActivateObject(IID_PPV_ARGS(&source));
    for (UINT32 i = 0; i < count; ++i) devices[i]->Release();
    CoTaskMemFree(devices);

    if (FAILED(hr) || !source) {
        const char* errCode = (hr == E_ACCESSDENIED) ? "CAMERA_PERMISSION_DENIED" : "CAMERA_BUSY";
        failStart(errCode, "Failed to activate webcam device (may be in use or permission denied).");
        MFShutdown();
        if (comInited) CoUninitialize();
        return;
    }

    ComPtr<IMFAttributes> readerAttrs;
    MFCreateAttributes(&readerAttrs, 2);
    readerAttrs->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, TRUE);
    readerAttrs->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, TRUE);

    ComPtr<IMFSourceReader> reader;
    hr = MFCreateSourceReaderFromMediaSource(source.Get(), readerAttrs.Get(), &reader);
    if (FAILED(hr) || !reader) {
        source->Shutdown();
        failStart("CAMERA_BUSY", "Failed to create Media Foundation source reader.");
        MFShutdown();
        if (comInited) CoUninitialize();
        return;
    }

    // Pick closest native resolution >= reqW x reqH, then request RGB32 output via video processor
    ComPtr<IMFMediaType> outType;
    MFCreateMediaType(&outType);
    outType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    outType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32);
    MFSetAttributeSize(outType.Get(), MF_MT_FRAME_SIZE, static_cast<UINT32>(reqW), static_cast<UINT32>(reqH));
    hr = reader->SetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, outType.Get());
    if (FAILED(hr)) {
        // Fallback: ask for RGB32 at webcam's native resolution
        ComPtr<IMFMediaType> fallbackType;
        MFCreateMediaType(&fallbackType);
        fallbackType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
        fallbackType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32);
        hr = reader->SetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, fallbackType.Get());
    }

    if (FAILED(hr)) {
        reader.Reset();
        source->Shutdown();
        failStart("CAMERA_OPEN_FAILED", "Webcam does not support RGB32 video conversion.");
        MFShutdown();
        if (comInited) CoUninitialize();
        return;
    }

    ComPtr<IMFMediaType> currentType;
    UINT32 frameW = static_cast<UINT32>(reqW);
    UINT32 frameH = static_cast<UINT32>(reqH);
    LONG defaultStride = static_cast<LONG>(frameW * 4);
    if (SUCCEEDED(reader->GetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), &currentType)) && currentType) {
        MFGetAttributeSize(currentType.Get(), MF_MT_FRAME_SIZE, &frameW, &frameH);
        UINT32 strideRaw = 0;
        if (SUCCEEDED(currentType->GetUINT32(MF_MT_DEFAULT_STRIDE, &strideRaw))) {
            defaultStride = static_cast<LONG>(strideRaw);
        } else {
            defaultStride = static_cast<LONG>(frameW * 4);
        }
    }

    actualWidth_.store(static_cast<int>(frameW));
    actualHeight_.store(static_cast<int>(frameH));
    actualFps_.store(static_cast<double>(std::clamp(reqFps, 10, 30)));
    running_.store(true);

    {
        std::lock_guard<std::mutex> lk(startMutex_);
        startSucceeded_ = true;
        startCompleted_ = true;
        startCv_.notify_all();
    }

    uint64_t seq = 0;
    std::vector<uint8_t> rgbScratch(static_cast<size_t>(frameW) * frameH * 3);

    while (!stopRequested_.load()) {
        DWORD streamIdx = 0, flags = 0;
        LONGLONG timestamp = 0;
        ComPtr<IMFSample> sample;
        hr = reader->ReadSample(
            static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM),
            0, &streamIdx, &flags, &timestamp, &sample);

        if (stopRequested_.load()) break;
        if (FAILED(hr) || (flags & MF_SOURCE_READERF_ENDOFSTREAM)) {
            std::lock_guard<std::mutex> lk(frameMutex_);
            runtimeError_ = true;
            runtimeErrorCode_ = "CAMERA_DISCONNECTED";
            runtimeErrorMsg_ = "Webcam stream disconnected or ended unexpectedly.";
            frameCv_.notify_all();
            break;
        }
        if (!sample) continue;

        ComPtr<IMFMediaBuffer> buf;
        if (FAILED(sample->ConvertToContiguousBuffer(&buf)) || !buf) continue;

        BYTE* dataPtr = nullptr;
        DWORD maxLen = 0, curLen = 0;
        if (FAILED(buf->Lock(&dataPtr, &maxLen, &curLen)) || !dataPtr) continue;

        const double capMs = MonotonicNowMs();
        const int w = static_cast<int>(frameW);
        const int h = static_cast<int>(frameH);
        const bool bottomUp = defaultStride < 0;
        const size_t absStride = static_cast<size_t>(std::abs(defaultStride));
        if (curLen >= absStride * static_cast<size_t>(h)) {
            for (int y = 0; y < h; ++y) {
                const int srcRowIdx = bottomUp ? (h - 1 - y) : y;
                const BYTE* srcRow = dataPtr + static_cast<size_t>(srcRowIdx) * absStride;
                uint8_t* dstRow = rgbScratch.data() + static_cast<size_t>(y) * static_cast<size_t>(w) * 3;
                for (int x = 0; x < w; ++x) {
                    // RGB32 in Media Foundation is B, G, R, X
                    dstRow[x * 3 + 0] = srcRow[x * 4 + 2];
                    dstRow[x * 3 + 1] = srcRow[x * 4 + 1];
                    dstRow[x * 3 + 2] = srcRow[x * 4 + 0];
                }
            }

            {
                std::lock_guard<std::mutex> lk(frameMutex_);
                latestFrame_.rgb = rgbScratch;
                latestFrame_.width = w;
                latestFrame_.height = h;
                latestFrame_.captureMonotonicMs = capMs;
                latestFrame_.frameSeq = ++seq;
            }
            frameCv_.notify_one();
        }
        buf->Unlock();
    }

    reader.Reset();
    source->Shutdown();
    source.Reset();
    MFShutdown();
    if (comInited) CoUninitialize();
}

} // namespace mcs
