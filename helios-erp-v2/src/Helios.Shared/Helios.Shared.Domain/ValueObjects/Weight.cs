using System.Globalization;
using Helios.Shared.Domain.Enums;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Gewicht mit Masseinheit. Basiseinheit für Vergleiche und Aggregationen ist
/// das Kilogramm (relevant für Transport- und Zolldokumente).
/// </summary>
public sealed record Weight : IComparable<Weight>
{
    private Weight(decimal value, WeightUnit unit)
    {
        Value = value;
        Unit = unit;
    }

    /// <summary>Der Zahlenwert in der angegebenen Einheit.</summary>
    public decimal Value { get; }

    /// <summary>Die Masseinheit.</summary>
    public WeightUnit Unit { get; }

    /// <summary>Der Wert umgerechnet in Kilogramm.</summary>
    public decimal Kilograms => Value * FactorToKilogram(Unit);

    /// <summary>Gewicht von null Kilogramm.</summary>
    public static Weight Zero { get; } = new(0m, WeightUnit.Kilogram);

    /// <summary>Erzeugt ein Gewicht in Kilogramm.</summary>
    /// <param name="value">Wert in Kilogramm (nicht negativ).</param>
    /// <returns>Das Gewicht.</returns>
    public static Weight FromKilograms(decimal value) => Create(value, WeightUnit.Kilogram);

    /// <summary>Erzeugt ein Gewicht in metrischen Tonnen.</summary>
    /// <param name="value">Wert in Tonnen (nicht negativ).</param>
    /// <returns>Das Gewicht.</returns>
    public static Weight FromTonnes(decimal value) => Create(value, WeightUnit.Tonne);

    /// <summary>Erzeugt ein Gewicht in Gramm.</summary>
    /// <param name="value">Wert in Gramm (nicht negativ).</param>
    /// <returns>Das Gewicht.</returns>
    public static Weight FromGrams(decimal value) => Create(value, WeightUnit.Gram);

    /// <summary>Erzeugt ein Gewicht in beliebiger Einheit.</summary>
    /// <param name="value">Der Wert (nicht negativ).</param>
    /// <param name="unit">Die Masseinheit.</param>
    /// <returns>Das Gewicht.</returns>
    /// <exception cref="InvalidValueObjectException">Bei negativem Wert oder unbekannter Einheit.</exception>
    public static Weight Create(decimal value, WeightUnit unit)
    {
        if (value < 0m)
        {
            throw new InvalidValueObjectException(nameof(Weight), "Ein Gewicht darf nicht negativ sein.");
        }

        if (!Enum.IsDefined(unit))
        {
            throw new InvalidValueObjectException(nameof(Weight), $"Unbekannte Masseinheit '{unit}'.");
        }

        return new Weight(value, unit);
    }

    /// <summary>Rechnet das Gewicht in Kilogramm um.</summary>
    /// <returns>Ein neues Gewicht mit Einheit Kilogramm.</returns>
    public Weight ToKilograms() => new(Kilograms, WeightUnit.Kilogram);

    /// <summary>Rechnet das Gewicht in eine andere Einheit um.</summary>
    /// <param name="targetUnit">Die Zieleinheit.</param>
    /// <returns>Ein neues Gewicht in der Zieleinheit.</returns>
    public Weight ConvertTo(WeightUnit targetUnit)
    {
        if (!Enum.IsDefined(targetUnit))
        {
            throw new InvalidValueObjectException(nameof(Weight), $"Unbekannte Masseinheit '{targetUnit}'.");
        }

        return new Weight(Kilograms / FactorToKilogram(targetUnit), targetUnit);
    }

    /// <summary>Addiert zwei Gewichte; das Ergebnis wird in Kilogramm geliefert.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Summe in Kilogramm.</returns>
    public static Weight operator +(Weight left, Weight right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return new Weight(left.Kilograms + right.Kilograms, WeightUnit.Kilogram);
    }

    /// <summary>Multipliziert ein Gewicht mit einem Faktor.</summary>
    /// <param name="weight">Das Gewicht.</param>
    /// <param name="factor">Der Faktor (nicht negativ).</param>
    /// <returns>Das Produkt.</returns>
    public static Weight operator *(Weight weight, decimal factor)
    {
        ArgumentNullException.ThrowIfNull(weight);
        return Create(weight.Value * factor, weight.Unit);
    }

    /// <summary>Kleiner-als-Vergleich auf Basis von Kilogramm.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links leichter ist.</returns>
    public static bool operator <(Weight left, Weight right) => Compare(left, right) < 0;

    /// <summary>Grösser-als-Vergleich auf Basis von Kilogramm.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links schwerer ist.</returns>
    public static bool operator >(Weight left, Weight right) => Compare(left, right) > 0;

    /// <summary>Kleiner-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links leichter oder gleich schwer ist.</returns>
    public static bool operator <=(Weight left, Weight right) => Compare(left, right) <= 0;

    /// <summary>Grösser-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links schwerer oder gleich schwer ist.</returns>
    public static bool operator >=(Weight left, Weight right) => Compare(left, right) >= 0;

    /// <inheritdoc />
    public int CompareTo(Weight? other) => other is null ? 1 : Kilograms.CompareTo(other.Kilograms);

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Value:0.###} {UnitSymbol(Unit)}");

    private static int Compare(Weight left, Weight right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return left.CompareTo(right);
    }

    private static decimal FactorToKilogram(WeightUnit unit) => unit switch
    {
        WeightUnit.Kilogram => 1m,
        WeightUnit.Tonne => 1000m,
        WeightUnit.Gram => 0.001m,
        _ => throw new InvalidValueObjectException(nameof(Weight), $"Unbekannte Masseinheit '{unit}'."),
    };

    private static string UnitSymbol(WeightUnit unit) => unit switch
    {
        WeightUnit.Kilogram => "kg",
        WeightUnit.Tonne => "t",
        WeightUnit.Gram => "g",
        _ => unit.ToString(),
    };
}
