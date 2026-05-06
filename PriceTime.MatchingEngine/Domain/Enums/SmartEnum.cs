using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace PriceTime.MatchingEngine.Domain.Enums;

/// <summary>
/// Minimal smart-enum base to keep enum semantics strongly typed without external package dependency.
/// </summary>
public abstract class SmartEnum<TEnum> : IEquatable<SmartEnum<TEnum>>
    where TEnum : SmartEnum<TEnum>
{
    private static readonly ConcurrentDictionary<string, TEnum> ByName = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, TEnum> ByValue = new(StringComparer.OrdinalIgnoreCase);

    public string Name { get; }
    public string Value { get; }

    protected SmartEnum(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name is required.", nameof(name));
        }
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value is required.", nameof(value));
        }

        Name = name;
        Value = value;
        ByName.TryAdd(name, (TEnum)this);
        ByValue.TryAdd(value, (TEnum)this);
    }

    public static TEnum FromName(string name)
    {
        RuntimeHelpers.RunClassConstructor(typeof(TEnum).TypeHandle);

        if (ByName.TryGetValue(name, out var value))
        {
            return value;
        }

        throw new ArgumentException($"Unknown {typeof(TEnum).Name}: {name}", nameof(name));
    }

    public static TEnum FromValue(string value)
    {
        RuntimeHelpers.RunClassConstructor(typeof(TEnum).TypeHandle);

        if (ByValue.TryGetValue(value, out var enumValue))
        {
            return enumValue;
        }

        throw new ArgumentException($"Unknown {typeof(TEnum).Name} value: {value}", nameof(value));
    }

    public bool Equals(SmartEnum<TEnum>? other)
        => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    public override bool Equals(object? obj) => obj is SmartEnum<TEnum> other && Equals(other);
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);
    public override string ToString() => Name;

    public static bool operator ==(SmartEnum<TEnum>? left, SmartEnum<TEnum>? right) => Equals(left, right);
    public static bool operator !=(SmartEnum<TEnum>? left, SmartEnum<TEnum>? right) => !Equals(left, right);
}
