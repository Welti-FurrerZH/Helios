#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using Helios.LegacyImport;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>Exportdateien der WMS-Übernahme (Paket WU) in einem eigenen Ordner; alle Werte frei erfunden.</summary>
internal sealed class WmsImportTestFiles : IDisposable
{
    public static readonly Guid Tenant = Id(1);

    public WmsImportTestFiles() => Directory.CreateDirectory(Folder);

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "helios-wms-wu-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    /// <summary>Schreibt die Zeilen als Liste flacher Objekte, wie das Exportskript sie liefert.</summary>
    public string Write(string fileName, IEnumerable<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(Folder, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows.ToList()));
        return path;
    }

    public static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));

    public static (OrderImportRun Run, OrderImportReport Report) NewRun(string command, bool dryRun = false)
    {
        var report = new OrderImportReport { Command = command, DryRun = dryRun, LegacyCompanyId = 1 };
        return (new OrderImportRun(Tenant, dryRun, legacyCompanyId: 1, report), report);
    }

    /// <summary>Spalten jeder WMS-Zeile: Herkunft, Firma, Status und Prüfspalten.</summary>
    public static Dictionary<string, object?> Row(
        string idColumn,
        int id,
        bool deleted = false,
        string source = WmsImportSource.WmsDatabase,
        string created = "2021-03-04T10:00:00") => new()
    {
        [WmsImportSource.Column] = source,
        [idColumn] = id,
        ["intCompanyID"] = 1,
        ["dbStatus"] = deleted ? "D" : "A",
        ["dtmCreatedDate"] = created,
        ["strCreatedByName"] = "Muster",
        ["dtmUpdatedDate"] = "2022-05-06T11:00:00",
        ["strUpdatedByName"] = "Beispiel",
    };

    /// <summary>Eine Zeile mit weiteren Spalten.</summary>
    public static Dictionary<string, object?> With(Dictionary<string, object?> row, params (string Column, object? Value)[] values)
    {
        foreach (var (column, value) in values)
        {
            row[column] = value;
        }

        return row;
    }
}
#endif
