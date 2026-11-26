using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.Contracts;

/// <summary>Titel und Text eines Textblocks in einer Sprache (ohne Rückfall auf Deutsch).</summary>
/// <param name="Language">Sprachcode: de, fr, it oder en.</param>
/// <param name="Title">Titel des Textblocks (reiner Text).</param>
/// <param name="Text">
/// Vertragstext als formatierter Text nach <c>docs/druck/formatierte-texte.md</c> (geprüftes
/// HTML-Bruchstück). Die Oberfläche gibt ihn nur über ihre gemeinsamen Komponenten aus.
/// </param>
public sealed record ContractBlockTextDto(string Language, string Title, string Text);

/// <summary>Textblock eines Vertrags.</summary>
/// <param name="Id">Id des Textblocks; darauf verweist z. B. eine Vorlage.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intContractDetailID</c>), nur für migrierte Zeilen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Vertrags.</param>
/// <param name="Texts">Immer alle vier Sprachen in der Reihenfolge de, fr, it, en.</param>
public sealed record ContractBlockDto(Guid Id, int? LegacyId, int SortOrder, IReadOnlyList<ContractBlockTextDto> Texts);

/// <summary>Vertrag mit seinen nicht gelöschten Textblöcken.</summary>
/// <param name="Id">Id des Vertrags.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intContractID</c>), nur für migrierte Zeilen.</param>
/// <param name="SortOrder">Reihenfolge in Liste und Auswahllisten.</param>
/// <param name="Name">Name der Gruppe.</param>
/// <param name="DepartmentId">Bereich (Modul Systemverwaltung) oder <c>null</c> für alle Bereiche.</param>
/// <param name="Version">
/// Versionsmarke für die Erkennung gleichzeitiger Änderungen. Sie wechselt auch bei Änderungen
/// an den Textblöcken.
/// </param>
/// <param name="Blocks">Textblöcke nach Sortierung, dann nach Titel.</param>
public sealed record ContractDto(
    Guid Id,
    int? LegacyId,
    int SortOrder,
    string Name,
    Guid? DepartmentId,
    uint Version,
    IReadOnlyList<ContractBlockDto> Blocks);

/// <summary>Textblock in der Auswahlliste anderer Masken.</summary>
/// <param name="Id">Id des Textblocks.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für migrierte Zeilen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Vertrags.</param>
/// <param name="Title">Titel auf Deutsch.</param>
public sealed record ContractBlockOption(Guid Id, int? LegacyId, int SortOrder, string Title);

/// <summary>Vertrag in der Auswahlliste anderer Masken, mit den Titeln seiner Textblöcke (ohne Vertragstext).</summary>
public sealed record ContractOption(
    Guid Id,
    int? LegacyId,
    int SortOrder,
    string Name,
    Guid? DepartmentId,
    IReadOnlyList<ContractBlockOption> Blocks);

/// <summary>Titel und Text eines Textblocks in einer Sprache, wie sie die Maske sendet.</summary>
/// <param name="Language">Sprachcode: de, fr, it oder en.</param>
/// <param name="Title">Titel des Textblocks (reiner Text).</param>
/// <param name="Text">
/// Vertragstext als formatierter Text. Der Server prüft ihn bei jedem Speichern
/// (<see cref="ContractBlock.NormalizeText"/>): Was nicht zum erlaubten Vorrat gehört, entfällt;
/// reiner Text wird zu einem Absatz.
/// </param>
public sealed record ContractBlockTextInput(string? Language, string? Title, string? Text);

/// <summary>Textblock beim Speichern: ohne <c>Id</c> wird er angelegt, mit <c>Id</c> geändert.</summary>
/// <param name="Id">Id eines bestehenden Textblocks oder <c>null</c> für einen neuen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Vertrags.</param>
/// <param name="Texts">Texte je Sprache; eine Sprache, die fehlt, verliert ihre Texte.</param>
public sealed record ContractBlockInput(Guid? Id, int SortOrder, IReadOnlyList<ContractBlockTextInput>? Texts);

/// <summary>
/// Der ganze Inhalt der Maske «Vertrag». Textblöcke, die in <c>Blocks</c> fehlen, werden
/// gelöscht; fehlt die Liste ganz (<c>null</c>), bleiben die Textblöcke unverändert.
/// </summary>
public sealed record ContractInput(
    int SortOrder,
    string? Name,
    Guid? DepartmentId,
    IReadOnlyList<ContractBlockInput>? Blocks);

internal static class ContractMapping
{
    public static ContractDto ToDto(this Contract contract) =>
        new(
            contract.Id.Value,
            contract.LegacyId,
            contract.SortOrder,
            contract.Name,
            contract.DepartmentId,
            contract.Version,
            contract.ActiveBlocks
                .Select(block => new ContractBlockDto(
                    block.Id.Value,
                    block.LegacyId,
                    block.SortOrder,
                    block.GetTexts()
                        .Select(text => new ContractBlockTextDto(text.Language.Value, text.Title, text.Text))
                        .ToList()))
                .ToList());

    public static ContractOption ToOption(this Contract contract) =>
        new(
            contract.Id.Value,
            contract.LegacyId,
            contract.SortOrder,
            contract.Name,
            contract.DepartmentId,
            contract.ActiveBlocks
                .Select(block => new ContractBlockOption(
                    block.Id.Value,
                    block.LegacyId,
                    block.SortOrder,
                    block.Title))
                .ToList());

    /// <summary>
    /// Die Texte eines Textblocks für die Domäne. Unbekannte Sprachen hat der Validator schon
    /// abgelehnt; sie werden hier übergangen.
    /// </summary>
    public static IReadOnlyList<ContractBlockText> ToTexts(this ContractBlockInput block)
    {
        var texts = new List<ContractBlockText>();
        foreach (var entry in block.Texts ?? [])
        {
            if (entry is not null && LanguageCode.TryParse(entry.Language, out var language))
            {
                texts.Add(new ContractBlockText(language, entry.Title ?? string.Empty, entry.Text ?? string.Empty));
            }
        }

        return texts;
    }
}
