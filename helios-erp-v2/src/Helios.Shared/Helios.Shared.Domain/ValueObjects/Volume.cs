using System.Globalization;
using Helios.Shared.Domain.Enums;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Volumen mit Masseinheit. Basiseinheit ist der Kubikmeter – die zentrale
/// Kalkulationsgrösse für Umzüge (Möbelvolumen) und Lagerlogistik (Lagerplatz).
/// </summary>
public sealed record Volume : IComparable<Volume>
{
    /// <summary>Umrechnungsfaktor Kubikfuss zu Kubikmeter.</summary>
    public const decimal CubicFootInCubicMeter = 0.0283168466m;

    private Volume(decimal value, VolumeUnit unit)
    {
        Value = value;
        Unit = unit;
    }

    /// <summary>Der Zahlenwert in der angegebenen Einheit.</summary>
    public decimal Value { get; }

    /// <summary>Die Masseinheit.</summary>
    public VolumeUnit Unit { get; }

    /// <summary>Der Wert umgerechnet in Kubikmeter.</summary>
    public decimal CubicMeters => Value * FactorToCubicMeter(Unit);

    /// <summary>Volumen von null Kubikmetern.</summary>
    public static Volume Zero { get; } = new(0m, VolumeUnit.CubicMeter);

    /// <summary>Erzeugt ein Volumen in Kubikmetern.</summary>
    /// <param name="value">Wert in m³ (nicht negativ).</param>
    /// <returns>Das Volumen.</returns>
    public static Volume FromCubicMeters(decimal value) => Create(value, VolumeUnit.CubicMeter);

    /// <summary>Erzeugt ein Volumen in Kubikfuss.</summary>
    /// <param name="value">Wert in ft³ (nicht negativ).</param>
    /// <returns>Das Volumen.</returns>
    public static Volume FromCubicFeet(decimal value) => Create(value, VolumeUnit.CubicFoot);

    /// <summary>Erzeugt ein Volumen in Litern.</summary>
    /// <param name="value">Wert in Litern (nicht negativ).</param>
    /// <returns>Das Volumen.</returns>
    public static Volume FromLiters(decimal value) => Create(value, VolumeUnit.Liter);

    /// <summary>Erzeugt ein Volumen in beliebiger Einheit.</summary>
    /// <param name="value">Der Wert (nicht negativ).</param>
    /// <param name="unit">Die Masseinheit.</param>
    /// <returns>Das Volumen.</returns>
    /// <exception cref="InvalidValueObjectException">Bei negativem Wert oder unbekannter Einheit.</exception>
    public static Volume Create(decimal value, VolumeUnit unit)
    {
        if (value < 0m)
        {
            throw new InvalidValueObjectException(nameof(Volume), "Ein Volumen darf nicht negativ sein.");
        }

        if (!Enum.IsDefined(unit))
        {
            throw new InvalidValueObjectException(nameof(Volume), $"Unbekannte Masseinheit '{unit}'.");
        }

        return new Volume(value, unit);
    }

    /// <summary>Rechnet das Volumen in Kubikmeter um.</summary>
    /// <returns>Ein neues Volumen mit Einheit Kubikmeter.</returns>
    public Volume ToCubicMeters() => new(CubicMeters, VolumeUnit.CubicMeter);

    /// <summary>Rechnet das Volumen in eine andere Einheit um.</summary>
    /// <param name="targetUnit">Die Zieleinheit.</param>
    /// <returns>Ein neues Volumen in der Zieleinheit.</returns>
    public Volume ConvertTo(VolumeUnit targetUnit)
    {
        if (!Enum.IsDefined(targetUnit))
        {
            throw new InvalidValueObjectException(nameof(Volume), $"Unbekannte Masseinheit '{targetUnit}'.");
        }

        return new Volume(CubicMeters / FactorToCubicMeter(targetUnit), targetUnit);
    }

    /// <summary>Addiert zwei Volumina; das Ergebnis wird in Kubikmetern geliefert.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Summe in Kubikmetern.</returns>
    public static Volume operator +(Volume left, Volume right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return new Volume(left.CubicMeters + right.CubicMeters, VolumeUnit.CubicMeter);
    }

    /// <summary>Multipliziert ein Volumen mit einem Faktor.</summary>
    /// <param name="volume">Das Volumen.</param>
    /// <param name="factor">Der Faktor (nicht negativ).</param>
    /// <returns>Das Produkt.</returns>
    public static Volume operator *(Volume volume, decimal factor)
    {
        ArgumentNullException.ThrowIfNull(volume);
        return Create(volume.Value * factor, volume.Unit);
    }

    /// <summary>Kleiner-als-Vergleich auf Basis von Kubikmetern.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links kleiner ist.</returns>
    public static bool operator <(Volume left, Volume right) => Compare(left, right) < 0;

    /// <summary>Grösser-als-Vergleich auf Basis von Kubikmetern.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links grösser ist.</returns>
    public static bool operator >(Volume left, Volume right) => Compare(left, right) > 0;

    /// <summary>Kleiner-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links kleiner oder gleich ist.</returns>
    public static bool operator <=(Volume left, Volume right) => Compare(left, right) <= 0;

    /// <summary>Grösser-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links grösser oder gleich ist.</returns>
    public static bool operator >=(Volume left, Volume right) => Compare(left, right) >= 0;

    /// <inheritdoc />
    public int CompareTo(Volume? other) => other is null ? 1 : CubicMeters.CompareTo(other.CubicMeters);

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Value:0.###} {UnitSymbol(Unit)}");

    private static int Compare(Volume left, Volume right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return left.CompareTo(right);
    }

    private static decimal FactorToCubicMeter(VolumeUnit unit) => unit switch
    {
        VolumeUnit.CubicMeter => 1m,
        VolumeUnit.CubicFoot => CubicFootInCubicMeter,
        VolumeUnit.Liter => 0.001m,
        _ => throw new InvalidValueObjectException(nameof(Volume), $"Unbekannte Masseinheit '{unit}'."),
    };

    private static string UnitSymbol(VolumeUnit unit) => unit switch
    {
        VolumeUnit.CubicMeter => "m3",
        VolumeUnit.CubicFoot => "ft3",
        VolumeUnit.Liter => "l",
        _ => unit.ToString(),
    };
}
