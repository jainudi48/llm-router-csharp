using System.Diagnostics;
using WebSearchRouter.Models;

namespace WebSearchRouter.Core;

public class LLMExecutor
{
    private readonly CircuitBreaker _circuitBreaker;
    private readonly ThreadLocal<Random> _rng = new(() => new Random(Guid.NewGuid().GetHashCode()));

    public LLMExecutor(CircuitBreaker circuitBreaker)
    {
        _circuitBreaker = circuitBreaker;
    }

    public Task<StructuredResponse> ExecuteAsync(LLMRequest request, LLMProvider provider, CancellationToken ct = default)
    {
        return Task.Run(async () =>
        {
            Logger.Log("EXECUTOR", $"req={request.RequestId} starting on {provider.Name} (parallel task)");
            var sw = Stopwatch.StartNew();
            try
            {
                await Task.Delay(provider.SimulatedLatencyMs, ct);
                var roll = _rng.Value!.NextDouble();
                bool failed = roll < provider.SimulatedFailureRate;

                sw.Stop();
                if (failed)
                {
                    _circuitBreaker.RecordFailure(provider.Name);
                    Logger.Log("EXECUTOR", $"req={request.RequestId} FAILED on {provider.Name} in {sw.ElapsedMilliseconds}ms");
                    return new StructuredResponse
                    {
                        RequestId = request.RequestId,
                        Query = request.Query,
                        ProviderName = provider.Name,
                        Status = ResponseStatus.Failure,
                        ErrorMessage = "Simulated provider failure",
                        LatencyMs = sw.ElapsedMilliseconds
                    };
                }

                _circuitBreaker.RecordSuccess(provider.Name);
                Logger.Log("EXECUTOR", $"req={request.RequestId} SUCCESS on {provider.Name} in {sw.ElapsedMilliseconds}ms");
                return new StructuredResponse
                {
                    RequestId = request.RequestId,
                    Query = request.Query,
                    ProviderName = provider.Name,
                    Status = ResponseStatus.Success,
                    Content = $"[{provider.Name}] Top result for '{request.Query}'",
                    LatencyMs = sw.ElapsedMilliseconds
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                _circuitBreaker.RecordFailure(provider.Name);
                Logger.Log("EXECUTOR", $"req={request.RequestId} EXCEPTION on {provider.Name}: {ex.Message}");
                return new StructuredResponse
                {
                    RequestId = request.RequestId,
                    Query = request.Query,
                    ProviderName = provider.Name,
                    Status = ResponseStatus.Failure,
                    ErrorMessage = ex.Message,
                    LatencyMs = sw.ElapsedMilliseconds
                };
            }
        }, ct);
    }
}
