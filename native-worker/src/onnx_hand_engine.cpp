#include "onnx_hand_engine.hpp"
#include "sha256_cng.hpp"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace mcs {

namespace {

bool ContainsCaseInsensitive(const std::string& haystack, const char* needle) {
    std::string h = haystack;
    std::string n = needle;
    std::transform(h.begin(), h.end(), h.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    std::transform(n.begin(), n.end(), n.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    return h.find(n) != std::string::npos;
}

} // namespace

OnnxHandEngine::OnnxHandEngine()
    : env_(ORT_LOGGING_LEVEL_ERROR, "MotionControlNativeWorker"),
      memInfo_(Ort::MemoryInfo::CreateCpu(OrtArenaAllocator, OrtMemTypeDefault)),
      anchors_(GenerateBlazePalm192Anchors()),
      palmInputBuf_(192 * 192 * 3, 0.0f),
      lmInputBuf_(224 * 224 * 3, 0.0f) {}

void OnnxHandEngine::ResetTracking() {
    trackedRois_.clear();
}

bool OnnxHandEngine::Initialize(const std::filesystem::path& modelsDir, std::string& outError) {
    const auto manifestPath = modelsDir / L"manifest.json";
    const auto palmPath = modelsDir / L"hand_detector.onnx";
    const auto lmPath = modelsDir / L"hand_landmarks_detector.onnx";

    std::vector<uint8_t> palmBytes;
    std::vector<uint8_t> lmBytes;

    const auto loadAndVerify = [&](const std::filesystem::path& path,
                                   const std::string& fileName,
                                   std::vector<uint8_t>& outBuf) -> bool {
        if (!ReadFileBytes(path, outBuf, outError)) {
            outError = "Model missing/unreadable (" + fileName + "): " + outError;
            return false;
        }
        if (std::filesystem::exists(manifestPath)) {
            std::string expectedHex, actualHex;
            if (!ReadExpectedSha256FromManifest(manifestPath, fileName, expectedHex, outError)) {
                return false;
            }
            if (!ComputeSha256Hex(outBuf, actualHex, outError)) {
                return false;
            }
            if (expectedHex != actualHex) {
                outError = "SHA-256 verification failed for " + fileName +
                           " (expected=" + expectedHex + ", actual=" + actualHex + ")";
                return false;
            }
        }
        return true;
    };

    if (!loadAndVerify(palmPath, "hand_detector.onnx", palmBytes)) return false;
    if (!loadAndVerify(lmPath, "hand_landmarks_detector.onnx", lmBytes)) return false;

    try {
        Ort::SessionOptions opts;
        opts.SetIntraOpNumThreads(2);
        opts.SetInterOpNumThreads(1);
        opts.SetGraphOptimizationLevel(GraphOptimizationLevel::ORT_ENABLE_ALL);
        opts.EnableCpuMemArena();

        palmSession_ = std::make_unique<Ort::Session>(env_, palmBytes.data(), palmBytes.size(), opts);
        landmarkSession_ = std::make_unique<Ort::Session>(env_, lmBytes.data(), lmBytes.size(), opts);

        Ort::AllocatorWithDefaultOptions alloc;

        // Inspect palm detector I/O dynamically
        palmInputName_ = palmSession_->GetInputNameAllocated(0, alloc).get();
        auto palmInShape = palmSession_->GetInputTypeInfo(0).GetTensorTypeAndShapeInfo().GetShape();
        palmInputNchw_ = (palmInShape.size() == 4 && palmInShape[1] == 3);

        palmOutputNames_.clear();
        const size_t palmOutCount = palmSession_->GetOutputCount();
        palmBoxesIdx_ = 0;
        palmScoresIdx_ = (palmOutCount > 1) ? 1 : 0;
        for (size_t i = 0; i < palmOutCount; ++i) {
            palmOutputNames_.push_back(palmSession_->GetOutputNameAllocated(i, alloc).get());
            auto sh = palmSession_->GetOutputTypeInfo(i).GetTensorTypeAndShapeInfo().GetShape();
            if (!sh.empty() && sh.back() == 18) palmBoxesIdx_ = static_cast<int>(i);
            else if (!sh.empty() && sh.back() == 1) palmScoresIdx_ = static_cast<int>(i);
        }

        // Inspect hand landmarks detector I/O dynamically
        lmInputName_ = landmarkSession_->GetInputNameAllocated(0, alloc).get();
        auto lmInShape = landmarkSession_->GetInputTypeInfo(0).GetTensorTypeAndShapeInfo().GetShape();
        lmInputNchw_ = (lmInShape.size() == 4 && lmInShape[1] == 3);

        lmOutputNames_.clear();
        const size_t lmOutCount = landmarkSession_->GetOutputCount();
        std::vector<int> idx63;
        std::vector<int> idx1;
        for (size_t i = 0; i < lmOutCount; ++i) {
            std::string name = landmarkSession_->GetOutputNameAllocated(i, alloc).get();
            lmOutputNames_.push_back(name);
            auto sh = landmarkSession_->GetOutputTypeInfo(i).GetTensorTypeAndShapeInfo().GetShape();
            const int64_t lastDim = sh.empty() ? 0 : sh.back();
            if (lastDim == 63) idx63.push_back(static_cast<int>(i));
            else if (lastDim == 1) idx1.push_back(static_cast<int>(i));
        }

        // Identify image-space landmarks (Identity, NOT Identity_3 / world)
        lmPointsIdx_ = idx63.empty() ? 0 : idx63[0];
        for (int idx : idx63) {
            if (lmOutputNames_[idx] == "Identity" || ContainsCaseInsensitive(lmOutputNames_[idx], "conv_landmarks")) {
                lmPointsIdx_ = idx;
                break;
            }
        }
        // Identify handflag (presence) & handedness
        lmPresenceIdx_ = idx1.empty() ? 1 : idx1[0];
        lmHandednessIdx_ = (idx1.size() >= 2) ? idx1[1] : lmPresenceIdx_;
        for (int idx : idx1) {
            if (lmOutputNames_[idx] == "Identity_1" || ContainsCaseInsensitive(lmOutputNames_[idx], "handflag")) {
                lmPresenceIdx_ = idx;
            } else if (lmOutputNames_[idx] == "Identity_2" || ContainsCaseInsensitive(lmOutputNames_[idx], "handedness")) {
                lmHandednessIdx_ = idx;
            }
        }
    } catch (const Ort::Exception& ex) {
        outError = std::string("ONNX Runtime initialization failed: ") + ex.what();
        return false;
    }

    ResetTracking();
    return true;
}

std::vector<PalmDetection> OnnxHandEngine::RunPalmDetector(
    const uint8_t* rgb,
    int imgW,
    int imgH,
    int maxResults,
    float& outPadX,
    float& outPadY) {
    // Letterbox RGB image to 192x192 preserving aspect ratio (centered, zero padded)
    constexpr int kS = 192;
    const float scale = std::min(static_cast<float>(kS) / static_cast<float>(imgW),
                                 static_cast<float>(kS) / static_cast<float>(imgH));
    const float scaledW = static_cast<float>(imgW) * scale;
    const float scaledH = static_cast<float>(imgH) * scale;
    const float padXPx = (static_cast<float>(kS) - scaledW) * 0.5f;
    const float padYPx = (static_cast<float>(kS) - scaledH) * 0.5f;
    outPadX = padXPx / static_cast<float>(kS);
    outPadY = padYPx / static_cast<float>(kS);

    std::fill(palmInputBuf_.begin(), palmInputBuf_.end(), 0.0f);
    for (int y = 0; y < kS; ++y) {
        const float srcY = (static_cast<float>(y) + 0.5f - padYPx) / scale - 0.5f;
        if (srcY < -0.5f || srcY > static_cast<float>(imgH) - 0.5f) continue;
        for (int x = 0; x < kS; ++x) {
            const float srcX = (static_cast<float>(x) + 0.5f - padXPx) / scale - 0.5f;
            if (srcX < -0.5f || srcX > static_cast<float>(imgW) - 0.5f) continue;
            float r = 0.0f, g = 0.0f, b = 0.0f;
            SampleRgbBilinear(rgb, imgW, imgH, srcX, srcY, r, g, b);
            if (palmInputNchw_) {
                const size_t pix = static_cast<size_t>(y) * kS + x;
                palmInputBuf_[0 * kS * kS + pix] = r;
                palmInputBuf_[1 * kS * kS + pix] = g;
                palmInputBuf_[2 * kS * kS + pix] = b;
            } else {
                const size_t base = (static_cast<size_t>(y) * kS + x) * 3;
                palmInputBuf_[base + 0] = r;
                palmInputBuf_[base + 1] = g;
                palmInputBuf_[base + 2] = b;
            }
        }
    }

    std::array<int64_t, 4> inShape = palmInputNchw_
        ? std::array<int64_t, 4>{1, 3, kS, kS}
        : std::array<int64_t, 4>{1, kS, kS, 3};

    Ort::Value inputTensor = Ort::Value::CreateTensor<float>(
        memInfo_, palmInputBuf_.data(), palmInputBuf_.size(), inShape.data(), inShape.size());

    const char* inNames[] = {palmInputName_.c_str()};
    std::vector<const char*> outNames;
    outNames.reserve(palmOutputNames_.size());
    for (const auto& s : palmOutputNames_) outNames.push_back(s.c_str());

    auto outputs = palmSession_->Run(
        Ort::RunOptions{nullptr}, inNames, &inputTensor, 1, outNames.data(), outNames.size());

    if (static_cast<int>(outputs.size()) <= std::max(palmBoxesIdx_, palmScoresIdx_)) {
        return {};
    }

    const float* boxesPtr = outputs[palmBoxesIdx_].GetTensorData<float>();
    const float* scoresPtr = outputs[palmScoresIdx_].GetTensorData<float>();
    return DecodeAndNmsPalms(boxesPtr, scoresPtr, anchors_, 0.50f, 0.30f, maxResults);
}

bool OnnxHandEngine::RunLandmarkOnRoi(
    const uint8_t* rgb,
    int imgW,
    int imgH,
    const RotatedRoi& roi,
    DetectedHandResult& outHand) {
    if (!roi.valid || roi.sizePx < 16.0f) return false;

    constexpr int kS = 224;
    const float cosR = std::cos(roi.rotationRad);
    const float sinR = std::sin(roi.rotationRad);
    const float step = roi.sizePx / static_cast<float>(kS);
    const float half = (static_cast<float>(kS) - 1.0f) * 0.5f;

    for (int y = 0; y < kS; ++y) {
        const float dy = (static_cast<float>(y) - half) * step;
        for (int x = 0; x < kS; ++x) {
            const float dx = (static_cast<float>(x) - half) * step;
            const float srcX = roi.cxPx + dx * cosR - dy * sinR;
            const float srcY = roi.cyPx + dx * sinR + dy * cosR;
            float r = 0.0f, g = 0.0f, b = 0.0f;
            SampleRgbBilinear(rgb, imgW, imgH, srcX, srcY, r, g, b);
            if (lmInputNchw_) {
                const size_t pix = static_cast<size_t>(y) * kS + x;
                lmInputBuf_[0 * kS * kS + pix] = r;
                lmInputBuf_[1 * kS * kS + pix] = g;
                lmInputBuf_[2 * kS * kS + pix] = b;
            } else {
                const size_t base = (static_cast<size_t>(y) * kS + x) * 3;
                lmInputBuf_[base + 0] = r;
                lmInputBuf_[base + 1] = g;
                lmInputBuf_[base + 2] = b;
            }
        }
    }

    std::array<int64_t, 4> inShape = lmInputNchw_
        ? std::array<int64_t, 4>{1, 3, kS, kS}
        : std::array<int64_t, 4>{1, kS, kS, 3};

    Ort::Value inputTensor = Ort::Value::CreateTensor<float>(
        memInfo_, lmInputBuf_.data(), lmInputBuf_.size(), inShape.data(), inShape.size());

    const char* inNames[] = {lmInputName_.c_str()};
    std::vector<const char*> outNames;
    outNames.reserve(lmOutputNames_.size());
    for (const auto& s : lmOutputNames_) outNames.push_back(s.c_str());

    auto outputs = landmarkSession_->Run(
        Ort::RunOptions{nullptr}, inNames, &inputTensor, 1, outNames.data(), outNames.size());

    if (static_cast<int>(outputs.size()) <= std::max({lmPointsIdx_, lmPresenceIdx_, lmHandednessIdx_})) {
        return false;
    }

    const float presence = outputs[lmPresenceIdx_].GetTensorData<float>()[0];
    if (!std::isfinite(presence) || presence < 0.50f) {
        return false;
    }

    const float handednessVal = outputs[lmHandednessIdx_].GetTensorData<float>()[0];
    const float* ptsRaw = outputs[lmPointsIdx_].GetTensorData<float>();

    outHand.presenceScore = std::clamp(presence, 0.0f, 1.0f);
    // MediaPipe handskeleton handedness convention: >= 0.5 -> "right", < 0.5 -> "left"
    if (std::isfinite(handednessVal)) {
        outHand.hand = (handednessVal >= 0.5f) ? "right" : "left";
        outHand.handednessScore = (handednessVal >= 0.5f) ? handednessVal : (1.0f - handednessVal);
    } else {
        outHand.hand = "unknown";
        outHand.handednessScore = 0.0f;
    }

    const float invImgW = 1.0f / static_cast<float>(imgW);
    const float invImgH = 1.0f / static_cast<float>(imgH);
    const float zScale = roi.sizePx * invImgW / static_cast<float>(kS);

    for (int i = 0; i < 21; ++i) {
        const float lx = ptsRaw[i * 3 + 0];
        const float ly = ptsRaw[i * 3 + 1];
        const float lz = ptsRaw[i * 3 + 2];
        const float dx = (lx - static_cast<float>(kS) * 0.5f) * step;
        const float dy = (ly - static_cast<float>(kS) * 0.5f) * step;
        const float fullX = (roi.cxPx + dx * cosR - dy * sinR) * invImgW;
        const float fullY = (roi.cyPx + dx * sinR + dy * cosR) * invImgH;
        const float fullZ = lz * zScale;
        if (!std::isfinite(fullX) || !std::isfinite(fullY) || !std::isfinite(fullZ)) {
            return false;
        }
        outHand.points[i] = {fullX, fullY, fullZ};
    }

    return true;
}

std::vector<DetectedHandResult> OnnxHandEngine::ProcessRgbFrame(
    const uint8_t* rgb,
    int width,
    int height,
    int maxHands) {
    maxHands = std::clamp(maxHands, 1, 2);
    std::vector<DetectedHandResult> results;
    std::vector<RotatedRoi> nextRois;

    // 1. Reuse previous-frame tracked ROIs for blazingly fast tracking without re-running palm detector
    if (static_cast<int>(trackedRois_.size()) == maxHands) {
        for (const auto& roi : trackedRois_) {
            DetectedHandResult hand;
            if (RunLandmarkOnRoi(rgb, width, height, roi, hand)) {
                results.push_back(hand);
                auto nextRoi = LandmarksToTrackingRoi(hand.points, width, height);
                if (nextRoi.valid) nextRois.push_back(nextRoi);
            }
        }
        if (static_cast<int>(results.size()) == maxHands) {
            trackedRois_ = std::move(nextRois);
            return results;
        }
    }

    // 2. Run Stage 1 BlazePalm detector to acquire/re-acquire hands
    results.clear();
    nextRois.clear();
    float padX = 0.0f, padY = 0.0f;
    auto palms = RunPalmDetector(rgb, width, height, maxHands, padX, padY);
    for (const auto& palm : palms) {
        auto roi = PalmToHandRoi(palm, width, height, padX, padY);
        DetectedHandResult hand;
        if (RunLandmarkOnRoi(rgb, width, height, roi, hand)) {
            results.push_back(hand);
            auto nextRoi = LandmarksToTrackingRoi(hand.points, width, height);
            if (nextRoi.valid) nextRois.push_back(nextRoi);
        }
    }

    trackedRois_ = std::move(nextRois);
    return results;
}

bool OnnxHandEngine::SelfCheck(std::string& outSummary, std::string& outError) {
    try {
        std::vector<uint8_t> dummy(640 * 480 * 3, 64);
        float padX = 0.0f, padY = 0.0f;
        (void)RunPalmDetector(dummy.data(), 640, 480, 1, padX, padY);
        RotatedRoi centerRoi{320.0f, 240.0f, 224.0f, 0.0f, true};
        DetectedHandResult dummyHand;
        (void)RunLandmarkOnRoi(dummy.data(), 640, 480, centerRoi, dummyHand);
        outSummary = "SELF_CHECK_OK:hand_detector.onnx+hand_landmarks_detector.onnx:ORT_CPU_VERIFIED";
        return true;
    } catch (const std::exception& ex) {
        outError = std::string("ONNX self-check inference failed: ") + ex.what();
        return false;
    }
}

} // namespace mcs
