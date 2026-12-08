using System.Diagnostics;

namespace WHDM.Core;

/// <summary>Token bucket shared by every connection; 0 means unlimited.</summary>
public sealed class SpeedLimiter
{
    readonly object _lock = new();
    double _tokens;
    long _last = Stopwatch.GetTimestamp();

    public long BytesPerSecond { get; set; }

    public async ValueTask WaitAsync(int bytes, CancellationToken ct)
    {
        while (true)
        {
            var bps = BytesPerSecond;
            if (bps <= 0) return;
            double wait;
            lock (_lock)
            {
                var now = Stopwatch.GetTimestamp();
                _tokens = Math.Min(bps, _tokens + (now - _last) / (double)Stopwatch.Frequency * bps);
                _last = now;
                if (_tokens >= bytes || _tokens >= bps)
                {
                    _tokens -= bytes;
                    return;
                }
                wait = (Math.Min(bytes, bps) - _tokens) / bps;
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(wait, 0.01)), ct);
        }
    }
}
