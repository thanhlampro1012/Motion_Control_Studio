#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <vector>

namespace mcs {

constexpr float kPi = 3.14159265358979323846f;

struct Anchor2D {
    float cx;
    float cy;
};

struct PalmDetection {
    float score = 0.0f;
    float cx = 0.0f;
    float cy = 0.0f;
    float w = 0.0f;
    float h = 0.0f;
    std::array<float, 14> kps{}; // 7 keypoints (x, y) in normalized [0..1] letterboxed 192x192 space
};

struct RotatedRoi {
    float cxPx = 0.0f;
    float cyPx = 0.0f;
    float sizePx = 0.0f;
    float rotationRad = 0.0f;
    bool valid = false;
};

struct Landmark3D {
    float x = 0.0f;
    float y = 0.0f;
    float z = 0.0f;
};

inline float Sigmoid(float x) {
    if (x >= 0.0f) {
        const float z = std::exp(-x);
        return 1.0f / (1.0f + z);
    }
    const float z = std::exp(x);
    return z / (1.0f + z);
}

inline float NormalizeAngleRad(float angle) {
    return angle - 2.0f * kPi * std::floor((angle + kPi) / (2.0f * kPi));
}

// Official MediaPipe palmdetector_full_192x192 anchor layout:
// Stride 8 -> 24x24 grid * 2 anchors = 1152; Stride 16 -> 12x12 grid * 6 anchors = 864; Total = 2016.
inline std::vector<Anchor2D> GenerateBlazePalm192Anchors() {
    std::vector<Anchor2D> anchors;
    anchors.reserve(2016);

    const auto emitLayer = [&](int gridSize, int anchorsPerCell) {
        for (int y = 0; y < gridSize; ++y) {
            const float cy = (static_cast<float>(y) + 0.5f) / static_cast<float>(gridSize);
            for (int x = 0; x < gridSize; ++x) {
                const float cx = (static_cast<float>(x) + 0.5f) / static_cast<float>(gridSize);
                for (int a = 0; a < anchorsPerCell; ++a) {
                    anchors.push_back({cx, cy});
                }
            }
        }
    };

    emitLayer(24, 2);
    emitLayer(12, 6);
    return anchors;
}

inline float ComputeIoU(const PalmDetection& a, const PalmDetection& b) {
    const float ax1 = a.cx - a.w * 0.5f, ay1 = a.cy - a.h * 0.5f;
    const float ax2 = a.cx + a.w * 0.5f, ay2 = a.cy + a.h * 0.5f;
    const float bx1 = b.cx - b.w * 0.5f, by1 = b.cy - b.h * 0.5f;
    const float bx2 = b.cx + b.w * 0.5f, by2 = b.cy + b.h * 0.5f;

    const float ix1 = std::max(ax1, bx1), iy1 = std::max(ay1, by1);
    const float ix2 = std::min(ax2, bx2), iy2 = std::min(ay2, by2);
    const float iw = std::max(0.0f, ix2 - ix1);
    const float ih = std::max(0.0f, iy2 - iy1);
    const float inter = iw * ih;
    const float areaA = std::max(0.0f, a.w * a.h);
    const float areaB = std::max(0.0f, b.w * b.h);
    const float denom = areaA + areaB - inter;
    return denom > 1e-6f ? (inter / denom) : 0.0f;
}

inline std::vector<PalmDetection> DecodeAndNmsPalms(
    const float* boxesRaw,
    const float* scoresRaw,
    const std::vector<Anchor2D>& anchors,
    float scoreThreshold = 0.50f,
    float iouThreshold = 0.30f,
    int maxResults = 2) {
    std::vector<PalmDetection> candidates;
    const size_t n = anchors.size();
    for (size_t i = 0; i < n; ++i) {
        const float score = Sigmoid(scoresRaw[i]);
        if (score < scoreThreshold) continue;

        const float* r = boxesRaw + i * 18;
        PalmDetection d;
        d.score = score;
        d.cx = anchors[i].cx + r[0] / 192.0f;
        d.cy = anchors[i].cy + r[1] / 192.0f;
        d.w = r[2] / 192.0f;
        d.h = r[3] / 192.0f;
        for (int k = 0; k < 7; ++k) {
            d.kps[k * 2 + 0] = anchors[i].cx + r[4 + k * 2 + 0] / 192.0f;
            d.kps[k * 2 + 1] = anchors[i].cy + r[4 + k * 2 + 1] / 192.0f;
        }
        candidates.push_back(d);
    }

    std::sort(candidates.begin(), candidates.end(),
              [](const PalmDetection& a, const PalmDetection& b) { return a.score > b.score; });

    std::vector<PalmDetection> kept;
    std::vector<bool> suppressed(candidates.size(), false);
    for (size_t i = 0; i < candidates.size() && static_cast<int>(kept.size()) < maxResults; ++i) {
        if (suppressed[i]) continue;
        // Weighted NMS cluster merge (matches MediaPipe NonMaxSuppressionCalculator weighted mode)
        float totalW = 0.0f;
        PalmDetection merged{};
        merged.score = candidates[i].score;
        for (size_t j = i; j < candidates.size(); ++j) {
            if (suppressed[j]) continue;
            if (j == i || ComputeIoU(candidates[i], candidates[j]) >= iouThreshold) {
                suppressed[j] = true;
                const float w = candidates[j].score;
                totalW += w;
                merged.cx += candidates[j].cx * w;
                merged.cy += candidates[j].cy * w;
                merged.w += candidates[j].w * w;
                merged.h += candidates[j].h * w;
                for (int k = 0; k < 14; ++k) merged.kps[k] += candidates[j].kps[k] * w;
            }
        }
        if (totalW > 1e-6f) {
            merged.cx /= totalW;
            merged.cy /= totalW;
            merged.w /= totalW;
            merged.h /= totalW;
            for (int k = 0; k < 14; ++k) merged.kps[k] /= totalW;
        }
        kept.push_back(merged);
    }
    return kept;
}

// Converts a letterboxed 192x192 palm detection back to full-frame pixel RotatedRoi for the 224x224 landmark model.
inline RotatedRoi PalmToHandRoi(
    const PalmDetection& d,
    int imgW,
    int imgH,
    float padXNorm,
    float padYNorm) {
    const float scaleX = 1.0f / std::max(1e-5f, 1.0f - 2.0f * padXNorm);
    const float scaleY = 1.0f / std::max(1e-5f, 1.0f - 2.0f * padYNorm);

    const auto unpadX = [&](float x) { return (x - padXNorm) * scaleX * static_cast<float>(imgW); };
    const auto unpadY = [&](float y) { return (y - padYNorm) * scaleY * static_cast<float>(imgH); };

    const float cxPx = unpadX(d.cx);
    const float cyPx = unpadY(d.cy);
    const float boxW = d.w * scaleX * static_cast<float>(imgW);
    const float boxH = d.h * scaleY * static_cast<float>(imgH);

    // Keypoint 0 = wrist center, Keypoint 2 = middle finger MCP
    const float x0 = unpadX(d.kps[0]), y0 = unpadY(d.kps[1]);
    const float x2 = unpadX(d.kps[4]), y2 = unpadY(d.kps[5]);
    const float rot = NormalizeAngleRad(kPi * 0.5f - std::atan2(-(y2 - y0), x2 - x0));

    const float baseSize = std::max(boxW, boxH);
    const float shiftY = -0.5f * baseSize;
    const float roiCx = cxPx - shiftY * std::sin(rot);
    const float roiCy = cyPx + shiftY * std::cos(rot);
    const float roiSize = std::max(32.0f, baseSize * 2.6f);

    return {roiCx, roiCy, roiSize, rot, true};
}

// Computes next-frame tracking ROI directly from previous frame's 21 landmarks (matches MediaPipe HandLandmarksToRoi).
inline RotatedRoi LandmarksToTrackingRoi(const std::array<Landmark3D, 21>& lms, int imgW, int imgH) {
    float minX = 1e9f, minY = 1e9f, maxX = -1e9f, maxY = -1e9f;
    for (const auto& pt : lms) {
        const float px = pt.x * static_cast<float>(imgW);
        const float py = pt.y * static_cast<float>(imgH);
        minX = std::min(minX, px);
        minY = std::min(minY, py);
        maxX = std::max(maxX, px);
        maxY = std::max(maxY, py);
    }
    const float w = maxX - minX;
    const float h = maxY - minY;
    if (w < 12.0f || h < 12.0f) return {};

    // Wrist (0) to middle MCP (9) defines upright hand axis
    const float x0 = lms[0].x * static_cast<float>(imgW);
    const float y0 = lms[0].y * static_cast<float>(imgH);
    const float x9 = lms[9].x * static_cast<float>(imgW);
    const float y9 = lms[9].y * static_cast<float>(imgH);
    const float rot = NormalizeAngleRad(kPi * 0.5f - std::atan2(-(y9 - y0), x9 - x0));

    const float baseSize = std::max(w, h);
    const float cx = (minX + maxX) * 0.5f;
    const float cy = (minY + maxY) * 0.5f;
    const float shiftY = -0.1f * baseSize;
    return {
        cx - shiftY * std::sin(rot),
        cy + shiftY * std::cos(rot),
        std::max(40.0f, baseSize * 2.0f),
        rot,
        true
    };
}

// Samples RGB24 image with bilinear interpolation into [0..1] float channels.
inline void SampleRgbBilinear(
    const uint8_t* rgb,
    int imgW,
    int imgH,
    float fx,
    float fy,
    float& outR,
    float& outG,
    float& outB) {
    if (fx < 0.0f || fy < 0.0f || fx >= static_cast<float>(imgW - 1) || fy >= static_cast<float>(imgH - 1)) {
        const int cx = std::clamp(static_cast<int>(std::lround(fx)), 0, imgW - 1);
        const int cy = std::clamp(static_cast<int>(std::lround(fy)), 0, imgH - 1);
        if (fx < -0.5f || fy < -0.5f || fx > static_cast<float>(imgW) - 0.5f || fy > static_cast<float>(imgH) - 0.5f) {
            outR = outG = outB = 0.0f;
            return;
        }
        const uint8_t* p = rgb + (cy * imgW + cx) * 3;
        outR = p[0] * (1.0f / 255.0f);
        outG = p[1] * (1.0f / 255.0f);
        outB = p[2] * (1.0f / 255.0f);
        return;
    }

    const int x0 = static_cast<int>(fx);
    const int y0 = static_cast<int>(fy);
    const float dx = fx - static_cast<float>(x0);
    const float dy = fy - static_cast<float>(y0);
    const float w00 = (1.0f - dx) * (1.0f - dy);
    const float w10 = dx * (1.0f - dy);
    const float w01 = (1.0f - dx) * dy;
    const float w11 = dx * dy;

    const uint8_t* p00 = rgb + (y0 * imgW + x0) * 3;
    const uint8_t* p10 = p00 + 3;
    const uint8_t* p01 = p00 + imgW * 3;
    const uint8_t* p11 = p01 + 3;

    constexpr float inv = 1.0f / 255.0f;
    outR = (p00[0] * w00 + p10[0] * w10 + p01[0] * w01 + p11[0] * w11) * inv;
    outG = (p00[1] * w00 + p10[1] * w10 + p01[1] * w01 + p11[1] * w11) * inv;
    outB = (p00[2] * w00 + p10[2] * w10 + p01[2] * w01 + p11[2] * w11) * inv;
}

// Computes mean Rec.601 luminance [0..255] and optionally applies gentle in-RAM low-light gamma boost.
inline double ComputeLumaAndOptionalBoost(std::vector<uint8_t>& rgb, int width, int height, bool enableLowLightBoost) {
    if (rgb.empty() || width <= 0 || height <= 0) return 128.0;
    const size_t totalPixels = static_cast<size_t>(width) * static_cast<size_t>(height);
    const size_t step = std::max<size_t>(1, totalPixels / 2048);
    double sumLuma = 0.0;
    size_t count = 0;
    for (size_t i = 0; i < totalPixels; i += step) {
        const uint8_t* p = rgb.data() + i * 3;
        sumLuma += 0.299 * p[0] + 0.587 * p[1] + 0.114 * p[2];
        ++count;
    }
    const double meanLuma = count > 0 ? (sumLuma / static_cast<double>(count)) : 128.0;

    if (enableLowLightBoost && meanLuma < 72.0) {
        // Gentle LUT gamma lift (gamma ~ 0.65) in RAM — zero OpenCV needed, <0.2ms on 640x480
        std::array<uint8_t, 256> lut{};
        const double gamma = meanLuma < 45.0 ? 0.58 : 0.72;
        for (int v = 0; v < 256; ++v) {
            const double norm = static_cast<double>(v) / 255.0;
            const int lifted = static_cast<int>(std::lround(std::pow(norm, gamma) * 255.0));
            lut[v] = static_cast<uint8_t>(std::clamp(lifted, 0, 255));
        }
        for (uint8_t& c : rgb) {
            c = lut[c];
        }
    }
    return meanLuma;
}

} // namespace mcs
