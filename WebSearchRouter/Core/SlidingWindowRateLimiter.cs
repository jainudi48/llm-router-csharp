using WebSearchRouter.Models;

namespace WebSearchRouter.Core;

public class SlidingWindowRateLimiter
{
    private readonly Dictionary<string, Queue<DateTime>> _hits = new();
    private readonly Dictionary<string, LLMProvider> _providers;
    private readonly object _lock = new();

    public SlidingWindowRateLimiter(IEnumerable<LLMProvider> providers)
    {
        _providers = providers.ToDictionary(p => p.Name);
        foreach (var p in _providers.Keys)
        {
            _hits[p] = new Queue<DateTime>();
        }
    }

    public bool TryAcquire(string providerName)
    {
        if (!_providers.TryGetValue(providerName, out var provider)) return false;

        var now = DateTime.UtcNow;
        lock (_lock)
        {
            var queue = _hits[providerName];
            var cutoff = now - provider.RateLimitWindow;
            while (queue.Count > 0 && queue.Peek() < cutoff)
            {
                queue.Dequeue();
            }
            if (queue.Count >= provider.RateLimitPerWindow)
            {
                Logger.Log("RATE_LIMIT", $"{providerName} DENIED — {queue.Count}/{provider.RateLimitPerWindow} in window {provider.RateLimitWindow.TotalMilliseconds}ms");
                return false;
            }
            queue.Enqueue(now);
            Logger.Log("RATE_LIMIT", $"{providerName} ALLOWED — {queue.Count}/{provider.RateLimitPerWindow}");
            return true;
        }
    }

    public int CurrentCount(string providerName)
    {
        if (!_providers.TryGetValue(providerName, out var provider)) return 0;
        var now = DateTime.UtcNow;
        lock (_lock)
        {
            var queue = _hits[providerName];
            var cutoff = now - provider.RateLimitWindow;
            while (queue.Count > 0 && queue.Peek() < cutoff)
            {
                queue.Dequeue();
            }
            return queue.Count;
        }
    }
}
