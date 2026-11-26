using System.Globalization;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

// Bestell-PDF der Agentur Bestellung (R-41; Original: Liste «AgenturBestellung.lst» über
// usp_ORDE_LL_InitTempResourceGroupPerDay). Kette nach docs/druck/druckgrundlage.md: Daten →
// AgencyOrderPrintModel → AgencyOrderDocumentFactory → Drucklayout des Bereichs → IPdfRenderer.

/// <summary>Eine Ressource auf dem Bestell-PDF.</summary>
/// <param name="Number">Mitarbeiter- bzw. Fahrzeugnummer.</param>
/// <param name="Name">Name.</param>
/// <param name="Function">Funktion (nur Mitarbeiter); leer ohne.</param>
/// <param name="Time">Beginn ab Depot als <c>HH:mm</c>; leer ohne.</param>
/// <param name="Location">Standort der Zuteilung (nur Mitarbeiter); leer ohne.</param>
/// <param name="Duration">Dauer als <c>HH:mm</c>; leer ohne.</param>
/// <param name="Remarks">Bemerkung der Zuteilung.</param>
public sealed record AgencyOrderPrintResource(string Number, string Name, string Function, string Time, string Location, string Duration, string Remarks);

/// <summary>Eine Etappe auf dem Bestell-PDF mit ihren Adressen und den bestellten Ressourcen.</summary>
/// <param name="Label">«Nr.-A-Etappe».</param>
/// <param name="DossierNumber">Dossier-Nr.; leer ohne.</param>
/// <param name="Addresses">Lade- und Abladeadressen, je eine Zeile.</param>
/// <param name="Employees">Agenturmitarbeiter.</param>
/// <param name="Vehicles">Agenturfahrzeuge.</param>
public sealed record AgencyOrderPrintTask(
    string Label,
    string DossierNumber,
    IReadOnlyList<string> Addresses,
    IReadOnlyList<AgencyOrderPrintResource> Employees,
    IReadOnlyList<AgencyOrderPrintResource> Vehicles);

/// <summary>Alles, was das Bestell-PDF zeigt, als reiner Text (ausser den Bemerkungen).</summary>
public sealed record AgencyOrderPrintModel
{
    public required string AgencyName { get; init; }

    /// <summary>Anschrift der Agentur, eine Zeile je Eintrag.</summary>
    public IReadOnlyList<string> AgencyAddressLines { get; init; } = [];

    public required DateOnly Date { get; init; }

    /// <summary>Name des Dispositionsbereichs; leer, wenn er nicht bekannt ist.</summary>
    public string DepartmentName { get; init; } = string.Empty;

    /// <summary>Sachbearbeiter: der Benutzer, der das PDF erzeugt.</summary>
    public string ClerkName { get; init; } = string.Empty;

    public string ClerkPhone { get; init; } = string.Empty;

    public string ClerkEmail { get; init; } = string.Empty;

    /// <summary>«Bemerkungen» der Bestellung (formatierter Text).</summary>
    public string Remarks { get; init; } = string.Empty;

    public IReadOnlyList<AgencyOrderPrintTask> Tasks { get; init; } = [];
}

/// <summary>Bildet Druckmodell und Druckdokument des Bestell-PDF (reine Funktionen).</summary>
public static class AgencyOrderDocumentFactory
{
    /// <summary>Titel des Dokuments.</summary>
    public const string Title = "Agenturbestellung";

    /// <summary>Art einer Ladeadresse (<c>tblOrderAddress.intType</c> = 1); alle anderen sind Abladeadressen.</summary>
    private const int LoadAddressKind = 1;

    /// <summary>Das Druckmodell aus den bestellten Ressourcen einer Agentur.</summary>
    /// <param name="contact">Die Agentur.</param>
    /// <param name="date">Der Tag.</param>
    /// <param name="lines">Die bestellten Ressourcen dieser Agentur.</param>
    /// <param name="remarks">«Bemerkungen» der Bestellung.</param>
    /// <param name="departmentName">Name des Bereichs.</param>
    /// <param name="clerk">Der Benutzer; <c>null</c>, wenn er nicht bekannt ist.</param>
    /// <param name="dossierNumbers">Dossier-Nr. nach Id.</param>
    /// <param name="functionNames">Namen der Funktionen nach Id.</param>
    /// <param name="locationNames">Namen der Standorte nach Id.</param>
    public static AgencyOrderPrintModel ToModel(
        DispoAgencyContact contact,
        DateOnly date,
        IReadOnlyList<AgencyOrderLine> lines,
        string? remarks,
        string? departmentName,
        DispoUser? clerk,
        IReadOnlyDictionary<Guid, long?> dossierNumbers,
        IReadOnlyDictionary<Guid, string> functionNames,
        IReadOnlyDictionary<Guid, string> locationNames)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(dossierNumbers);
        ArgumentNullException.ThrowIfNull(functionNames);
        ArgumentNullException.ThrowIfNull(locationNames);

        var tasks = lines
            .GroupBy(line => line.Entry.TaskId)
            .Select(group => group.ToList())
            .OrderBy(group => group[0].Entry.OrderNumber)
            .ThenBy(group => group[0].Entry.TaskNumber)
            .Select(group =>
            {
                var entry = group[0].Entry;
                return new AgencyOrderPrintTask(
                    AgencyOrderFormat.TaskLabel(entry.OrderNumber, entry.TaskNumber),
                    entry.DossierId is { } dossierId && dossierNumbers.TryGetValue(dossierId, out var number)
                        ? AgencyOrderFormat.DossierNumber(number)
                        : string.Empty,
                    entry.Addresses.OrderBy(address => address.SortOrder).Select(AddressLine).Where(line => line.Length > 0).ToList(),
                    group.Where(line => line.Entry.Assignment.ResourceKind == DispoResourceKinds.AgencyEmployee)
                        .Select(line => Resource(line, functionNames, locationNames))
                        .ToList(),
                    group.Where(line => line.Entry.Assignment.ResourceKind == DispoResourceKinds.AgencyVehicle)
                        .Select(line => Resource(line, functionNames, locationNames))
                        .ToList());
            })
            .ToList();

        return new AgencyOrderPrintModel
        {
            AgencyName = contact.Name,
            AgencyAddressLines = contact.AddressLines.Where(line => !string.IsNullOrWhiteSpace(line)).ToList(),
            Date = date,
            DepartmentName = (departmentName ?? string.Empty).Trim(),
            ClerkName = (clerk?.DisplayName ?? string.Empty).Trim(),
            ClerkPhone = (clerk?.Phone ?? string.Empty).Trim(),
            ClerkEmail = (clerk?.Email ?? string.Empty).Trim(),
            Remarks = RichText.IsEmpty(remarks) ? string.Empty : RichText.Sanitize(remarks),
            Tasks = tasks,
        };
    }

    /// <summary>Das Druckdokument: Anschrift der Agentur, Kopfangaben, Bemerkungen und je Etappe ein Abschnitt.</summary>
    public static PrintDocument Build(AgencyOrderPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var address = model.AgencyAddressLines.Count > 0
            ? model.AgencyAddressLines
            : model.AgencyName.Length > 0 ? [model.AgencyName] : (IReadOnlyList<string>)[];

        var info = new List<PrintInfoLine> { new("Einsatztag", AgencyOrderFormat.Date(model.Date)) };
        AddInfo(info, "Bereich", model.DepartmentName);
        AddInfo(info, "Sachbearbeiter", model.ClerkName);
        AddInfo(info, "Telefon", model.ClerkPhone);
        AddInfo(info, "E-Mail", model.ClerkEmail);

        var blocks = new List<PrintBlock>
        {
            new PrintHeading($"{Title} für {AgencyOrderFormat.DateWithWeekday(model.Date)}"),
        };
        if (model.Remarks.Length > 0)
        {
            blocks.Add(new PrintRichText(model.Remarks));
        }

        if (model.Tasks.Count == 0)
        {
            blocks.Add(new PrintRichText(RichText.FromPlainText("Für diesen Tag ist keine Ressource bestellt.")));
        }

        foreach (var task in model.Tasks)
        {
            blocks.Add(new PrintSpacer(3));
            blocks.Add(new PrintHeading($"Auftrag {task.Label}", 2));
            var facts = new List<PrintInfoLine>();
            AddInfo(facts, "Dossier", task.DossierNumber);
            foreach (var line in task.Addresses)
            {
                var separator = line.IndexOf(": ", StringComparison.Ordinal);
                facts.Add(separator > 0 ? new PrintInfoLine(line[..separator], line[(separator + 2)..]) : new PrintInfoLine("Adresse", line));
            }

            if (facts.Count > 0)
            {
                blocks.Add(new PrintKeyValues(facts));
            }

            if (task.Employees.Count > 0)
            {
                blocks.Add(new PrintHeading("Mitarbeiter", 3));
                blocks.Add(new PrintTable(
                    [
                        new PrintTableColumn("Nr.", 12, PrintAlignment.Right),
                        new PrintTableColumn("Name", 0),
                        new PrintTableColumn("Funktion", 30),
                        new PrintTableColumn("Zeit / Standort", 32),
                        new PrintTableColumn("Dauer", 13),
                        new PrintTableColumn("Bemerkung", 0),
                    ],
                    task.Employees
                        .Select(resource => new PrintTableRow([resource.Number, resource.Name, resource.Function, TimeAndLocation(resource), resource.Duration, resource.Remarks]))
                        .ToList()));
            }

            if (task.Vehicles.Count > 0)
            {
                blocks.Add(new PrintHeading("Fahrzeuge", 3));
                blocks.Add(new PrintTable(
                    [
                        new PrintTableColumn("Nr.", 12, PrintAlignment.Right),
                        new PrintTableColumn("Name", 0),
                        new PrintTableColumn("Zeit", 20),
                        new PrintTableColumn("Dauer", 13),
                        new PrintTableColumn("Bemerkung", 0),
                    ],
                    task.Vehicles
                        .Select(resource => new PrintTableRow([resource.Number, resource.Name, resource.Time, resource.Duration, resource.Remarks]))
                        .ToList()));
            }
        }

        return new PrintDocument
        {
            Title = $"{Title} {model.AgencyName} {AgencyOrderFormat.Date(model.Date)}".Replace("  ", " ", StringComparison.Ordinal).Trim(),
            Language = "de",
            Address = address.Count > 0 ? new PrintAddressBlock(address) : null,
            Info = info,
            Blocks = blocks,
        };
    }

    /// <summary>
    /// Eine Adresse als Zeile wie im Original: «Ladeadresse: PLZ Ort, Strasse, Stockwerk, Firma, Name
    /// Vorname»; leere Teile entfallen (das Original setzte sie mit Kommas aneinander und wiederholte
    /// den Vornamen).
    /// </summary>
    public static string AddressLine(DispoTaskAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var parts = new[]
            {
                Join(" ", address.Zip, address.City),
                address.Street,
                address.Floor,
                address.Company,
                Join(" ", address.Name, address.FirstName),
            }
            .Select(part => (part ?? string.Empty).Trim())
            .Where(part => part.Length > 0)
            .ToList();
        return parts.Count == 0
            ? string.Empty
            : (address.Kind == LoadAddressKind ? "Ladeadresse" : "Abladeadresse") + ": " + string.Join(", ", parts);
    }

    private static AgencyOrderPrintResource Resource(
        AgencyOrderLine line,
        IReadOnlyDictionary<Guid, string> functionNames,
        IReadOnlyDictionary<Guid, string> locationNames)
    {
        var assignment = line.Entry.Assignment;
        return new AgencyOrderPrintResource(
            line.Resource.Number > 0 ? line.Resource.Number.ToString(CultureInfo.InvariantCulture) : string.Empty,
            line.Resource.Name,
            assignment.FunctionId is { } functionId && functionNames.TryGetValue(functionId, out var function) ? function : string.Empty,
            AgencyOrderFormat.Time(assignment.DepotTimeFrom),
            assignment.LocationId is { } locationId && locationNames.TryGetValue(locationId, out var location) ? location : string.Empty,
            AgencyOrderFormat.Duration(assignment.DepotTimeFrom, assignment.DepotTimeTo),
            assignment.SmsRemarks.Trim());
    }

    private static string TimeAndLocation(AgencyOrderPrintResource resource) =>
        resource.Location.Length == 0 ? resource.Time
        : resource.Time.Length == 0 ? resource.Location
        : $"{resource.Time} / {resource.Location}";

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Select(part => (part ?? string.Empty).Trim()).Where(part => part.Length > 0));

    private static void AddInfo(List<PrintInfoLine> lines, string label, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(new PrintInfoLine(label, value.Trim()));
        }
    }
}
