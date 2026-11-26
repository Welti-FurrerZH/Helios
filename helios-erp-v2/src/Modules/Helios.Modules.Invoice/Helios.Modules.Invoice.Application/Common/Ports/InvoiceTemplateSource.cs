using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>Druckvorlage für die Auswahl beim Druck einer Rechnung.</summary>
/// <param name="Id">Die Druckvorlage.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="DepartmentId">Bereich der Vorlage; <c>null</c> = für alle Bereiche.</param>
/// <param name="Usage">Verwendung: <c>invoice</c> (Rechnung) oder <c>general</c> (alle Dokumente).</param>
public sealed record InvoiceTemplateOption(Guid Id, string Name, Guid? DepartmentId, string Usage);

/// <summary>
/// Inhalt einer Druckvorlage in einer Sprache. Die vier Texte sind formatierter Text
/// (<c>docs/druck/formatierte-texte.md</c>); ein Text, den die Vorlage in der Sprache nicht führt,
/// steht auf Deutsch.
/// </summary>
/// <param name="Usage">Verwendung: <c>general</c>, <c>quotation</c>, <c>order</c> oder <c>invoice</c>.</param>
/// <param name="Language">Sprache, in der die Texte geliefert wurden.</param>
/// <param name="Body">Haupttext («Word Vorlage»).</param>
/// <param name="Advertisement">Werbetext.</param>
/// <param name="Footer">Fusstext.</param>
/// <param name="Closing">Grussformel.</param>
/// <param name="MailTextId">Mailtext der Vorlage (für den Versand); <c>null</c> ohne.</param>
public sealed record InvoiceTemplateContent(
    Guid Id,
    string Name,
    string Usage,
    string Language,
    string Body,
    string Advertisement,
    string Footer,
    string Closing,
    Guid? MailTextId);

/// <summary>
/// Port P-R8, Teil 1 (Entwurf «Rechnung» 6.1): Druckvorlagen für den Druck der Rechnung, wie
/// <c>IOfferTemplateSource</c> der Offerte. Anbieter: Modul Dokumente (<c>ListTemplateOptions</c>,
/// <c>GetTemplateContent</c>). Adapter: <c>Integration/Invoice/Documents/InvoiceTemplateSourceAdapter.cs</c>
/// (Paket R7).
/// </summary>
public interface IInvoiceTemplateSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Vorlagen mit Verwendung «Rechnung» oder «alle Dokumente», des Bereichs oder ohne Bereich,
    /// sortiert nach Bezeichnung.
    /// </summary>
    /// <param name="departmentId">Bereich der Rechnung; <c>null</c> = Vorlagen aller Bereiche.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<InvoiceTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>Die Texte einer Vorlage in der Sprache des Dokuments, ersatzweise Deutsch.</summary>
    /// <param name="templateId">Die Druckvorlage.</param>
    /// <param name="language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Inhalt; <c>NotFoundError</c>, wenn es die Vorlage nicht gibt.</returns>
    Task<Result<InvoiceTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: keine Vorlagen zur Auswahl; der Inhalt einer Vorlage scheitert mit «nicht
/// verfügbar». Folge: Druck ohne Vorlage.
/// </summary>
public sealed class UnavailableInvoiceTemplateSource : IInvoiceTemplateSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<InvoiceTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<InvoiceTemplateOption>>([]));

    /// <inheritdoc />
    public Task<Result<InvoiceTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<InvoiceTemplateContent>(IntegrationErrors.Unavailable("invoice_template_source")));
}
