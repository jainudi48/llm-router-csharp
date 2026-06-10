namespace WebSearchRouter.Models;

public enum ResponseStatus
{
    Success,
    Failure,
    Rejected
}

public class StructuredResponse
{
    public string RequestId { get; init; } = string.Empty;
    public string Query { get; init; } = string.Empty;
    public string? ProviderName { get; init; }
    public ResponseStatus Status { get; init; }
    public string? Content { get; init; }
    public string? ErrorMessage { get; init; }
    public long LatencyMs { get; init; }
    public DateTime CompletedAt { get; init; } = DateTime.UtcNow;

    public override string ToString()
    {
        return $"[{RequestId}] provider={ProviderName ?? "none"} status={Status} latency={LatencyMs}ms err={ErrorMessage ?? "-"}";
    }
}
