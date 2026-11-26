using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>Druckvorlage für die Auswahl beim Druck einer Offerte.</summary>
/// <param name="Id">Die Druckvorlage.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="DepartmentId">Bereich der Vorlage; <c>null</c> = für alle Bereiche.</param>
/// <param name="Usage">Verwendung: <c>quotation</c> (Offerte) oder <c>general</c> (alle Dokumente).</param>
/// <param name="HasContract">Die Vorlage nennt einen Abschnitt eines Vertrags; er wird als zweites PDF gedruckt (Stufe 2).</param>
public sealed record OfferTemplateOption(Guid Id, string Name, Guid? DepartmentId, string Usage, bool HasContract = false);

/// <summary>
/// Inhalt einer Druckvorlage in einer Sprache. Die vier Texte sind formatierter Text
/// (<c>docs/druck/formatierte-texte.md</c>); ein Text, den die Vorlage in der Sprache nicht
/// führt, steht auf Deutsch.
/// </summary>
/// <param name="Usage">Verwendung: <c>general</c>, <c>quotation</c>, <c>order</c> oder <c>invoice</c>.</param>
/// <param name="Language">Sprache, in der die Texte geliefert wurden.</param>
/// <param name="Body">Haupttext («Word Vorlage»).</param>
/// <param name="Advertisement">Werbetext.</param>
/// <param name="Footer">Fusstext.</param>
/// <param name="Closing">Grussformel.</param>
/// <param name="MailTextId">Mailtext der Vorlage (für den Versand, Paket 5); <c>null</c> ohne.</param>
/// <param name="MailTextBlockId">Textblock des Mailtexts; <c>null</c> ohne.</param>
/// <param name="ContractId">Vertrag der Vorlage; <c>null</c> ohne.</param>
/// <param name="ContractBlockId">Abschnitt des Vertrags; <c>null</c> ohne.</param>
public sealed record OfferTemplateContent(
    Guid Id,
    string Name,
    string Usage,
    string Language,
    string Body,
    string Advertisement,
    string Footer,
    string Closing,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? ContractId,
    Guid? ContractBlockId);

/// <summary>
/// Druckvorlagen für den Druck der Offerte (Anbieter: Modul Dokumente, <c>ListTemplateOptions</c>
/// und <c>GetTemplateContent</c>; Entwurf «Offerte» 6.2, Paket 4).
/// </summary>
public interface IOfferTemplateSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Vorlagen mit Verwendung «Offerte» oder «alle Dokumente», des Bereichs oder ohne Bereich
    /// (Register A-040), sortiert nach Bezeichnung.
    /// </summary>
    /// <param name="departmentId">Bereich der Offerte; <c>null</c> = Vorlagen aller Bereiche.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<OfferTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>Die Texte einer Vorlage in der Sprache des Dokuments, ersatzweise Deutsch.</summary>
    /// <param name="templateId">Die Druckvorlage.</param>
    /// <param name="language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Inhalt; <c>NotFoundError</c>, wenn es die Vorlage nicht gibt.</returns>
    Task<Result<OfferTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Vorlagen zur
/// Auswahl; der Inhalt einer Vorlage scheitert mit «nicht verfügbar».
/// </summary>
public sealed class UnavailableOfferTemplateSource : IOfferTemplateSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OfferTemplateOption>>> ListAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OfferTemplateOption>>([]));

    /// <inheritdoc />
    public Task<Result<OfferTemplateContent>> GetContentAsync(Guid templateId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<OfferTemplateContent>(IntegrationErrors.Unavailable("offer_template_source")));
}
