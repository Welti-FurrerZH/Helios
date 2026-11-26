using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Abmessungen eines Objekts in Metern (Länge × Breite × Höhe). Grundlage für
/// Volumenberechnung, Verpackungslisten und Ladeplanung.
/// </summary>
public sealed record Dimensions
{
    private Dimensions(decimal length, decimal width, decimal height)
    {
        Length = length;
        Width = width;
        Height = height;
    }

    /// <summary>Länge in Metern.</summary>
    public decimal Length { get; }

    /// <summary>Breite in Metern.</summary>
    public decimal Width { get; }

    /// <summary>Höhe in Metern.</summary>
    public decimal Height { get; }

    /// <summary>Berechnetes Volumen in Kubikmetern.</summary>
    public Volume Volume => Volume.FromCubicMeters(Length * Width * Height);

    /// <summary>Grundfläche in Quadratmetern.</summary>
    public decimal FloorArea => Length * Width;

    /// <summary>Längste Kante in Metern (relevant für Zugänglichkeit/Treppenhäuser).</summary>
    public decimal LongestEdge => Math.Max(Length, Math.Max(Width, Height));

    /// <summary>Erzeugt Abmessungen in Metern.</summary>
    /// <param name="length">Länge in Metern (grösser als null).</param>
    /// <param name="width">Breite in Metern (grösser als null).</param>
    /// <param name="height">Höhe in Metern (grösser als null).</param>
    /// <returns>Die Abmessungen.</returns>
    /// <exception cref="InvalidValueObjectException">Wenn eine Kante kleiner oder gleich null ist.</exception>
    public static Dimensions Create(decimal length, decimal width, decimal height)
    {
        EnsurePositive(length, nameof(length));
        EnsurePositive(width, nameof(width));
        EnsurePositive(height, nameof(height));

        return new Dimensions(length, width, height);
    }

    /// <summary>Erzeugt Abmessungen aus Zentimeterangaben.</summary>
    /// <param name="lengthCm">Länge in Zentimetern.</param>
    /// <param name="widthCm">Breite in Zentimetern.</param>
    /// <param name="heightCm">Höhe in Zentimetern.</param>
    /// <returns>Die Abmessungen in Metern.</returns>
    public static Dimensions FromCentimeters(decimal lengthCm, decimal widthCm, decimal heightCm) =>
        Create(lengthCm / 100m, widthCm / 100m, heightCm / 100m);

    /// <summary>
    /// Prüft, ob die Abmessungen (in beliebiger Achsenreihenfolge) in einen
    /// vorgegebenen Raum passen.
    /// </summary>
    /// <param name="container">Die Abmessungen des Zielraums.</param>
    /// <returns><c>true</c>, wenn das Objekt hineinpasst.</returns>
    public bool FitsInto(Dimensions container)
    {
        ArgumentNullException.ThrowIfNull(container);

        var own = new[] { Length, Width, Height }.OrderBy(static value => value).ToArray();
        var target = new[] { container.Length, container.Width, container.Height }
            .OrderBy(static value => value)
            .ToArray();

        return own[0] <= target[0] && own[1] <= target[1] && own[2] <= target[2];
    }

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Length:0.###} x {Width:0.###} x {Height:0.###} m");

    private static void EnsurePositive(decimal value, string parameterName)
    {
        if (value <= 0m)
        {
            throw new InvalidValueObjectException(
                nameof(Dimensions),
                $"'{parameterName}' muss grösser als null sein.");
        }
    }
}
