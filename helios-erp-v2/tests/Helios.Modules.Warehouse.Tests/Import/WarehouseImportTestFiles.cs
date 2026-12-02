#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>Exportdateien der Übernahme des Lagers (Paket LU) in einem eigenen Ordner; alle Werte frei erfunden.</summary>
internal sealed class WarehouseImportTestFiles : IDisposable
{
    public static readonly Guid Tenant = Id(1);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-warehouse-lu-" + Guid.NewGuid().ToString("N"));

    public WarehouseImportTestFiles() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>Schreibt die Zeilen als Liste flacher Objekte, wie das Exportskript sie liefert.</summary>
    public string Write(string fileName, IEnumerable<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows.ToList()));
        return path;
    }

    public static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));

    public static (OrderImportRun Run, OrderImportReport Report) NewRun(string command, bool dryRun = false)
    {
        var report = new OrderImportReport { Command = command, DryRun = dryRun, LegacyCompanyId = 1 };
        return (new OrderImportRun(Tenant, dryRun, legacyCompanyId: 1, report), report);
    }

    /// <summary>Spalten, die jede Zeile trägt: Firma, Status und Prüfspalten.</summary>
    public static Dictionary<string, object?> Row(string idColumn, int id, bool deleted = false, int company = 1, string created = "2021-03-04T10:00:00") => new()
    {
        [idColumn] = id,
        ["intCompanyID"] = company,
        ["dbStatus"] = deleted ? "D" : "A",
        ["dtmCreatedDate"] = created,
        ["strCreatedByName"] = "Muster",
        ["dtmUpdatedDate"] = "2022-05-06T11:00:00",
        ["strUpdatedByName"] = "Beispiel",
    };

    /// <summary>Ein übernommener Ort für den Index der Befehle nach <c>warehouse-locations</c>.</summary>
    public static WarehouseLocationEntry Entry(
        int id,
        int? parent,
        StorageLocationKind kind,
        string name,
        int? mappingId,
        int? elementId,
        bool deleted = false) =>
        new(
            new StorageLocationId(Id(id)),
            parent is { } parentId ? new StorageLocationId(Id(parentId)) : null,
            kind,
            name,
            string.Empty,
            false,
            false,
            true,
            deleted,
            mappingId,
            elementId);
}
#endif
