# WebSearchRouter

A C# / .NET console app that routes search requests across multiple LLM providers using a **priority queue**, **sliding-window rate limiter**, and **circuit breaker**. Designed to demonstrate resilient routing under heavy parallel load.

```
Request -> Router -> [lock] -> loop providers by priority
                                  -> CircuitBreaker.IsCallAllowed?
                                  -> RateLimiter.TryAcquire?
                                  -> pick first that passes
                              -> [unlock]
                  -> Executor (parallel Task) -> simulated LLM call
                                              -> update CircuitBreaker
                                              -> StructuredResponse
```

---

## Prerequisites

- **.NET SDK 8.0 or newer** (built and tested with .NET 10)
  - macOS:    `brew install --cask dotnet-sdk`
  - Windows:  https://dotnet.microsoft.com/download
  - Linux:    `sudo apt install dotnet-sdk-8.0` (or your distro's equivalent)
- Verify: `dotnet --version`

No other dependencies. Pure .NET standard libraries.

---

## Quick start

```bash
cd WebSearchRouter
dotnet run
```

That's it. The app will:
1. Delete any existing `log.txt` and start a fresh one.
2. Print configured providers.
3. Run the full test suite (happy path → circuit breaker trip → bulk 500 → bulk 5000 → 3× iterated bulk of 2000).
4. Print per-provider circuit breaker snapshots.
5. Write a detailed trace to `log.txt` in the current directory.

Expected runtime: ~10 seconds.

---

## Project layout

```
WebSearchRouter/
├── Program.cs                        # entrypoint - wires modules and runs tests
├── WebSearchRouter.csproj
├── Models/
│   ├── LLMProvider.cs                # provider config (priority, RL, CB, sim fields)
│   ├── LLMRequest.cs                 # incoming request DTO
│   └── StructuredResponse.cs         # response DTO (status, provider, latency, error)
├── Core/
│   ├── Logger.cs                     # thread-safe file logger (log.txt)
│   ├── ProviderRegistry.cs           # static list of 5 providers, priorities 1-5
│   ├── SlidingWindowRateLimiter.cs   # per-provider sliding window
│   ├── CircuitBreaker.cs             # Closed / Open / HalfOpen state machine
│   ├── Router.cs                     # selection lock + priority loop + delegation
│   └── LLMExecutor.cs                # spawns parallel Task, simulates LLM, updates CB
└── Tests/
    └── TestHarness.cs                # happy path, CB trip, bulk parallel, iterated bulk
```

---

## How each piece works

### Provider registry (`ProviderRegistry.cs`)
Five providers defined statically, each with:
- `Priority` (lower wins)
- `RateLimitPerWindow` + `RateLimitWindow` (e.g. 100 calls per 1 sec)
- `CircuitBreakerFailureThreshold` (consecutive failures before opening)
- `CircuitBreakerResetTimeout` (how long to stay Open before allowing a probe)
- `SimulatedFailureRate` and `SimulatedLatencyMs` (to make the dummy executor realistic)

### Router (`Router.cs`)
- Single `SemaphoreSlim` guards the selection phase so concurrent requests pick providers atomically — no two callers race on rate-limit counters or circuit-breaker state during selection.
- Iterates providers in priority order; first one that passes **both** the circuit breaker and the rate limiter wins.
- Releases the gate **before** entering the executor so providers' actual work runs in parallel.

### Rate limiter (`SlidingWindowRateLimiter.cs`)
- One `Queue<DateTime>` per provider.
- On `TryAcquire`: evicts timestamps older than the window, then admits if `count < limit` and enqueues `now`.
- Lock-protected.

### Circuit breaker (`CircuitBreaker.cs`)
- States: `Closed` → `Open` → `HalfOpen` → (`Closed` on probe success | back to `Open` on probe failure).
- `Closed`: counts consecutive failures; opens once `>= threshold`.
- `Open`: blocks all calls until `ResetTimeout` elapses, then transitions to `HalfOpen`.
- `HalfOpen`: admits **exactly one probe** (`HalfOpenProbeInFlight` flag prevents stampedes); success closes it, failure reopens it.

### Executor (`LLMExecutor.cs`)
- Each call runs in its own `Task.Run` — many can execute in parallel.
- Simulates latency via `Task.Delay`, decides success/failure via the provider's `SimulatedFailureRate`.
- Always reports the outcome back to the circuit breaker so future requests see updated state.

### Logger (`Logger.cs`)
- Deletes & recreates `log.txt` on initialization.
- Each line: `[time][threadId][CATEGORY] message` — easy to grep.
- Buffered, flushed under a `Monitor.TryEnter` to avoid blocking hot paths.
- Final `Logger.Flush()` at end of `Program.cs` ensures nothing is lost.

---

## What the test suite verifies

| Test                       | What it proves                                                                                |
|----------------------------|-----------------------------------------------------------------------------------------------|
| Happy path                 | Single request goes to highest-priority provider and returns Success.                         |
| Circuit breaker trip       | After 3 forced failures the breaker Opens. After reset timeout a HalfOpen probe is admitted. Probe fail re-Opens; probe success Closes. |
| Bulk 500 parallel          | Rate limiters cap admitted requests at the sum of all provider windows (330/sec). Excess rejected. |
| **Bulk 5000 parallel**     | System remains stable under heavy concurrency. Admitted count matches available capacity across elapsed windows. |
| Iterated 3 × 2000          | Steady-state behavior is reproducible across iterations.                                      |

---

## Reading the log

After a run, inspect `log.txt`:

```bash
# Trace a single request end to end
grep "req=2f05a24e" log.txt

# See every circuit breaker state transition
grep CIRCUIT log.txt

# Count rate-limit denials per provider
grep "RATE_LIMIT.*DENIED" log.txt | awk '{print $3}' | sort | uniq -c
```

Sample line:
```
[10:16:06.781][T001][ROUTER] req=71a8d4ac SELECTED OpenAI-GPT (priority=1)
```

---

## Tuning

Want to change the load profile? Edit `Core/ProviderRegistry.cs`:

```csharp
new()
{
    Name = "OpenAI-GPT",
    Priority = 1,
    RateLimitPerWindow = 100,                          // <-- raise to admit more
    RateLimitWindow = TimeSpan.FromSeconds(1),
    CircuitBreakerFailureThreshold = 5,                // <-- lower to trip sooner
    CircuitBreakerResetTimeout = TimeSpan.FromSeconds(2),
    SimulatedFailureRate = 0.05,                       // <-- raise to see CB trips in main suite
    SimulatedLatencyMs = 30
}
```

Want to change the volume? Edit `Program.cs`:

```csharp
await harness.RunBulkParallelAsync(5000);             // change request count
await harness.RunIteratedBulkAsync(3, 2000);          // change iterations / per-iter
```

---

## Troubleshooting

- **`dotnet: command not found`** — install the .NET SDK (see Prerequisites).
- **Build error about target framework** — the project targets `net10.0`. To run on .NET 8, open `WebSearchRouter.csproj` and change `<TargetFramework>net10.0</TargetFramework>` to `net8.0`.
- **No `log.txt` after run** — make sure you ran from inside the `WebSearchRouter/` directory; the log is written to the current working directory.
- **Want console output of every event** — change `Logger.Initialize(..., consoleEcho: false)` to `true` in `Program.cs`.
