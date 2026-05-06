namespace PriceTime.MatchingEngine.Domain.Entities;

public sealed record OrderSubmissionResult(
    bool Accepted,
    IReadOnlyList<Trade> Trades,
    string? RejectionReason = null);
