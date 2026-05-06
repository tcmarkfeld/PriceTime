namespace PriceTime.Messaging.Processing;

public sealed record MessageProcessingResult(bool Success, bool ShouldCommitOffset, string? Reason = null)
{
    public static MessageProcessingResult Committed(string? reason = null) => new(true, true, reason);
    public static MessageProcessingResult RetryableFailure(string? reason = null) => new(false, false, reason);
}
