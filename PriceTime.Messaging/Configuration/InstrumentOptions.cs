namespace PriceTime.Messaging.Configuration;

public sealed class InstrumentOptions
{
    public Dictionary<string, InstrumentConfigOptions> Instruments { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InstrumentConfigOptions
{
    public decimal TickSize { get; init; }
    public decimal LotSize { get; init; }
    public decimal MinOrderSize { get; init; }
}
