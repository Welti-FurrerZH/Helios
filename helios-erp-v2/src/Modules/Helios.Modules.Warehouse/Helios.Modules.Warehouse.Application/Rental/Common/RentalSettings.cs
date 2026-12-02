using System.Collections.Frozen;

namespace Helios.Modules.Warehouse.Application.Rental.Common;

/// <summary>
/// Einstellungen des Mietkontos (Abschnitt <c>Helios:Warehouse:Rental</c>; Entwurf Mietkonto 8.7). Eingetragen
/// mit <see cref="Default"/> in <c>AddRentalPersistence</c>; der Host ersetzt sie mit den gelesenen Werten
/// (<c>RentalConfiguration.cs</c>, Paket MV).
/// </summary>
/// <remarks>
/// Die Sammlungen sind Wörterbücher mit einfachen Schlüsseln, damit der Host den Abschnitt unverändert binden
/// kann (<c>configuration.GetSection(SectionName).Get&lt;RentalSettings&gt;()</c>).
/// </remarks>
public sealed record RentalSettings
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Warehouse:Rental";

    /// <summary>
    /// Die Vorgaben, bei jedem Abruf eine neue Fassung: Ihre Sammlungen (<see cref="RentProjectBookingSettings.ServiceTypes"/>)
    /// werden so nie zwischen Aufrufern geteilt.
    /// </summary>
    public static RentalSettings Default => new();

    /// <summary>R-46 bis R-49: Nachtlauf «Mietkonto automatisch schliessen», 01:00.</summary>
    public RentJobSettings AutoClose { get; init; } = new() { Time = new TimeOnly(1, 0) };

    /// <summary>R-50 bis R-53: Nachtlauf «Mietverlauf sichern», 05:00.</summary>
    public RentJobSettings History { get; init; } = new() { Time = new TimeOnly(5, 0) };

    /// <summary>R-27: Abgleich der Anzeigekopien, 00:30.</summary>
    public RentJobSettings Refresh { get; init; } = new() { Time = new TimeOnly(0, 30) };

    /// <summary>R-16: Rückfallpreisliste des Saldoverkaufs (alte Liste 83).</summary>
    public int? SaleFallbackPriceListLegacyId { get; init; } = 83;

    /// <summary>R-55: Projektbuchungen an Abacus.</summary>
    public RentProjectBookingSettings ProjectBooking { get; init; } = new();

    /// <summary>R-25: höchstens so viele angehakte Zeilen lädt «Ok».</summary>
    public int MaxSelection { get; init; } = 500;
}

/// <summary>Zeitplan eines Nachtlaufs (Schweizer Zeit).</summary>
public sealed record RentJobSettings
{
    /// <summary>Lauf eingeschaltet (in der Entwicklung im Host ausgeschaltet).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Uhrzeit des Laufs.</summary>
    public TimeOnly Time { get; init; }
}

/// <summary>Einstellungen der Projektbuchungen (R-55).</summary>
public sealed record RentProjectBookingSettings
{
    /// <summary>Preisliste des Ansatzes (alte Liste 83; Rückfall Standardpreisliste).</summary>
    public int? PriceListLegacyId { get; init; } = 83;

    /// <summary>Ansatz «Bestand» = Preis geteilt durch diese Zahl.</summary>
    public int DaysPerMonth { get; init; } = 30;

    /// <summary>Mandantennummer in der Zwischendatenbank.</summary>
    public int CompanyNumber { get; init; } = 20;

    /// <summary>Abacus-Nummer des Benutzers; leer: keine.</summary>
    public int? UserAbacusNumber { get; init; }

    /// <summary>Die Vorgabe von <see cref="ServiceTypes"/>, unveränderlich.</summary>
    public static IReadOnlyDictionary<int, int> DefaultServiceTypes { get; } = new Dictionary<int, int>
    {
        [4] = 3403,
        [5] = 3403,
        [6] = 3403,
        [49] = 3403,
        [50] = 3403,
        [51] = 3403,
        [11] = 3405,
        [14] = 3407,
        [53] = 3413,
    }.ToFrozenDictionary();

    /// <summary>
    /// Alter Bereichsschlüssel → Leistungsart. Fehlt der Bereich, entsteht kein Satz. Jede Fassung hat ihre eigene
    /// Kopie von <see cref="DefaultServiceTypes"/>; der Host bindet den Abschnitt hinein (Wörterbuch, damit
    /// <c>Get&lt;RentalSettings&gt;()</c> die Vorgaben ergänzt statt ersetzt).
    /// </summary>
    public Dictionary<int, int> ServiceTypes { get; init; } = new(DefaultServiceTypes);

    /// <summary>Stichtag der Bereitstellung: nur Einträge ab diesem Tag.</summary>
    public DateOnly FirstDate { get; init; } = new(2024, 7, 1);

    /// <summary>Leistungsart des Bereichs (alter Schlüssel), sonst <c>null</c>.</summary>
    public int? ServiceTypeFor(int? departmentLegacyId) =>
        departmentLegacyId is { } key && ServiceTypes.TryGetValue(key, out var serviceType) ? serviceType : null;
}
