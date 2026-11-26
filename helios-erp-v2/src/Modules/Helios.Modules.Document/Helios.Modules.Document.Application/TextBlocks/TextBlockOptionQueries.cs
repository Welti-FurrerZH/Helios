using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.TextBlocks;

// Lesezugriff für andere Masken (Offerte, Auftrag, Rechnung, Vertrag: «Textblock einfügen»):
//
//   var result = await sender.Send(new ListTextBlockOptions(departmentId, "fr"), cancellationToken);
//   foreach (var group in result.Value) { ... group.Name ... group.Blocks[0].Text ... group.Blocks[0].TextPlain ... }
//
// «Text» ist formatierter Text (docs/druck/formatierte-texte.md) für Zielfelder, die selbst
// formatierten Text führen; «TextPlain» ist derselbe Text als reiner Text mit \n als
// Zeilenumbruch für Zielfelder, die reiner Text sind.
//
// Im Altsystem liest der Texteditor der Dokumente die Textblöcke über
// usp_SYST_GetTextBlockRecursive (Baum Gruppe > Textblock) und usp_SYST_GetTextBlock,
// unabhängig vom Recht auf die Maske «Textblock». Die Abfrage hier verlangt deshalb nur eine
// Anmeldung. Der Text wird beim Einfügen in das Dokument kopiert.

/// <summary>
/// Die Gruppen des Mandanten mit ihren Textblöcken für die Auswahl, in einer Sprache, sortiert
/// nach der Sortierung.
/// </summary>
/// <param name="DepartmentId">
/// Bereich des Dokuments: Es erscheinen die Gruppen dieses Bereichs und die Gruppen ohne Bereich.
/// Ohne Angabe erscheinen wie im Altsystem die Gruppen aller Bereiche.
/// </param>
/// <param name="Language">
/// Sprache der Texte (de, fr, it, en); ohne Angabe Deutsch. Ist ein Name, Titel oder Text in der
/// Sprache nicht erfasst, gilt für dieses Feld der deutsche. Der Text gilt als nicht erfasst,
/// wenn er kein sichtbares Zeichen enthält.
/// </param>
public sealed record ListTextBlockOptions(Guid? DepartmentId = null, string? Language = null)
    : IQuery<IReadOnlyList<TextBlockGroupOptionDto>>;

public sealed class ListTextBlockOptionsValidator : AbstractValidator<ListTextBlockOptions>
{
    public ListTextBlockOptionsValidator()
    {
        RuleFor(query => query.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(TextBlockRules.LanguageMessage);
    }
}

public sealed class ListTextBlockOptionsHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTextBlockOptions, IReadOnlyList<TextBlockGroupOptionDto>>
{
    public async Task<Result<IReadOnlyList<TextBlockGroupOptionDto>>> Handle(ListTextBlockOptions query, CancellationToken cancellationToken)
    {
        var signedIn = TextBlockSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Eine unbekannte Sprache lehnt die Validierung ab; ohne sie gilt hier Deutsch.
        var language = LanguageCode.TryParse(query.Language, out var parsed) ? parsed : LanguageCode.Default;

        var groups = await repository.ListAsync(cancellationToken);
        var wanted = query.DepartmentId is { } departmentId && departmentId != Guid.Empty
            ? groups.Where(group => group.DepartmentId is null || group.DepartmentId == departmentId)
            : groups;

        IReadOnlyList<TextBlockGroupOptionDto> result = TextBlockMapping.Sorted(wanted)
            .Select(group => group.ToOptionDto(language))
            .ToList();

        return Result.Ok(result);
    }
}
