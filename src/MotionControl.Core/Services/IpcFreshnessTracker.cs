using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>
/// Bounded monotonic IPC freshness validator per docs/08_CONTRACTS.md and docs/12_MVP_REFINEMENT.md.
/// Never compares raw clock epochs directly; bounds host-minus-worker offset via ping/pong RTT.
/// </summary>
public sealed class IpcFreshnessTracker
{
    public const double MaxAllowedRttMs = 100.0;
    public const double MaxAllowedUpperAgeMs = 250.0;
    public const double MaxSyncAgeMs = 5500.0;
    public const double ClockDriftMarginMs = 2.0;

    private readonly object _gate = new();
    private string? _session;
    private bool _hasValidSync;
    private double _lowerOffsetMs;
    private double _upperOffsetMs;
    private double _lastSyncHostMs;
    private long _lastSeq;
    private double _lastWorkerSendMs = -1.0;
    private double? _lastRttMs;

    public double? LastRttMs
    {
        get { lock (_gate) { return _lastRttMs; } }
    }

    public void ResetSession(string session)
    {
        lock (_gate)
        {
            _session = session;
            _hasValidSync = false;
            _lowerOffsetMs = 0;
            _upperOffsetMs = 0;
            _lastSyncHostMs = 0;
            _lastSeq = 0;
            _lastWorkerSendMs = -1.0;
            _lastRttMs = null;
        }
    }

    public bool IsSynced(double hostNowMs)
    {
        lock (_gate)
        {
            return _hasValidSync && (hostNowMs - _lastSyncHostMs) <= MaxSyncAgeMs;
        }
    }

    public bool TryRecordPong(WorkerPongEvent pong, out string? rejectReason)
    {
        lock (_gate)
        {
            if (_session is null || !string.Equals(pong.Session, _session, StringComparison.Ordinal))
            {
                rejectReason = "Pong khác phiên làm việc hiện tại.";
                return false;
            }

            if (!double.IsFinite(pong.HostSendMs) || !double.IsFinite(pong.HostReceiptMs) ||
                !double.IsFinite(pong.WorkerRecvMs) || !double.IsFinite(pong.WorkerSendMs))
            {
                rejectReason = "Dấu thời gian pong không hữu hạn.";
                return false;
            }

            var rttMs = pong.HostReceiptMs - pong.HostSendMs;
            if (rttMs < 0.0 || rttMs > MaxAllowedRttMs || pong.WorkerSendMs < pong.WorkerRecvMs)
            {
                _hasValidSync = false;
                rejectReason = $"Độ trễ khứ hồi IPC không đảm bảo độ tươi ({rttMs:F1} ms > {MaxAllowedRttMs:F0} ms).";
                return false;
            }

            _lowerOffsetMs = (pong.HostSendMs - pong.WorkerRecvMs) - ClockDriftMarginMs;
            _upperOffsetMs = (pong.HostReceiptMs - pong.WorkerSendMs) + ClockDriftMarginMs;
            _lastSyncHostMs = pong.HostReceiptMs;
            _lastRttMs = Math.Round(rttMs, 2);
            _hasValidSync = true;
            rejectReason = null;
            return true;
        }
    }

    public bool ValidateHeartbeatSequence(WorkerHeartbeatEvent hb)
    {
        lock (_gate)
        {
            if (_session is null || !string.Equals(hb.Session, _session, StringComparison.Ordinal))
                return false;
            if (hb.Seq <= _lastSeq || !double.IsFinite(hb.WorkerSendMs) || hb.WorkerSendMs < _lastWorkerSendMs)
                return false;

            _lastSeq = hb.Seq;
            _lastWorkerSendMs = hb.WorkerSendMs;
            return true;
        }
    }

    public bool TryValidateFreshResult(
        WorkerResultEvent result,
        double hostDispatchNowMs,
        out double estimatedUpperAgeMs,
        out string? rejectReason)
    {
        lock (_gate)
        {
            estimatedUpperAgeMs = double.PositiveInfinity;

            if (_session is null || !string.Equals(result.Session, _session, StringComparison.Ordinal))
            {
                rejectReason = Say.It("Hình từ camera tới trễ. Đang chờ bắt kịp.", "The camera is running late. Catching up.");
                return false;
            }

            if (result.Seq <= _lastSeq)
            {
                rejectReason = Say.It("Hình từ camera tới trễ. Đang chờ bắt kịp.", "The camera is running late. Catching up.");
                return false;
            }

            if (!double.IsFinite(result.WorkerSendMs) || !double.IsFinite(result.CaptureAgeMs) ||
                result.CaptureAgeMs < 0.0 || result.WorkerSendMs < _lastWorkerSendMs)
            {
                rejectReason = Say.It("Hình từ camera tới trễ. Đang chờ bắt kịp.", "The camera is running late. Catching up.");
                return false;
            }

            _lastSeq = result.Seq;
            _lastWorkerSendMs = result.WorkerSendMs;

            if (!_hasValidSync || (hostDispatchNowMs - _lastSyncHostMs) > MaxSyncAgeMs)
            {
                rejectReason = Say.It("Camera vừa bật, đợi một chút.", "The camera just started. One moment.");
                return false;
            }

            var earliestHostSendMs = result.WorkerSendMs + _lowerOffsetMs;
            var upperAge = (hostDispatchNowMs - earliestHostSendMs) + result.CaptureAgeMs;
            var minPossibleAge = (hostDispatchNowMs - (result.WorkerSendMs + _upperOffsetMs)) + result.CaptureAgeMs;

            if (!double.IsFinite(upperAge) || minPossibleAge < -15.0)
            {
                rejectReason = Say.It("Hình từ camera tới trễ. Đang chờ bắt kịp.", "The camera is running late. Catching up.");
                return false;
            }

            estimatedUpperAgeMs = Math.Max(0.0, upperAge);
            if (estimatedUpperAgeMs > MaxAllowedUpperAgeMs)
            {
                rejectReason = Say.It("Hình từ camera tới trễ. Đang chờ bắt kịp.", "The camera is running late. Catching up.");
                return false;
            }

            rejectReason = null;
            return true;
        }
    }
}
