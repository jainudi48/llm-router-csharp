using WebSearchRouter.Core;
using WebSearchRouter.Tests;

Console.WriteLine("=== Web Search Router (C# / .NET) ===");

Logger.Initialize(Path.Combine(Directory.GetCurrentDirectory(), "log.txt"), consoleEcho: false);

var providers = ProviderRegistry.GetProviders();
Console.WriteLine($"Configured {providers.Count} providers:");
foreach (var p in providers.OrderBy(p => p.Priority))
{
    Console.WriteLine($"  P{p.Priority} {p.Name} — {p.RateLimitPerWindow}/{p.RateLimitWindow.TotalMilliseconds}ms, failRate={p.SimulatedFailureRate:P0}, latency={p.SimulatedLatencyMs}ms");
}

var rateLimiter = new SlidingWindowRateLimiter(providers);
var circuitBreaker = new CircuitBreaker(providers);
var executor = new LLMExecutor(circuitBreaker);
var router = new Router(providers, rateLimiter, circuitBreaker, executor);
var harness = new TestHarness(router);

await harness.RunHappyPathAsync();

await harness.RunCircuitBreakerTripAsync();

await harness.RunBulkParallelAsync(500);

await Task.Delay(1500);
await harness.RunBulkParallelAsync(5000);

await Task.Delay(1500);
await harness.RunIteratedBulkAsync(iterations: 3, requestsPerIteration: 2000);

Console.WriteLine("\n=== Circuit breaker snapshots ===");
foreach (var p in providers)
{
    var snap = circuitBreaker.Snapshot(p.Name);
    Console.WriteLine($"  {p.Name}: state={snap.status} success={snap.successes} failures={snap.failures}");
}

Logger.Flush();
Console.WriteLine($"\nLog written to: {Path.Combine(Directory.GetCurrentDirectory(), "log.txt")}");
