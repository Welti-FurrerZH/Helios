using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Keys;

/// <summary>Art eines Schlüssels in den Dateien (Spalte <c>external_keys.kind</c>, Entwurf 4.4).</summary>
public static class ExternalKeyKinds
{
    /// <summary>Fahrzeug (<c>VEHICLE_ID</c> der Liste, <c>DESCRIPTION2</c> der Art 3).</summary>
    public const int Vehicle = 1;

    /// <summary>Agenturfahrzeug (im Auftrag plus 100000).</summary>
    public const int AgencyVehicle = 2;

    /// <summary>Artikel (<c>ExtKeyArtikel</c>, <c>ITEM_ID</c> der Art 1).</summary>
    public const int Item = 3;

    /// <summary>Zuteilung (<c>ITEM_ID</c> der Arten 2 und 3).</summary>
    public const int Assignment = 4;

    /// <summary>Alle Arten in fester Reihenfolge.</summary>
    public static IReadOnlyList<int> All { get; } = [Vehicle, AgencyVehicle, Item, Assignment];

    /// <summary><c>true</c> für eine der vier Arten.</summary>
    public static bool IsValid(int kind) => kind is Vehicle or AgencyVehicle or Item or Assignment;
}

/// <summary>Startwert eines Zählers (XR-16).</summary>
/// <param name="Kind">Art (<see cref="ExternalKeyKinds"/>).</param>
/// <param name="NextValue">Nächster zu vergebender Schlüssel.</param>
public sealed record ExternalKeyCounterStart(int Kind, int NextValue);

/// <summary>Höchste alte Schlüssel je Art bei der Einführung (XR-16).</summary>
/// <param name="MaxVehicle">Höchster <c>Vehicle.LegacyId</c> oder 0.</param>
/// <param name="MaxAgencyVehicle">Höchster <c>AgencyVehicle.LegacyId</c> oder 0.</param>
/// <param name="MaxItem">Höchster <c>ItemDefinition.LegacyId</c> oder 0.</param>
/// <param name="MaxNumericItemNumber">Grösste rein numerische Artikelnummer oder 0.</param>
/// <param name="MaxAssignment">Höchster <c>OrderTaskAssignment.LegacyId</c> oder 0.</param>
public sealed record ExternalKeyLegacyMaxima(int MaxVehicle, int MaxAgencyVehicle, int MaxItem, int MaxNumericItemNumber, int MaxAssignment);

/// <summary>
/// Regeln der Schlüssel (XR-15 bis XR-19). Übernommene Datensätze behalten ihren alten Schlüssel
/// (<c>LegacyId</c>), neue bekommen den nächsten Wert eines eigenen Zählers; ein vergebener Schlüssel
/// ändert sich nie mehr.
/// </summary>
public static class ExternalKeyRules
{
    /// <summary>Abstand der Agenturfahrzeuge im Auftrag (<c>DESCRIPTION2</c>) und in der Rückdatei.</summary>
    public const int AgencyVehicleOffset = 100_000;

    /// <summary>Fahrzeugschlüssel bleiben darunter: ab hier gilt ein Schlüssel als Agenturfahrzeug.</summary>
    public const int VehicleKeyLimit = 100_000;

    /// <summary>
    /// Wählt den Schlüssel eines neuen Eintrags: der alte Schlüssel, wenn vorhanden und grösser 0,
    /// sonst der nächste Wert des Zählers.
    /// </summary>
    /// <returns>Schlüssel und ob er der alte ist.</returns>
    public static (int Key, bool IsLegacy) Choose(int? legacyId, Func<int> nextCounterValue)
    {
        ArgumentNullException.ThrowIfNull(nextCounterValue);
        return legacyId is > 0 ? (legacyId.Value, true) : (nextCounterValue(), false);
    }

    /// <summary>
    /// Startwerte der Zähler (XR-16): je Art höchster alter Schlüssel plus 1, bei Artikeln zusätzlich
    /// über der grössten rein numerischen Artikelnummer. Fahrzeuge und Agenturfahrzeuge müssen unter
    /// 100000 bleiben, sonst <see cref="TabletRules.KeysVehicleRange"/>.
    /// </summary>
    public static TabletResult<IReadOnlyList<ExternalKeyCounterStart>> ComputeCounterStarts(ExternalKeyLegacyMaxima maxima)
    {
        ArgumentNullException.ThrowIfNull(maxima);

        var vehicle = Math.Max(maxima.MaxVehicle, 0) + 1;
        var agencyVehicle = Math.Max(maxima.MaxAgencyVehicle, 0) + 1;
        if (vehicle >= VehicleKeyLimit || agencyVehicle >= VehicleKeyLimit)
        {
            return TabletResult<IReadOnlyList<ExternalKeyCounterStart>>.Fail(
                TabletRules.KeysVehicleRange,
                "Die Fahrzeugschlüssel erreichen 100000; ab dort gälte ein Schlüssel als Agenturfahrzeug.");
        }

        var item = Math.Max(Math.Max(maxima.MaxItem, maxima.MaxNumericItemNumber), 0) + 1;
        var assignment = Math.Max(maxima.MaxAssignment, 0) + 1;
        IReadOnlyList<ExternalKeyCounterStart> starts =
        [
            new(ExternalKeyKinds.Vehicle, vehicle),
            new(ExternalKeyKinds.AgencyVehicle, agencyVehicle),
            new(ExternalKeyKinds.Item, item),
            new(ExternalKeyKinds.Assignment, assignment),
        ];
        return TabletResult<IReadOnlyList<ExternalKeyCounterStart>>.Ok(starts);
    }

    /// <summary><c>true</c>, wenn der Schlüssel zur Art passt (Fahrzeuge unter 100000, alle grösser 0).</summary>
    public static bool IsValidKey(int kind, int key) => kind switch
    {
        ExternalKeyKinds.Vehicle or ExternalKeyKinds.AgencyVehicle => key is > 0 and < VehicleKeyLimit,
        ExternalKeyKinds.Item or ExternalKeyKinds.Assignment => key > 0,
        _ => false,
    };

    /// <summary><c>DESCRIPTION2</c> eines Fahrzeugs im Auftrag: Agenturfahrzeug plus 100000.</summary>
    public static int OrderVehicleKey(bool isAgencyVehicle, int key) => isAgencyVehicle ? key + AgencyVehicleOffset : key;

    /// <summary>Fahrzeugschlüssel aus <c>DESCRIPTION2</c> der Rückdatei (XR-23): ab 100000 Agenturfahrzeug.</summary>
    public static (int Kind, int Key) FromReturnVehicleKey(int value) =>
        value >= AgencyVehicleOffset ? (ExternalKeyKinds.AgencyVehicle, value - AgencyVehicleOffset) : (ExternalKeyKinds.Vehicle, value);

    /// <summary>
    /// Schlüssel der Zuteilung aus <c>ITEM_ID</c> der Arten 2 und 3 (XR-19): Enthält der Wert einen
    /// Bindestrich, zählen nur die Ziffern dahinter.
    /// </summary>
    public static bool TryParseAssignmentKey(string? itemId, out int key)
    {
        key = 0;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        var text = itemId.Trim();
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            text = new string(text[(dash + 1)..].Where(char.IsAsciiDigit).ToArray());
        }

        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out key) && key > 0;
    }
}

/// <summary>
/// Schlüssel einer Sache in den Dateien (Tabelle <c>tablet.external_keys</c>, XR-15). Eindeutig je
/// (Art, Sache) und (Art, Schlüssel); ändert sich nach dem Anlegen nie.
/// </summary>
public sealed class TabletExternalKey : AuditableEntity<Guid>
{
    private TabletExternalKey(Guid id, int kind, Guid entityId, int externalKey, bool isLegacy)
        : base(id)
    {
        Kind = kind;
        EntityId = entityId;
        ExternalKey = externalKey;
        IsLegacy = isLegacy;
    }

    private TabletExternalKey()
    {
    }

    /// <summary>Art (<see cref="ExternalKeyKinds"/>).</summary>
    public int Kind { get; private set; }

    /// <summary>Die Sache im anderen Modul (Fahrzeug, Agenturfahrzeug, Artikel, Zuteilung).</summary>
    public Guid EntityId { get; private set; }

    /// <summary>Der Schlüssel in den Dateien.</summary>
    public int ExternalKey { get; private set; }

    /// <summary><c>true</c>, wenn der Schlüssel der alte Datenbankschlüssel ist.</summary>
    public bool IsLegacy { get; private set; }

    /// <summary>Legt einen Eintrag an.</summary>
    /// <exception cref="ArgumentException">Art, Sache oder Schlüssel sind ungültig.</exception>
    public static TabletExternalKey Create(Guid id, int kind, Guid entityId, int externalKey, bool isLegacy)
    {
        if (id == Guid.Empty || entityId == Guid.Empty)
        {
            throw new ArgumentException("Id und Sache des Schlüssels sind Pflicht.", nameof(id));
        }

        if (!ExternalKeyKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Schlüsselart.");
        }

        if (!ExternalKeyRules.IsValidKey(kind, externalKey))
        {
            throw new ArgumentOutOfRangeException(nameof(externalKey), externalKey, "Der Schlüssel passt nicht zur Art.");
        }

        return new TabletExternalKey(id, kind, entityId, externalKey, isLegacy);
    }
}

/// <summary>Zähler je Schlüsselart (Tabelle <c>tablet.key_counters</c>, XR-16).</summary>
public sealed class TabletKeyCounter : AuditableEntity<Guid>
{
    private TabletKeyCounter(Guid id, int kind, int nextValue)
        : base(id)
    {
        Kind = kind;
        NextValue = nextValue;
    }

    private TabletKeyCounter()
    {
    }

    /// <summary>Art (<see cref="ExternalKeyKinds"/>).</summary>
    public int Kind { get; private set; }

    /// <summary>Nächster zu vergebender Schlüssel.</summary>
    public int NextValue { get; private set; }

    /// <summary>Legt den Zähler an (Einführung).</summary>
    public static TabletKeyCounter Create(Guid id, int kind, int nextValue)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Die Id des Zählers fehlt.", nameof(id));
        }

        if (!ExternalKeyKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Schlüsselart.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(nextValue, 1);
        return new TabletKeyCounter(id, kind, nextValue);
    }

    /// <summary>Hebt den Zähler an; ein Zähler sinkt nie (vergebene Schlüssel bleiben eindeutig).</summary>
    /// <returns><c>true</c>, wenn sich der Wert geändert hat.</returns>
    public bool RaiseTo(int nextValue)
    {
        if (nextValue <= NextValue)
        {
            return false;
        }

        NextValue = nextValue;
        return true;
    }
}
