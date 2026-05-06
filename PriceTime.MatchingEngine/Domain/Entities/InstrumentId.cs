namespace PriceTime.MatchingEngine.Domain.Entities;

public readonly record struct InstrumentId(string Value)
{
    public override string ToString() => Value;
}
