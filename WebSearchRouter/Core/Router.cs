using WebSearchRouter.Models;

namespace WebSearchRouter.Core;

public class Router
{
    private readonly IReadOnlyList<LLMProvider> _priorityOrdered;
    private readonly SlidingWindowRateLimiter _rateLimiter;
    private readonly CircuitBreaker _circuitBreaker;
    private readonly LLMExecutor _executor;
    private readonly SemaphoreSlim _selectionGate = new(1, 1);

    public Router(
        IEnumerable<LLMProvider> providers,
        SlidingWindowRateLimiter rateLimiter,
        CircuitBreaker circuitBreaker,
        LLMExecutor executor)
    {
        _priorityOrdered = providers.OrderBy(p => p.Priority).ToList();
        _rateLimiter = rateLimiter;
        _circuitBreaker = circuitBreaker;
        _executor = executor;
    }

    public async Task<StructuredResponse> RouteAsync(LLMRequest request, CancellationToken ct = default)
    {
        Logger.Log("ROUTER", $"req={request.RequestId} arrived query='{request.Query}'");

        LLMProvider? selected = null;

        await _selectionGate.WaitAsync(ct);
        try
        {
            Logger.Log("ROUTER", $"req={request.RequestId} acquired selection lock");
            foreach (var provider in _priorityOrdered)
            {
                if (!_circuitBreaker.IsCallAllowed(provider.Name))
                {
                    Logger.Log("ROUTER", $"req={request.RequestId} skip {provider.Name} (circuit not allowed)");
                    continue;
                }

                if (!_rateLimiter.TryAcquire(provider.Name))
                {
                    Logger.Log("ROUTER", $"req={request.RequestId} skip {provider.Name} (rate-limited)");
                    continue;
                }

                selected = provider;
                Logger.Log("ROUTER", $"req={request.RequestId} SELECTED {provider.Name} (priority={provider.Priority})");
                break;
            }
        }
        finally
        {
            _selectionGate.Release();
            Logger.Log("ROUTER", $"req={request.RequestId} released selection lock");
        }

        if (selected == null)
        {
            Logger.Log("ROUTER", $"req={request.RequestId} REJECTED — no provider available");
            return new StructuredResponse
            {
                RequestId = request.RequestId,
                Query = request.Query,
                Status = ResponseStatus.Rejected,
                ErrorMessage = "All providers unavailable (rate limited or circuit open)"
            };
        }

        return await _executor.ExecuteAsync(request, selected, ct);
    }
}
