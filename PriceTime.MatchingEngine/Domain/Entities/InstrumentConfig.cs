namespace PriceTime.MatchingEngine.Domain.Entities;

public sealed record InstrumentConfig(
    decimal TickSize,
    decimal LotSize,
    decimal MinOrderSize);
