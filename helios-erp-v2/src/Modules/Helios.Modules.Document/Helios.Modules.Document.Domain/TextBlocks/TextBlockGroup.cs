using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>
/// Gruppe von Textblöcken mit ihren Textblöcken, z. B. «Offerte» mit «Einleitung»,
/// «Zahlungsbedingungen», «Versicherung».
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextBlockGroup</c> mit den Zeilen aus
/// <c>tblTextBlock</c>, die auf sie zeigen. Die Maske «Textblock» lädt und speichert beide
/// Tabellen gemeinsam; hier sind es ein Aggregat und seine Kind-Entitäten.
/// </para>
/// <para>
/// Eine Gruppe gehört zu einem Bereich oder gilt für alle Bereiche (<see cref="DepartmentId"/>
/// leer). Der Bereich gehört zum Modul Systemverwaltung und wird hier nur als Id geführt.
/// </para>
/// <para>
/// Der Name der Gruppe liegt wie Titel und Text der Textblöcke je Sprache vor
/// (<c>intText1_tx_key</c> in <c>tblTextDetail</c>). Name und Titel sind reiner Text, der Text
/// eines Textblocks ist formatierter Text (siehe <see cref="TextBlock"/>).
/// </para>
/// </remarks>
public sealed class TextBlockGroup : AuditableEntity<TextBlockGroupId>
{
    public const int NameMaxLength = 200;

    /// <summary>Grösster Wert des Feldes «Sortierung» von Gruppen und Textblöcken.</summary>
    public const int SortOrderMax = 999_999;

    public const string GroupNameRequiredRule = "document.textblock.group_name_required";
    public const string GroupNameTooLongRule = "document.textblock.group_name_too_long";
    public const string DepartmentInvalidRule = "document.textblock.department_invalid";
    public const string SortOrderInvalidRule = "document.textblock.sort_order_invalid";
    public const string BlockTitleRequiredRule = "document.textblock.block_title_required";
    public const string BlockTitleTooLongRule = "document.textblock.block_title_too_long";
    public const string BlockTextTooLongRule = "document.textblock.block_text_too_long";
    public const string BlockDuplicateRule = "document.textblock.block_duplicate";
    public const string BlockNotFoundRule = "document.textblock.block_not_found";

    private readonly List<TextBlock> _blocks = [];

    private TextBlockGroup(TextBlockGroupId id)
        : base(id)
    {
    }

    private TextBlockGroup()
    {
    }

    /// <summary>
    /// Bereich, zu dem die Gruppe gehört (Id aus dem Modul Systemverwaltung); leer, wenn die
    /// Gruppe für alle Bereiche gilt.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Reihenfolge der Gruppe (Feld «Sortierung»).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Name der Gruppe auf Deutsch.</summary>
    public string Name { get; private set; } = string.Empty;

    public string NameFr { get; private set; } = string.Empty;

    public string NameIt { get; private set; } = string.Empty;

    public string NameEn { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblTextBlockGroup.intTextBlockGroupID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Textblöcke einschliesslich der gelöschten.</summary>
    public IReadOnlyCollection<TextBlock> Blocks => _blocks.AsReadOnly();

    /// <summary>Die nicht gelöschten Textblöcke.</summary>
    public IEnumerable<TextBlock> ActiveBlocks => _blocks.Where(block => !block.IsDeleted);

    public static TextBlockGroup Create(
        TextBlockGroupId id,
        Guid? departmentId,
        int sortOrder,
        TextBlockTranslations names,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Gruppe darf nicht leer sein.", nameof(id));
        }

        var group = new TextBlockGroup(id) { LegacyId = legacyId };
        group.Change(departmentId, sortOrder, names);
        return group;
    }

    /// <summary>Der Name der Gruppe in allen Sprachen.</summary>
    public TextBlockTranslations GetNames() => new(Name, NameFr, NameIt, NameEn);

    /// <summary>Ändert Bereich, Sortierung und Namen der Gruppe. Die Textblöcke bleiben unberührt.</summary>
    public void Change(Guid? departmentId, int sortOrder, TextBlockTranslations names)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Gruppe unberührt.
        if (departmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                DepartmentInvalidRule,
                "Der Bereich ist ungültig. Für alle Bereiche bleibt das Feld leer.");
        }

        var checkedSortOrder = TextBlockInput.SortOrder(sortOrder);
        var checkedNames = TextBlockInput.Names(
            names,
            NameMaxLength,
            GroupNameRequiredRule,
            GroupNameTooLongRule,
            "Der Name der Gruppe");

        DepartmentId = departmentId;
        SortOrder = checkedSortOrder;
        Name = checkedNames.De;
        NameFr = checkedNames.Fr;
        NameIt = checkedNames.It;
        NameEn = checkedNames.En;
    }

    /// <summary>Fügt der Gruppe einen Textblock hinzu.</summary>
    public TextBlock AddBlock(
        TextBlockId id,
        int sortOrder,
        TextBlockTranslations titles,
        TextBlockTranslations texts,
        int? legacyId = null)
    {
        EnsureNewBlockId(id);

        var block = new TextBlock(id, sortOrder, titles, texts, legacyId);
        Attach(block);
        return block;
    }

    /// <summary>Nur für die Datenübernahme: fügt einen Textblock hinzu, der im Altsystem bereits gelöscht ist.</summary>
    public TextBlock AddRemovedBlock(
        TextBlockId id,
        int sortOrder,
        TextBlockTranslations titles,
        TextBlockTranslations texts,
        int? legacyId,
        DateTimeOffset removedAt,
        string removedBy)
    {
        EnsureNewBlockId(id);

        var block = new TextBlock(id, sortOrder, titles, texts, legacyId);
        block.MarkDeleted(removedAt, removedBy);
        Attach(block);
        return block;
    }

    /// <summary>Ändert Sortierung, Titel und Text eines nicht gelöschten Textblocks.</summary>
    public void ChangeBlock(TextBlockId blockId, int sortOrder, TextBlockTranslations titles, TextBlockTranslations texts)
    {
        FindActiveBlock(blockId).Change(sortOrder, titles, texts);
    }

    /// <summary>
    /// Nur für die Datenübernahme: ersetzt den Text eines Textblocks in allen Sprachen, um die
    /// Formatierung des Altsystems nachzutragen. Gilt auch für einen gelöschten Textblock (er
    /// bleibt als Historie erhalten). Sortierung und Titel bleiben unberührt.
    /// </summary>
    public void ReplaceBlockTexts(TextBlockId blockId, TextBlockTranslations texts)
    {
        var block = _blocks.FirstOrDefault(entry => entry.Id == blockId)
            ?? throw new BusinessRuleViolationException(BlockNotFoundRule, "Der Textblock wurde nicht gefunden.");

        block.ReplaceTexts(texts);
    }

    /// <summary>Löscht einen Textblock. Er bleibt als Historie erhalten und steht nicht mehr zur Auswahl.</summary>
    public void RemoveBlock(TextBlockId blockId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveBlock(blockId).MarkDeleted(removedAt, removedBy);
    }

    private void Attach(TextBlock block)
    {
        // Der Textblock gehört zum Mandanten seiner Gruppe. Bei einer neuen Gruppe setzt der
        // Speicher-Interceptor den Mandanten an beiden.
        if (TenantId != Guid.Empty)
        {
            block.SetTenant(TenantId);
        }

        _blocks.Add(block);
    }

    private void EnsureNewBlockId(TextBlockId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Textblocks darf nicht leer sein.", nameof(id));
        }

        if (_blocks.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(BlockDuplicateRule, "Dieser Textblock ist bereits vorhanden.");
        }
    }

    private TextBlock FindActiveBlock(TextBlockId blockId) =>
        _blocks.FirstOrDefault(block => block.Id == blockId && !block.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            BlockNotFoundRule,
            "Der Textblock wurde nicht gefunden oder ist bereits gelöscht.");
}
