using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.Templates;

/// <summary>Meldungen der Maske «Druckvorlage», die schon vor dem Handler geprüft werden.</summary>
public static class TemplateRules
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";

    public const string UsageMessage = "Die Verwendung ist ungültig (erlaubt: general, quotation, order, invoice).";

    public const string FileNameMessage = "Der Dateiname darf keinen Pfad und keines der Zeichen \\ / : * ? \" < > | enthalten.";

    public const string ReferenceMessage = "Die Auswahl ist ungültig. Ohne Auswahl bleibt das Feld leer.";

    public const string ContractBlockMessage = "Ein Textblock des Vertrags kann nur zusammen mit dem Vertrag gewählt werden.";

    public const string MailTextBlockMessage = "Ein Textblock des Mailtextes kann nur zusammen mit dem Mailtext gewählt werden.";

    public const string LanguageMessage = "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en).";

    public const string TextDocumentMessage = "Das gewählte Dokument ist nicht mehr vorhanden. Bitte ein anderes wählen oder das Feld leeren.";

    public const string PrintLayoutMessage = "Das gewählte Drucklayout ist nicht mehr vorhanden. Bitte ein anderes wählen oder das Feld leeren (dann gilt die Vorgabe).";

    /// <summary>
    /// Ein Text der Vorlage ist in einer Sprache zu lang, gemessen am gespeicherten, formatierten
    /// Text. Die Zahl entspricht <see cref="Template.TextMaxLength"/>.
    /// </summary>
    public const string TextTooLongMessage = "Der Text ist zu lang: Mit der Formatierung sind je Sprache höchstens 100000 Zeichen möglich.";
}

/// <summary>Die Angaben einer Druckvorlage, die Anlegen und Ändern gemeinsam haben.</summary>
internal interface ITemplateFields
{
    Guid? DepartmentId { get; }

    string Name { get; }

    string Usage { get; }

    string? FileName { get; }

    Guid? ContractId { get; }

    Guid? ContractBlockId { get; }

    Guid? MailTextId { get; }

    Guid? MailTextBlockId { get; }

    Guid? TextDocumentId { get; }

    TemplateTextsDto? Body { get; }

    TemplateTextsDto? Advertisement { get; }

    TemplateTextsDto? Footer { get; }

    TemplateTextsDto? Closing { get; }

    /// <summary>Drucklayout; leer = Vorgabe des Bereichs bzw. der Firma.</summary>
    Guid? PrintLayoutId { get; }
}

internal static class TemplateSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Offerte, Auftrag und Rechnung wählen eine Druckvorlage. Die Auswahl verlangt deshalb kein
    /// Recht auf die Maske «Druckvorlage», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Druckvorlage wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError TemplateNotFound(Guid id) => new("Druckvorlage", id);

    /// <summary>
    /// Die Angaben eines Befehls als Angaben der Domäne. Eine unbekannte Verwendung lehnt die
    /// Validierung ab; hier wird sie noch einmal als Regelverstoss gemeldet (<c>null</c>).
    /// </summary>
    public static TemplateSettings? ToSettings(ITemplateFields fields) =>
        TemplateUsageCodes.TryParse(fields.Usage, out var usage)
            ? new TemplateSettings(
                fields.DepartmentId,
                fields.Name,
                usage,
                fields.FileName,
                fields.ContractId,
                fields.ContractBlockId,
                fields.MailTextId,
                fields.MailTextBlockId,
                fields.TextDocumentId,
                fields.Body.ToDomain(),
                fields.Advertisement.ToDomain(),
                fields.Footer.ToDomain(),
                fields.Closing.ToDomain(),
                fields.PrintLayoutId)
            : null;

    public static BusinessRuleError UsageInvalid() =>
        BusinessRuleError.FromException(new Helios.Shared.Domain.Exceptions.BusinessRuleViolationException(
            Template.UsageInvalidRule,
            TemplateRules.UsageMessage));

    public static BusinessRuleError TextDocumentNotFound() =>
        BusinessRuleError.FromException(new Helios.Shared.Domain.Exceptions.BusinessRuleViolationException(
            Template.TextDocumentNotFoundRule,
            TemplateRules.TextDocumentMessage));

    /// <summary>
    /// Prüft das Dokument, auf das die Vorlage neu verweist: Es muss in der Maske «Dokumente»
    /// stehen, also nicht gelöscht sein und zu einer nicht gelöschten Gruppe gehören. Ein Verweis,
    /// der sich nicht ändert (<paramref name="current"/>), wird nicht geprüft: Ein inzwischen
    /// gelöschtes Dokument bleibt an der Vorlage stehen, bis der Benutzer ein anderes wählt.
    /// </summary>
    /// <returns><c>null</c>, wenn nichts zu beanstanden ist.</returns>
    public static async Task<BusinessRuleError?> FindTextDocumentProblemAsync(
        ITextDocumentGroupRepository textDocuments,
        Guid? wanted,
        Guid? current,
        CancellationToken cancellationToken)
    {
        // Die leere Id lehnen Validierung und Domäne ab.
        if (wanted is not { } id || id == Guid.Empty || wanted == current)
        {
            return null;
        }

        var documentId = TextDocumentId.From(id);
        var groups = await textDocuments.ListAsync(cancellationToken);
        var exists = groups.Any(group => group.ActiveDocuments.Any(document => document.Id == documentId));

        return exists ? null : TextDocumentNotFound();
    }

    public static BusinessRuleError PrintLayoutNotFound() =>
        BusinessRuleError.FromException(new Helios.Shared.Domain.Exceptions.BusinessRuleViolationException(
            Template.PrintLayoutNotFoundRule,
            TemplateRules.PrintLayoutMessage));

    /// <summary>
    /// Prüft das Drucklayout, auf das die Vorlage neu verweist: Es muss in der Maske «Drucklayout»
    /// stehen (nicht gelöscht). Ein Verweis, der sich nicht ändert (<paramref name="current"/>), wird
    /// nicht geprüft: Ein inzwischen gelöschtes Layout bleibt stehen, der Druck nimmt dann die
    /// Vorgabe. Ohne Zugriff auf die Layouts (<paramref name="printLayouts"/> fehlt) gilt ein neuer
    /// Verweis als nicht vorhanden.
    /// </summary>
    /// <returns><c>null</c>, wenn nichts zu beanstanden ist.</returns>
    public static async Task<BusinessRuleError?> FindPrintLayoutProblemAsync(
        IPrintLayoutRepository? printLayouts,
        Guid? wanted,
        Guid? current,
        CancellationToken cancellationToken)
    {
        // Die leere Id lehnen Validierung und Domäne ab.
        if (wanted is not { } id || id == Guid.Empty || wanted == current)
        {
            return null;
        }

        var exists = printLayouts is not null && await printLayouts.ExistsAsync(PrintLayoutId.From(id), cancellationToken);
        return exists ? null : PrintLayoutNotFound();
    }

    /// <summary>
    /// Verhindert zwei aktive Vorlagen mit derselben Bezeichnung für dieselbe Verwendung und
    /// denselben Bereich (ohne Rücksicht auf Gross- und Kleinschreibung). Das Altsystem prüfte
    /// das nicht; in der Auswahl beim Drucken wären zwei gleich benannte Vorlagen aber nicht zu
    /// unterscheiden.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        ITemplateRepository repository,
        TemplateSettings settings,
        TemplateId? except,
        CancellationToken cancellationToken)
    {
        var key = Template.NormalizeNameKey(settings.Name);
        if (key.Length == 0)
        {
            return null;
        }

        var templates = await repository.ListAsync(cancellationToken);
        var exists = templates.Any(template =>
            template.NameKey == key
            && template.Usage == settings.Usage
            && template.DepartmentId == settings.DepartmentId
            && (except is null || template.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Druckvorlage", Template.NormalizeName(settings.Name)) : null;
    }
}

/// <summary>Prüfregeln, die Anlegen und Ändern gemeinsam haben.</summary>
/// <remarks>
/// Bewusst keine eigene Validator-Klasse: Die Registrierung der Validatoren erfasst jede Klasse
/// der Assembly und verlangt einen Konstruktor ohne Parameter. Die Längen von Bezeichnung und
/// Dateiname gelten für die Eingabe, wie sie ankommt; die Domäne prüft sie nach dem Entfernen von
/// Leerraum am Rand noch einmal. Die Länge der vier Texte (formatierter Text) wird wie in der
/// Domäne an der Zeichenkette gemessen, die gespeichert würde (<see cref="Template.NormalizeText"/>),
/// nicht an der Eingabe: Fremdes HTML (z. B. aus Word) ist vor der Prüfung oft um ein Vielfaches
/// länger als danach.
/// </remarks>
internal static class TemplateValidation
{
    public static void Fields<TCommand>(AbstractValidator<TCommand> validator)
        where TCommand : class, ITemplateFields
    {
        validator.RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TemplateRules.NameRequiredMessage)
            .MaximumLength(Template.NameMaxLength);
        validator.RuleFor(command => command.Usage)
            .Must(usage => TemplateUsageCodes.TryParse(usage, out _)).WithMessage(TemplateRules.UsageMessage);
        validator.RuleFor(command => command.FileName)
            .MaximumLength(Template.FileNameMaxLength)
            .Must(fileName => Template.IsValidFileName(fileName)).WithMessage(TemplateRules.FileNameMessage);

        validator.RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        validator.RuleFor(command => command.ContractId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        validator.RuleFor(command => command.MailTextId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        validator.RuleFor(command => command.TextDocumentId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        validator.RuleFor(command => command.PrintLayoutId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        validator.RuleFor(command => command.ContractBlockId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage)
            .Must((command, blockId) => blockId is null || command.ContractId is not null)
            .WithMessage(TemplateRules.ContractBlockMessage);
        validator.RuleFor(command => command.MailTextBlockId)
            .Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage)
            .Must((command, blockId) => blockId is null || command.MailTextId is not null)
            .WithMessage(TemplateRules.MailTextBlockMessage);

        // Ein fehlender Text (null) gilt als leer; die Regeln greifen nur, wenn er angegeben ist.
        validator.RuleFor(command => command.Body).ChildRules(texts => Texts(texts!));
        validator.RuleFor(command => command.Advertisement).ChildRules(texts => Texts(texts!));
        validator.RuleFor(command => command.Footer).ChildRules(texts => Texts(texts!));
        validator.RuleFor(command => command.Closing).ChildRules(texts => Texts(texts!));
    }

    private static void Texts(InlineValidator<TemplateTextsDto?> texts)
    {
        texts.RuleFor(value => value!.De).Must(text => FitsAsText(text)).WithMessage(TemplateRules.TextTooLongMessage);
        texts.RuleFor(value => value!.Fr).Must(text => FitsAsText(text)).WithMessage(TemplateRules.TextTooLongMessage);
        texts.RuleFor(value => value!.It).Must(text => FitsAsText(text)).WithMessage(TemplateRules.TextTooLongMessage);
        texts.RuleFor(value => value!.En).Must(text => FitsAsText(text)).WithMessage(TemplateRules.TextTooLongMessage);
    }

    private static bool FitsAsText(string? value) =>
        string.IsNullOrEmpty(value) || Template.NormalizeText(value).Length <= Template.TextMaxLength;
}
