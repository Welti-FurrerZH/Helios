using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.Vat;

/// <summary>Identität eines MwSt.-Codes in den Stammdaten.</summary>
public readonly record struct VatCodeId(Guid Value) : IGuidStronglyTypedId<VatCodeId>
{
    public static VatCodeId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static VatCodeId New() => new(Guid.CreateVersion7());

    public static VatCodeId From(Guid value) => new(value);

    public static VatCodeId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out VatCodeId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new VatCodeId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer MwSt.-Satzperiode.</summary>
public readonly record struct VatRateId(Guid Value) : IGuidStronglyTypedId<VatRateId>
{
    public static VatRateId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static VatRateId New() => new(Guid.CreateVersion7());

    public static VatRateId From(Guid value) => new(value);

    public static VatRateId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out VatRateId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new VatRateId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
