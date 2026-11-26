using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.TextDocuments;

// Lesezugriff für andere Masken (Offerte, Auftrag, Projekt-Checkliste, Kalkulationsvorlage,
// Druckvorlage: «Dokument wählen») und für den Druck:
//
//   var result = await sender.Send(new ListTextDocumentOptions(departmentId, "fr"), cancellationToken);
//   foreach (var group in result.Value) { ... group.Name ... group.Documents[0].RelativePath ... }
//
//   var trays = await sender.Send(new FindTextDocumentTrays(departmentId, "Offerte.dot"), cancellationToken);
//
// Im Altsystem lesen diese Masken die Dokumente über usp_SYST_GetTextDocument, der Druck liest
// die Papierschächte über usp_SYST_GetTextDocumentByFile (clsPrinter.GetTrayByFileName), beides
// unabhängig vom Recht auf die Maske «Dokumente». Die Abfragen hier verlangen deshalb nur eine
// Anmeldung.

/// <summary>
/// Die Gruppen des Mandanten mit ihren Dokumenten für die Auswahl, sortiert nach der Sortierung.
/// </summary>
/// <param name="DepartmentId">
/// Bereich des Vorgangs: Es erscheinen die Gruppen dieses Bereichs und die Gruppen ohne Bereich.
/// Ohne Angabe erscheinen die Gruppen aller Bereiche.
/// </param>
/// <param name="Language">
/// Sprache des Vorgangs (de, fr, it, en): Es erscheinen die Dokumente dieser Sprache und die
/// Dokumente ohne Sprache. Ohne Angabe erscheinen die Dokumente aller Sprachen.
/// </param>
public sealed record ListTextDocumentOptions(Guid? DepartmentId = null, string? Language = null)
    : IQuery<IReadOnlyList<TextDocumentGroupOptionDto>>;

public sealed class ListTextDocumentOptionsValidator : AbstractValidator<ListTextDocumentOptions>
{
    public ListTextDocumentOptionsValidator()
    {
        RuleFor(query => query.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(TextDocumentRules.LanguageMessage);
    }
}

public sealed class ListTextDocumentOptionsHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTextDocumentOptions, IReadOnlyList<TextDocumentGroupOptionDto>>
{
    public async Task<Result<IReadOnlyList<TextDocumentGroupOptionDto>>> Handle(ListTextDocumentOptions query, CancellationToken cancellationToken)
    {
        var signedIn = TextDocumentSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Eine unbekannte Sprache lehnt die Validierung ab; ohne sie erscheinen alle Sprachen.
        var language = LanguageCode.TryParse(query.Language, out var parsed) ? parsed.Value : null;

        var groups = await repository.ListAsync(cancellationToken);
        var wanted = query.DepartmentId is { } departmentId && departmentId != Guid.Empty
            ? groups.Where(group => group.DepartmentId is null || group.DepartmentId == departmentId)
            : groups;

        IReadOnlyList<TextDocumentGroupOptionDto> result = TextDocumentMapping.Sorted(wanted)
            .Select(group => group.ToOptionDto(language))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Die Papierschächte, die für eine Vorlage hinterlegt sind (Altsystem:
/// <c>usp_SYST_GetTextDocumentByFile</c>, aufgerufen beim Druck eines Word-Dokuments).
/// </summary>
/// <param name="DepartmentId">
/// Bereich, in dem gedruckt wird: Gesucht wird zuerst in seinen Gruppen, dann in den Gruppen
/// ohne Bereich. Ohne Angabe wird in allen Gruppen gesucht.
/// </param>
/// <param name="FileName">Dateiname der Vorlage ohne Verzeichnis; Gross- und Kleinschreibung zählt nicht.</param>
public sealed record FindTextDocumentTrays(Guid? DepartmentId, string? FileName) : IQuery<TextDocumentTraysDto>;

public sealed class FindTextDocumentTraysValidator : AbstractValidator<FindTextDocumentTrays>
{
    public FindTextDocumentTraysValidator()
    {
        RuleFor(query => query.FileName)
            .NotEmpty().WithMessage(TextDocumentRules.FileNameRequiredMessage)
            .MaximumLength(TextDocument.FileNameMaxLength);
    }
}

public sealed class FindTextDocumentTraysHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<FindTextDocumentTrays, TextDocumentTraysDto>
{
    public async Task<Result<TextDocumentTraysDto>> Handle(FindTextDocumentTrays query, CancellationToken cancellationToken)
    {
        var signedIn = TextDocumentSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var fileName = (query.FileName ?? string.Empty).Trim();
        if (fileName.Length == 0)
        {
            return Result.Ok(TextDocumentTraysDto.None);
        }

        var groups = await repository.ListAsync(cancellationToken);
        var wanted = query.DepartmentId is { } departmentId && departmentId != Guid.Empty
            ? groups.Where(group => group.DepartmentId is null || group.DepartmentId == departmentId)
            : groups;

        // Das Altsystem nimmt die zufällig erste Zeile und beachtet gelöschte Dokumente. Hier
        // gilt eine feste Reihenfolge: Gruppen des Bereichs vor Gruppen ohne Bereich, dann die
        // Sortierung; gelöschte Dokumente zählen nicht.
        var match = wanted
            .OrderBy(group => group.DepartmentId is null ? 1 : 0)
            .ThenBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.CreatedAt)
            .ThenBy(group => group.Id.Value)
            .SelectMany(group => TextDocumentMapping.Sorted(group.ActiveDocuments))
            .FirstOrDefault(document => string.Equals(document.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        return Result.Ok(match is null
            ? TextDocumentTraysDto.None
            : new TextDocumentTraysDto(true, match.FirstPageTray, match.OtherPagesTray));
    }
}
