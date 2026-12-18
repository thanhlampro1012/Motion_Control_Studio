#pragma once

#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace mcs {

struct CapturedFrame {
    std::vector<uint8_t> rgb;
    int width = 0;
    int height = 0;
    double captureMonotonicMs = 0.0;
    uint64_t frameSeq = 0;
};

// Non-admin Windows Media Foundation webcam capture with strict latest-frame slot = 1
// (never queues stale frames; immediately releases IMFSourceReader & hardware on Stop).
class MediaFoundationCamera {
public:
    MediaFoundationCamera() = default;
    ~MediaFoundationCamera() { Stop(); }

    MediaFoundationCamera(const MediaFoundationCamera&) = delete;
    MediaFoundationCamera& operator=(const MediaFoundationCamera&) = delete;

    bool Start(
        int cameraIndex,
        const std::string& stableId,
        int requestedWidth,
        int requestedHeight,
        int requestedFps,
        std::string& outErrorCode,
        std::string& outErrorMessage);

    void Stop();

    bool WaitNextFrame(CapturedFrame& outFrame, uint64_t lastSeenSeq, int timeoutMs);

    int ActualWidth() const { return actualWidth_.load(); }
    int ActualHeight() const { return actualHeight_.load(); }
    double ActualFps() const { return actualFps_.load(); }
    bool HasRuntimeError(std::string& outCode, std::string& outMsg);

private:
    void CaptureLoop(int cameraIndex, std::string stableId, int reqW, int reqH, int reqFps);

    std::atomic<bool> stopRequested_{false};
    std::atomic<bool> running_{false};
    std::atomic<int> actualWidth_{0};
    std::atomic<int> actualHeight_{0};
    std::atomic<double> actualFps_{15.0};

    std::mutex startMutex_;
    std::condition_variable startCv_;
    bool startCompleted_ = false;
    bool startSucceeded_ = false;
    std::string startErrorCode_;
    std::string startErrorMsg_;

    std::mutex frameMutex_;
    std::condition_variable frameCv_;
    CapturedFrame latestFrame_;
    bool runtimeError_ = false;
    std::string runtimeErrorCode_;
    std::string runtimeErrorMsg_;

    std::thread captureThread_;
};

double MonotonicNowMs();

} // namespace mcs
