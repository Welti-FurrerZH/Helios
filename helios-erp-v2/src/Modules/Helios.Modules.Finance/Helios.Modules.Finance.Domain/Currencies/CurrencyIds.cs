using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.Currencies;

/// <summary>Identität einer Währung in den Stammdaten.</summary>
public readonly record struct CurrencyDefinitionId(Guid Value) : IGuidStronglyTypedId<CurrencyDefinitionId>
{
    public static CurrencyDefinitionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CurrencyDefinitionId New() => new(Guid.CreateVersion7());

    public static CurrencyDefinitionId From(Guid value) => new(value);

    public static CurrencyDefinitionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CurrencyDefinitionId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CurrencyDefinitionId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Kursperiode.</summary>
public readonly record struct ExchangeRateId(Guid Value) : IGuidStronglyTypedId<ExchangeRateId>
{
    public static ExchangeRateId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ExchangeRateId New() => new(Guid.CreateVersion7());

    public static ExchangeRateId From(Guid value) => new(value);

    public static ExchangeRateId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ExchangeRateId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ExchangeRateId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
