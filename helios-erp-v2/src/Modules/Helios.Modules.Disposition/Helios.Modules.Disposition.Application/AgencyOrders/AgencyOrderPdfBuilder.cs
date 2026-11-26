using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

/// <summary>
/// Drucklayout (Briefkopf) aus dem Modul Dokumente für das Bestell-PDF
/// (<c>docs/druck/druckgrundlage.md</c> Abschnitt 4). Adapter im Host:
/// <c>Integration/Disposition/AgencyOrderPrintLayoutSourceAdapter.cs</c> mit
/// <c>GetEffectivePrintLayout(TemplateId: null, DepartmentId)</c>: Vorgabe des Bereichs, sonst der
/// Firma, sonst die eingebaute Vorgabe (gleich wie <c>OrderPrintLayoutSourceAdapter</c>).
/// </summary>
/// <remarks>
/// Der Port gehört nach Vertrag M-2 nach <c>Common/Ports/</c>; er liegt hier, weil das Fundament (D1,
/// Entwurf 8.2) keinen Port zum Drucklayout führt und Paket D5 jenen Ordner nicht ändert (gleich wie
/// <c>IOrderPrintLayoutSource</c> im Auftrag).
/// </remarks>
public interface IAgencyOrderPrintLayoutSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Das wirksame Drucklayout des Bereichs; <c>null</c> ohne angeschlossenes Modul.</summary>
    /// <param name="departmentId">Der Dispositionsbereich der Bestellung.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<AgencyOrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken);
}

/// <summary>Seiteneinrichtung und Briefkopf eines Drucklayouts als fertige Teile des Druckdokuments.</summary>
/// <param name="Name">Bezeichnung des Layouts (für Hinweise).</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf mit Logo, Absenderzeile, Kopf- und Fusstext.</param>
public sealed record AgencyOrderPrintLayout(string Name, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein.</summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

/// <summary>Ersatz-Umsetzung ohne Modul Dokumente: kein Layout; das Bestell-PDF entsteht ohne Briefkopf.</summary>
public sealed class UnavailableAgencyOrderPrintLayoutSource : IAgencyOrderPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<AgencyOrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<AgencyOrderPrintLayout?>(null));
}

/// <summary>Was der Benutzer ist, der das PDF erzeugt oder sendet: Name und Kontakt für PDF und Mail.</summary>
/// <param name="User">Der Benutzer aus der Systemverwaltung; <c>null</c>, wenn er nicht bekannt ist.</param>
/// <param name="Name">Angezeigter Name, sonst der Anmeldename; leer, wenn beides fehlt.</param>
public sealed record AgencyOrderClerk(DispoUser? User, string Name);

/// <summary>
/// Erzeugt das Bestell-PDF (R-41): Namen lesen → <see cref="AgencyOrderDocumentFactory"/> →
/// Drucklayout des Bereichs (<see cref="IAgencyOrderPrintLayoutSource"/>) → <see cref="IPdfRenderer"/>.
/// Prüft keine Rechte und ändert nichts: Das tun die Abfrage <see cref="BuildAgencyOrderPdf"/> und
/// der Befehl <see cref="SendAgencyOrder"/>.
/// </summary>
public sealed class AgencyOrderPdfBuilder(
    IDispositionNames names,
    IDispositionResourceDirectory directory,
    IDispositionPrintLookups lookups,
    IAgencyOrderPrintLayoutSource layouts,
    IPdfRenderer renderer,
    ICurrentUser currentUser)
{
    /// <summary>Der angemeldete Benutzer als Sachbearbeiter (Original: <c>@intUserID</c> des Aufrufs).</summary>
    public async Task<AgencyOrderClerk> GetClerkAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.Id is { } userId
            ? await names.GetUserAsync(userId.Value, cancellationToken).ConfigureAwait(false)
            : null;
        var name = string.IsNullOrWhiteSpace(user?.DisplayName) ? (currentUser.UserName ?? string.Empty) : user.DisplayName;
        return new AgencyOrderClerk(user, name.Trim());
    }

    /// <summary>Erzeugt das PDF für die bestellten Ressourcen einer Agentur.</summary>
    /// <param name="contact">Die Agentur.</param>
    /// <param name="date">Der Tag.</param>
    /// <param name="departmentId">Der Dispositionsbereich.</param>
    /// <param name="lines">Die bestellten Ressourcen dieser Agentur.</param>
    /// <param name="remarks">«Bemerkungen» der gespeicherten Bestellung; leer ohne.</param>
    /// <param name="clerk">Der Sachbearbeiter.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<Result<AgencyOrderPdf>> BuildAsync(
        DispoAgencyContact contact,
        DateOnly date,
        Guid departmentId,
        IReadOnlyList<AgencyOrderLine> lines,
        string? remarks,
        AgencyOrderClerk clerk,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(clerk);
        var warnings = new List<string>();

        var department = (await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(entry => entry.Id == departmentId);
        if (!names.IsAvailable)
        {
            warnings.Add("Bereiche, Benutzer und Dossiers sind nicht angeschlossen; ihre Angaben fehlen auf der Bestellung.");
        }

        var dossierIds = lines.Select(line => line.Entry.DossierId).OfType<Guid>().Distinct().ToList();
        var dossierNumbers = new Dictionary<Guid, long?>();
        if (dossierIds.Count > 0)
        {
            foreach (var dossier in await names.GetDossiersAsync(dossierIds, cancellationToken).ConfigureAwait(false))
            {
                dossierNumbers.TryAdd(dossier.Id, dossier.Number);
            }
        }

        var functionNames = new Dictionary<Guid, string>();
        if (lines.Any(line => line.Entry.Assignment.FunctionId is not null))
        {
            foreach (var function in await directory.ListFunctionsAsync(cancellationToken).ConfigureAwait(false))
            {
                functionNames.TryAdd(function.Id, function.Name);
            }
        }

        IReadOnlyDictionary<Guid, string> locationNames = lines.Any(line => line.Entry.Assignment.LocationId is not null)
            ? await lookups.GetLocationNamesAsync(cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, string>();

        var model = AgencyOrderDocumentFactory.ToModel(contact, date, lines, remarks, department?.Name, clerk.User, dossierNumbers, functionNames, locationNames);
        if (model.ClerkName.Length == 0)
        {
            model = model with { ClerkName = clerk.Name };
        }

        var document = AgencyOrderDocumentFactory.Build(model);
        var layout = await layouts.GetAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            return Result.Fail<AgencyOrderPdf>(layout.Errors);
        }

        if (layout.Value is { } effective)
        {
            document = effective.ApplyTo(document);
        }
        else
        {
            warnings.Add("Das Drucklayout ist nicht angeschlossen; die Bestellung hat keinen Briefkopf.");
        }

        RenderedPdf pdf;
        try
        {
            pdf = await renderer.RenderAsync(document, cancellationToken).ConfigureAwait(false);
        }
        catch (PrintDocumentException exception)
        {
            var error = new BusinessRuleError($"Das PDF lässt sich nicht erstellen: {exception.Message}");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, AgencyOrderSupport.NotPrintableRule);
            return Result.Fail<AgencyOrderPdf>(error);
        }

        return Result.Ok(new AgencyOrderPdf(pdf.Content, AgencyOrderFormat.FileName(contact.Name, date), pdf.PageCount) { Warnings = warnings });
    }
}
