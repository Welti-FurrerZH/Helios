using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Gemeinsame Teile der Übernahme des Dossiers (Paket D7; Entwurf Dossier, Abschnitt 7): Bericht
// mit einem Teil je Alttabelle, Rahmen der Befehle und das Nachschlagen im neuen System. Bericht,
// Befunde, Lesen in Blöcken und der Ablauf je Alttabelle kommen aus der Übernahme des Auftrags
// (OrderImportSupport.cs), damit alle Befehle der Geschäftsmasken gleich berichten.

/// <summary>
/// Ergebnis eines Befehls der Übernahme des Dossiers. Ein Befehl liest mehrere Alttabellen; je Tabelle
/// gibt es einen Teil mit eigenen Zählern. Nennt Zeilen nur mit ihren alten Schlüsseln.
/// </summary>
public sealed class DossierImportReport
{
    public string Command { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Zeilen übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    /// <summary>Feststellungen, die keinem Teil gehören.</summary>
    public List<string> Issues { get; } = [];

    /// <summary>Ein Teil je gelesener Alttabelle, in der Reihenfolge der Verarbeitung.</summary>
    public List<OrderImportReport> Parts { get; } = [];

    /// <summary>Zeilen, die in diesem Lauf fehlgeschlagen sind (über alle Teile).</summary>
    public int Failed => Parts.Sum(part => part.Failed);

    /// <summary>Legt einen Teil an und hängt ihn an.</summary>
    public OrderImportReport AddPart(string tables)
    {
        var part = new OrderImportReport
        {
            Command = Command,
            Tables = tables,
            DryRun = DryRun,
            LegacyCompanyId = LegacyCompanyId,
        };
        Parts.Add(part);
        return part;
    }
}

/// <summary>Rahmen jedes Befehls des Dossiers: Abbruch, Ausgabe und Bericht wie bei den übrigen Übernahmen.</summary>
internal static class DossierImportRunner
{
    /// <summary>Zeilen je Block beim Lesen fremder Exporte (nur Schlüssel).</summary>
    private const int KeyBlockSize = 5000;

    /// <summary>Führt den Befehl aus; 0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen.</summary>
    public static async Task<int> RunAsync(string? reportPath, Func<Task<DossierImportReport>> body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        DossierImportReport report;
        try
        {
            report = await body();
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return 1;
        }
        catch (JsonException exception)
        {
            await Console.Error.WriteLineAsync("Abbruch: Ein Export ist kein gültiges JSON: " + exception.Message);
            return 1;
        }
        catch (DbUpdateException exception)
        {
            await Console.Error.WriteLineAsync(
                "Abbruch beim Speichern: " + (exception.InnerException?.Message ?? exception.Message) +
                " Bereits gespeicherte Blöcke bleiben bestehen; der Lauf lässt sich wiederholen.");
            return 1;
        }
        catch (ConcurrencyConflictException exception)
        {
            // HeliosDbContext meldet so auch eine Verletzung eines eindeutigen Index.
            await Console.Error.WriteLineAsync(
                "Abbruch beim Speichern (eindeutiger Wert bereits vergeben oder gleichzeitige Änderung): " +
                (exception.InnerException?.InnerException?.Message ?? exception.Message) +
                " Bereits gespeicherte Blöcke bleiben bestehen; der Lauf lässt sich wiederholen.");
            return 1;
        }

        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        foreach (var part in report.Parts)
        {
            Console.WriteLine(part.Summary());
            foreach (var issue in part.Issues)
            {
                Console.WriteLine("  ! " + issue);
            }
        }

        if (reportPath is not null)
        {
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Pfad einer Datei im Export-Ordner, oder <c>null</c>, wenn sie fehlt (der Teil entfällt dann).</summary>
    public static string? OptionalFile(string exportDirectory, string fileName)
    {
        var path = Path.Combine(Path.GetFullPath(exportDirectory), fileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Liest Schlüssel, Firma und Löschkennzeichen eines fremden Exports als Strom (die Datei
    /// <c>tblOrder.json</c> ist wegen der Texte gross); <c>null</c>, wenn die Datei fehlt.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, LegacyKeyRow>?> ReadKeysAsync(
        string? path,
        Func<JsonElement, LegacyKeyRow> parse,
        CancellationToken cancellationToken)
    {
        if (path is null)
        {
            return null;
        }

        var rows = new Dictionary<int, LegacyKeyRow>();
        try
        {
            await foreach (var block in OrderRowReader.ReadBlocksAsync(path, parse, KeyBlockSize, null, cancellationToken))
            {
                foreach (var row in block)
                {
                    rows.TryAdd(row.Id, row);
                }
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{path}' ist kein gültiges JSON: {exception.Message}", exception);
        }

        return rows;
    }
}

/// <summary>Die Dateien des Exports der Schritte: die ganze Datei oder ihre Scheiben (Entwurf 7).</summary>
public static partial class DossierStepFiles
{
    /// <summary>
    /// <c>tblProjectDetailStep.json</c> oder <c>tblProjectDetailStep.1.json</c>, <c>.2.json</c> … (nach
    /// Nummer sortiert). Beides zugleich ist ein Abbruch: Unklar wäre, welche Fassung gilt.
    /// </summary>
    public static IReadOnlyList<string> Find(string exportDirectory, string fileName)
    {
        var directory = Path.GetFullPath(exportDirectory);
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException($"Der Ordner '{directory}' fehlt.");
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var slices = Directory.EnumerateFiles(directory, stem + ".*.json")
            .Select(path => (Path: path, Match: SliceName().Match(Path.GetFileName(path))))
            .Where(entry => entry.Match.Success && string.Equals(entry.Match.Groups["stem"].Value, stem, StringComparison.OrdinalIgnoreCase))
            .Select(entry => (entry.Path, Number: long.Parse(entry.Match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture)))
            .OrderBy(entry => entry.Number)
            .Select(entry => entry.Path)
            .ToList();
        var whole = Path.Combine(directory, fileName);

        if (slices.Count > 0 && File.Exists(whole))
        {
            throw new InvalidDataException(
                $"Im Ordner '{directory}' liegen '{fileName}' und Scheiben '{stem}.<n>.json'; bitte nur das eine oder das andere.");
        }

        if (slices.Count > 0)
        {
            return slices;
        }

        return File.Exists(whole)
            ? [whole]
            : throw new InvalidDataException($"Die Datei '{whole}' (oder Scheiben '{stem}.<n>.json') fehlt.");
    }

    [GeneratedRegex(@"^(?<stem>.+)\.(?<number>[0-9]{1,9})\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SliceName();
}

/// <summary>Ein Kunde nach seinem alten Schlüssel: Id und die Angaben für die Anzeigekopie im Dossier.</summary>
internal sealed record DossierCustomerTarget(Guid Id, string Name, int Number);

/// <summary>Eine Projektcheckliste nach ihrem alten Schlüssel (auch eine gelöschte).</summary>
internal sealed record DossierChecklistTarget(Guid Id, bool IsProject);

/// <summary>Eine übernommene Offerte: Id und Nummer für die Anzeigekopie im Dossier.</summary>
internal sealed record DossierOfferTarget(Guid Id, string Number);

/// <summary>Ein gespeichertes Dossier mit den Angaben, die die Befehle brauchen.</summary>
internal sealed record DossierStored(Guid Id, int? LegacyId, long? Number, bool IsNumberAmbiguous, bool IsDeleted, Guid? ChecklistId)
{
    public DossierTarget ToTarget() => new(Id, LegacyId, IsDeleted, ChecklistId);
}

/// <summary>
/// Lädt die Datensätze, auf die ein Dossier verweist, nach ihrem Schlüssel des Altsystems, auch
/// gelöschte (ein Verweis darauf geht so nicht verloren). Nur lesend. Das Modul bietet keine Suche
/// nach dem alten Schlüssel an; gelesen wird deshalb wie bei Offerte und Auftrag über den DbContext.
/// </summary>
internal static class DossierImportLookups
{
    public static async Task<IReadOnlyDictionary<int, DossierCustomerTarget>> CustomersAsync(
        CustomerDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var customers = await context.Set<CustomerEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(customer => customer.TenantId == tenantId && customer.LegacyId != null)
            .Select(customer => new { customer.Id, LegacyId = customer.LegacyId!.Value, customer.Name, customer.Number })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, DossierCustomerTarget>(customers.Count);
        foreach (var customer in customers)
        {
            map.TryAdd(customer.LegacyId, new DossierCustomerTarget(customer.Id.Value, customer.Name, customer.Number));
        }

        return map;
    }

    /// <summary>Projektchecklisten und ihre Punkte nach <c>intChecklistID</c> bzw. <c>intChecklistDID</c>.</summary>
    public static async Task<(IReadOnlyDictionary<int, DossierChecklistTarget> Checklists, IReadOnlyDictionary<int, DossierPointTarget> Points)> ChecklistsAsync(
        ProjectDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        // Die Punkte werden mit der Checkliste immer mitgeladen, auch die gelöschten.
        var checklists = await context.Set<ProjectChecklist>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(checklist => checklist.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var byLegacyId = new Dictionary<int, DossierChecklistTarget>();
        var points = new Dictionary<int, DossierPointTarget>();
        foreach (var checklist in checklists)
        {
            if (checklist.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, new DossierChecklistTarget(checklist.Id.Value, checklist.IsProject));
            }

            foreach (var step in checklist.Steps)
            {
                if (step.LegacyId is { } stepId)
                {
                    points.TryAdd(stepId, new DossierPointTarget(step.Id.Value, checklist.Id.Value));
                }
            }
        }

        return (byLegacyId, points);
    }

    /// <summary>Offerten nach <c>tblQuotation.intQuotationID</c> (Befehl «offers»); leer, solange keine übernommen sind.</summary>
    public static async Task<IReadOnlyDictionary<int, DossierOfferTarget>> OffersAsync(
        QuotationDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var offers = await context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(offer => offer.TenantId == tenantId && offer.LegacyId != null)
            .Select(offer => new { offer.Id, LegacyId = offer.LegacyId!.Value, offer.Number })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, DossierOfferTarget>(offers.Count);
        foreach (var offer in offers)
        {
            map.TryAdd(offer.LegacyId, new DossierOfferTarget(offer.Id.Value, offer.Number));
        }

        return map;
    }

    /// <summary>Übernommene Aufträge nach <c>tblOrder.intOrderID</c> (Befehl «orders»), auch gelöschte.</summary>
    public static async Task<IReadOnlyDictionary<int, DossierOrderTarget>> OrdersAsync(
        OrderDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var orders = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.LegacyId != null)
            .Select(order => new { order.Id, LegacyId = order.LegacyId!.Value, order.IsDeleted, order.DossierId })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, DossierOrderTarget>(orders.Count);
        foreach (var order in orders)
        {
            map.TryAdd(order.LegacyId, new DossierOrderTarget(order.Id.Value, order.IsDeleted, order.DossierId));
        }

        return map;
    }

    /// <summary>Alle Dossiers des Mandanten (auch gelöschte und im neuen System angelegte).</summary>
    public static async Task<IReadOnlyList<DossierStored>> DossiersAsync(ProjectDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var dossiers = await context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId)
            .Select(dossier => new
            {
                dossier.Id,
                dossier.LegacyId,
                dossier.Number,
                dossier.IsNumberAmbiguous,
                dossier.IsDeleted,
                dossier.ChecklistId,
            })
            .ToListAsync(cancellationToken);

        return dossiers
            .Select(dossier => new DossierStored(
                dossier.Id.Value,
                dossier.LegacyId,
                dossier.Number,
                dossier.IsNumberAmbiguous,
                dossier.IsDeleted,
                dossier.ChecklistId))
            .ToList();
    }

    /// <summary>Übernommene Verknüpfungen «Auftrag im Dossier» nach <c>tblProjectDetail.intProjectDID</c>, auch gelöschte.</summary>
    public static async Task<IReadOnlyDictionary<int, DossierLinkTarget>> LinksAsync(ProjectDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var links = await context.Set<DossierOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.LegacyId != null)
            .Select(link => new { link.Id, LegacyId = link.LegacyId!.Value, link.DossierId, link.ChecklistId, link.IsDeleted })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, DossierLinkTarget>(links.Count);
        foreach (var link in links)
        {
            map.TryAdd(link.LegacyId, new DossierLinkTarget(link.Id.Value, link.DossierId.Value, link.ChecklistId, link.IsDeleted));
        }

        return map;
    }

    /// <summary>
    /// Anmeldenamen der übernommenen Benutzer nach alter Benutzernummer (Befehl «identity»); Benutzer
    /// gehören zu keiner Firma, ihre alte Nummer ist in der ganzen Datenbank eindeutig.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, string>> UserNamesAsync(SystemAdminDbContext context, CancellationToken cancellationToken)
    {
        var users = await context.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.LegacyId != null)
            .Select(user => new { LegacyId = user.LegacyId!.Value, user.UserName })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, string>(users.Count);
        foreach (var user in users)
        {
            map.TryAdd(user.LegacyId, user.UserName);
        }

        return map;
    }

    /// <summary>Alte Schlüssel → Id der gespeicherten Dossiers (für die Wiederholbarkeit).</summary>
    public static Dictionary<int, Guid> Known(IEnumerable<DossierStored> dossiers)
    {
        var map = new Dictionary<int, Guid>();
        foreach (var dossier in dossiers)
        {
            if (dossier.LegacyId is { } legacyId)
            {
                map.TryAdd(legacyId, dossier.Id);
            }
        }

        return map;
    }
}
