namespace WebSearchRouter.Models;

public class LLMRequest
{
    public string RequestId { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public string Query { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
