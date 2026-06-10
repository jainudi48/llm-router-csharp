using WebSearchRouter.Models;

namespace WebSearchRouter.Core;

public static class ProviderRegistry
{
    public static IReadOnlyList<LLMProvider> GetProviders() => new List<LLMProvider>
    {
        new()
        {
            Name = "OpenAI-GPT",
            Priority = 1,
            RateLimitPerWindow = 100,
            RateLimitWindow = TimeSpan.FromSeconds(1),
            CircuitBreakerFailureThreshold = 5,
            CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
            SimulatedFailureRate = 0.05,
            SimulatedLatencyMs = 30
        },
        new()
        {
            Name = "Anthropic-Claude",
            Priority = 2,
            RateLimitPerWindow = 80,
            RateLimitWindow = TimeSpan.FromSeconds(1),
            CircuitBreakerFailureThreshold = 5,
            CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
            SimulatedFailureRate = 0.08,
            SimulatedLatencyMs = 40
        },
        new()
        {
            Name = "Google-Gemini",
            Priority = 3,
            RateLimitPerWindow = 60,
            RateLimitWindow = TimeSpan.FromSeconds(1),
            CircuitBreakerFailureThreshold = 5,
            CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
            SimulatedFailureRate = 0.10,
            SimulatedLatencyMs = 50
        },
        new()
        {
            Name = "Perplexity",
            Priority = 4,
            RateLimitPerWindow = 50,
            RateLimitWindow = TimeSpan.FromSeconds(1),
            CircuitBreakerFailureThreshold = 5,
            CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
            SimulatedFailureRate = 0.12,
            SimulatedLatencyMs = 60
        },
        new()
        {
            Name = "Mistral",
            Priority = 5,
            RateLimitPerWindow = 40,
            RateLimitWindow = TimeSpan.FromSeconds(1),
            CircuitBreakerFailureThreshold = 5,
            CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
            SimulatedFailureRate = 0.15,
            SimulatedLatencyMs = 70
        }
    };
}
