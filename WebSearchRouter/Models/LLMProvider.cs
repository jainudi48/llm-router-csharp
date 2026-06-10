namespace WebSearchRouter.Models;

public class LLMProvider
{
    public string Name { get; init; } = string.Empty;
    public int Priority { get; init; }
    public int RateLimitPerWindow { get; init; }
    public TimeSpan RateLimitWindow { get; init; }
    public int CircuitBreakerFailureThreshold { get; init; }
    public TimeSpan CircuitBreakerResetTimeout { get; init; }
    public double SimulatedFailureRate { get; init; }
    public int SimulatedLatencyMs { get; init; }
}
