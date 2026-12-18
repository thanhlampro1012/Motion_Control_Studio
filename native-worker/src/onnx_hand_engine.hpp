#pragma once

#include "blazepalm_math.hpp"

#include <onnxruntime_cxx_api.h>

#include <array>
#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

namespace mcs {

struct DetectedHandResult {
    std::array<Landmark3D, 21> points{};
    std::string hand = "unknown"; // "right" | "left" | "unknown"
    float handednessScore = 0.0f;
    float presenceScore = 0.0f;
};

class OnnxHandEngine {
public:
    OnnxHandEngine();
    ~OnnxHandEngine() = default;

    // Verifies SHA-256 against manifest.json, loads both ONNX models strictly from RAM buffers (UTF-16 safe).
    bool Initialize(const std::filesystem::path& modelsDir, std::string& outError);

    // Runs real 2-stage (BlazePalm 192x192 + HandLandmarker 224x224) CPU inference on RGB24 frame.
    // Returns 0..maxHands detected hands in normalized [0..1] full-frame coordinates.
    std::vector<DetectedHandResult> ProcessRgbFrame(
        const uint8_t* rgb,
        int width,
        int height,
        int maxHands);

    // Clears ROI tracking state (e.g. when camera restarts).
    void ResetTracking();

    // Runs warm-up verification on dummy frame and verifies output tensor integrity.
    bool SelfCheck(std::string& outSummary, std::string& outError);

private:
    bool RunLandmarkOnRoi(
        const uint8_t* rgb,
        int imgW,
        int imgH,
        const RotatedRoi& roi,
        DetectedHandResult& outHand);

    std::vector<PalmDetection> RunPalmDetector(
        const uint8_t* rgb,
        int imgW,
        int imgH,
        int maxResults,
        float& outPadX,
        float& outPadY);

    Ort::Env env_;
    Ort::MemoryInfo memInfo_;
    std::unique_ptr<Ort::Session> palmSession_;
    std::unique_ptr<Ort::Session> landmarkSession_;

    std::string palmInputName_;
    std::vector<std::string> palmOutputNames_;
    bool palmInputNchw_ = false;
    int palmBoxesIdx_ = 0;
    int palmScoresIdx_ = 1;

    std::string lmInputName_;
    std::vector<std::string> lmOutputNames_;
    bool lmInputNchw_ = false;
    int lmPointsIdx_ = 0;
    int lmPresenceIdx_ = 1;
    int lmHandednessIdx_ = 2;

    std::vector<Anchor2D> anchors_;
    std::vector<float> palmInputBuf_;
    std::vector<float> lmInputBuf_;
    std::vector<RotatedRoi> trackedRois_;
};

} // namespace mcs
