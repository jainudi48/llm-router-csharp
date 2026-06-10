using WebSearchRouter.Models;

namespace WebSearchRouter.Core;

public enum BreakerState
{
    Closed,
    Open,
    HalfOpen
}

public class CircuitBreaker
{
    private class State
    {
        public BreakerState Status = BreakerState.Closed;
        public int ConsecutiveFailures;
        public int SuccessCount;
        public int FailureCount;
        public DateTime OpenedAt;
        public bool HalfOpenProbeInFlight;
    }

    private readonly Dictionary<string, State> _states = new();
    private readonly Dictionary<string, LLMProvider> _providers;
    private readonly object _lock = new();

    public CircuitBreaker(IEnumerable<LLMProvider> providers)
    {
        _providers = providers.ToDictionary(p => p.Name);
        foreach (var p in _providers.Keys)
        {
            _states[p] = new State();
        }
    }

    public bool IsCallAllowed(string providerName)
    {
        if (!_providers.TryGetValue(providerName, out var provider)) return false;

        lock (_lock)
        {
            var s = _states[providerName];
            switch (s.Status)
            {
                case BreakerState.Closed:
                    return true;

                case BreakerState.Open:
                    if (DateTime.UtcNow - s.OpenedAt >= provider.CircuitBreakerResetTimeout)
                    {
                        s.Status = BreakerState.HalfOpen;
                        s.HalfOpenProbeInFlight = false;
                        Logger.Log("CIRCUIT", $"{providerName} OPEN -> HALF_OPEN (reset timeout elapsed)");
                    }
                    else
                    {
                        Logger.Log("CIRCUIT", $"{providerName} OPEN — blocking call");
                        return false;
                    }
                    goto case BreakerState.HalfOpen;

                case BreakerState.HalfOpen:
                    if (s.HalfOpenProbeInFlight)
                    {
                        Logger.Log("CIRCUIT", $"{providerName} HALF_OPEN — probe already in flight, blocking");
                        return false;
                    }
                    s.HalfOpenProbeInFlight = true;
                    Logger.Log("CIRCUIT", $"{providerName} HALF_OPEN — admitting probe");
                    return true;
            }
            return false;
        }
    }

    public void RecordSuccess(string providerName)
    {
        if (!_providers.ContainsKey(providerName)) return;
        lock (_lock)
        {
            var s = _states[providerName];
            s.SuccessCount++;
            s.ConsecutiveFailures = 0;
            if (s.Status == BreakerState.HalfOpen)
            {
                s.Status = BreakerState.Closed;
                s.HalfOpenProbeInFlight = false;
                Logger.Log("CIRCUIT", $"{providerName} HALF_OPEN -> CLOSED (probe succeeded)");
            }
        }
    }

    public void RecordFailure(string providerName)
    {
        if (!_providers.TryGetValue(providerName, out var provider)) return;
        lock (_lock)
        {
            var s = _states[providerName];
            s.FailureCount++;
            s.ConsecutiveFailures++;
            if (s.Status == BreakerState.HalfOpen)
            {
                s.Status = BreakerState.Open;
                s.OpenedAt = DateTime.UtcNow;
                s.HalfOpenProbeInFlight = false;
                Logger.Log("CIRCUIT", $"{providerName} HALF_OPEN -> OPEN (probe failed)");
                return;
            }
            if (s.Status == BreakerState.Closed && s.ConsecutiveFailures >= provider.CircuitBreakerFailureThreshold)
            {
                s.Status = BreakerState.Open;
                s.OpenedAt = DateTime.UtcNow;
                Logger.Log("CIRCUIT", $"{providerName} CLOSED -> OPEN (failures={s.ConsecutiveFailures} >= threshold={provider.CircuitBreakerFailureThreshold})");
            }
        }
    }

    public (BreakerState status, int successes, int failures) Snapshot(string providerName)
    {
        lock (_lock)
        {
            var s = _states[providerName];
            return (s.Status, s.SuccessCount, s.FailureCount);
        }
    }
}
