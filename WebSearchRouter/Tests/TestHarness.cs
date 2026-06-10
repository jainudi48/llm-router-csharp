using System.Diagnostics;
using WebSearchRouter.Core;
using WebSearchRouter.Models;

namespace WebSearchRouter.Tests;

public class TestHarness
{
    private readonly Router _router;

    public TestHarness(Router router)
    {
        _router = router;
    }

    public async Task<TestReport> RunHappyPathAsync()
    {
        Console.WriteLine("\n=== TEST 1: Happy path (single request) ===");
        Logger.Log("TEST", "TEST 1: happy path begin");
        var req = new LLMRequest { Query = "what is the capital of France" };
        var resp = await _router.RouteAsync(req);
        Console.WriteLine($"  Result: {resp}");
        Logger.Log("TEST", $"TEST 1 result: {resp}");
        return new TestReport
        {
            Name = "HappyPath",
            Total = 1,
            Success = resp.Status == ResponseStatus.Success ? 1 : 0,
            Failure = resp.Status == ResponseStatus.Failure ? 1 : 0,
            Rejected = resp.Status == ResponseStatus.Rejected ? 1 : 0
        };
    }

    public async Task<TestReport> RunBulkParallelAsync(int requestCount)
    {
        Console.WriteLine($"\n=== TEST: Bulk parallel ({requestCount} requests) ===");
        Logger.Log("TEST", $"BULK begin n={requestCount}");

        var tasks = new Task<StructuredResponse>[requestCount];
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < requestCount; i++)
        {
            var req = new LLMRequest { Query = $"query-{i}" };
            tasks[i] = _router.RouteAsync(req);
        }
        var results = await Task.WhenAll(tasks);
        sw.Stop();

        var report = new TestReport { Name = $"Bulk-{requestCount}", Total = requestCount };
        var perProvider = new Dictionary<string, int>();
        foreach (var r in results)
        {
            switch (r.Status)
            {
                case ResponseStatus.Success: report.Success++; break;
                case ResponseStatus.Failure: report.Failure++; break;
                case ResponseStatus.Rejected: report.Rejected++; break;
            }
            if (r.ProviderName != null)
            {
                perProvider.TryGetValue(r.ProviderName, out var c);
                perProvider[r.ProviderName] = c + 1;
            }
        }
        report.ElapsedMs = sw.ElapsedMilliseconds;
        report.PerProvider = perProvider;

        Console.WriteLine($"  Elapsed: {report.ElapsedMs}ms");
        Console.WriteLine($"  Success={report.Success}, Failure={report.Failure}, Rejected={report.Rejected}");
        Console.WriteLine("  Per-provider:");
        foreach (var kv in perProvider.OrderByDescending(k => k.Value))
        {
            Console.WriteLine($"    {kv.Key}: {kv.Value}");
        }
        Logger.Log("TEST", $"BULK done elapsed={report.ElapsedMs}ms success={report.Success} fail={report.Failure} reject={report.Rejected}");
        return report;
    }

    public async Task<TestReport> RunCircuitBreakerTripAsync()
    {
        Console.WriteLine("\n=== TEST: Circuit breaker trip (forced failures) ===");
        Logger.Log("TEST", "CB_TRIP begin");

        var providers = new List<LLMProvider>
        {
            new()
            {
                Name = "FlakyPrimary",
                Priority = 1,
                RateLimitPerWindow = 1000,
                RateLimitWindow = TimeSpan.FromSeconds(1),
                CircuitBreakerFailureThreshold = 3,
                CircuitBreakerResetTimeout = TimeSpan.FromMilliseconds(800),
                SimulatedFailureRate = 1.0,
                SimulatedLatencyMs = 10
            },
            new()
            {
                Name = "ReliableFallback",
                Priority = 2,
                RateLimitPerWindow = 1000,
                RateLimitWindow = TimeSpan.FromSeconds(1),
                CircuitBreakerFailureThreshold = 3,
                CircuitBreakerResetTimeout = TimeSpan.FromMilliseconds(800),
                SimulatedFailureRate = 0.0,
                SimulatedLatencyMs = 10
            }
        };
        var rl = new SlidingWindowRateLimiter(providers);
        var cb = new CircuitBreaker(providers);
        var exec = new LLMExecutor(cb);
        var localRouter = new Router(providers, rl, cb, exec);

        // Phase 1: send a few calls — primary fails, breaker should open after 3 consecutive failures
        Console.WriteLine("Phase 1: 10 sequential requests — expect primary to trip, fallback to take over");
        for (int i = 0; i < 10; i++)
        {
            var r = await localRouter.RouteAsync(new LLMRequest { Query = $"phase1-{i}" });
            Console.WriteLine($"  #{i} -> {r.ProviderName} {r.Status}");
        }
        var snap1 = cb.Snapshot("FlakyPrimary");
        Console.WriteLine($"  After phase 1: FlakyPrimary state={snap1.status} (expected Open)");

        // Phase 2: wait for reset timeout, then send — first call goes to half-open probe (fails -> reopens)
        Console.WriteLine("Phase 2: wait reset timeout, expect HalfOpen probe");
        await Task.Delay(900);
        var probeReq = new LLMRequest { Query = "probe" };
        var probeResp = await localRouter.RouteAsync(probeReq);
        var snap2 = cb.Snapshot("FlakyPrimary");
        Console.WriteLine($"  Probe response: {probeResp.ProviderName} {probeResp.Status}");
        Console.WriteLine($"  After phase 2: FlakyPrimary state={snap2.status} (expected Open again — probe failed)");

        // Phase 3: switch FlakyPrimary to healthy, wait, send — should close
        Console.WriteLine("Phase 3: make primary healthy, wait, expect HalfOpen -> Closed");
        var healthyProviders = providers.Select(p =>
            p.Name == "FlakyPrimary"
                ? new LLMProvider
                {
                    Name = p.Name,
                    Priority = p.Priority,
                    RateLimitPerWindow = p.RateLimitPerWindow,
                    RateLimitWindow = p.RateLimitWindow,
                    CircuitBreakerFailureThreshold = p.CircuitBreakerFailureThreshold,
                    CircuitBreakerResetTimeout = p.CircuitBreakerResetTimeout,
                    SimulatedFailureRate = 0.0,
                    SimulatedLatencyMs = p.SimulatedLatencyMs
                }
                : p).ToList();
        var rl2 = new SlidingWindowRateLimiter(healthyProviders);
        var exec2 = new LLMExecutor(cb);
        var localRouter2 = new Router(healthyProviders, rl2, cb, exec2);
        await Task.Delay(900);
        var recoverResp = await localRouter2.RouteAsync(new LLMRequest { Query = "recover-probe" });
        var snap3 = cb.Snapshot("FlakyPrimary");
        Console.WriteLine($"  Recover response: {recoverResp.ProviderName} {recoverResp.Status}");
        Console.WriteLine($"  After phase 3: FlakyPrimary state={snap3.status} (expected Closed)");

        return new TestReport
        {
            Name = "CircuitBreakerTrip",
            Total = 12,
            Success = snap3.status == BreakerState.Closed ? 1 : 0
        };
    }

    public async Task<TestReport> RunIteratedBulkAsync(int iterations, int requestsPerIteration)
    {
        Console.WriteLine($"\n=== TEST: Iterated bulk ({iterations} x {requestsPerIteration}) ===");
        var aggregate = new TestReport { Name = $"Iter-{iterations}x{requestsPerIteration}" };
        for (int i = 1; i <= iterations; i++)
        {
            Console.WriteLine($"-- iteration {i}/{iterations}");
            Logger.Log("TEST", $"ITER {i}/{iterations} begin");
            var r = await RunBulkParallelAsync(requestsPerIteration);
            aggregate.Total += r.Total;
            aggregate.Success += r.Success;
            aggregate.Failure += r.Failure;
            aggregate.Rejected += r.Rejected;
            await Task.Delay(500);
        }
        Console.WriteLine($"\n  Aggregate over {iterations} iterations:");
        Console.WriteLine($"    Total={aggregate.Total} Success={aggregate.Success} Failure={aggregate.Failure} Rejected={aggregate.Rejected}");
        return aggregate;
    }
}

public class TestReport
{
    public string Name { get; set; } = string.Empty;
    public int Total { get; set; }
    public int Success { get; set; }
    public int Failure { get; set; }
    public int Rejected { get; set; }
    public long ElapsedMs { get; set; }
    public Dictionary<string, int> PerProvider { get; set; } = new();
}
