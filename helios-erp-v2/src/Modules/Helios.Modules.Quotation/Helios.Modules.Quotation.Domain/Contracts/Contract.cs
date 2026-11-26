using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>
/// Vertrag der Stammdaten: eine benannte Gruppe von Vertragstexten (Textblöcken), z. B. die
/// Allgemeinen Geschäftsbedingungen eines Bereichs.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblContract</c> (Gruppe) mit <c>tblContractDetail</c> (Textblock). Die Maske
/// «Vorlage» wählt eine Gruppe und daraus einen Textblock; dessen Text druckt
/// <c>usp_COMM_LL_GetTemplate</c> in der Sprache des Dokuments.
/// </para>
/// <para>
/// Der Bereich ist eine Angabe am Vertrag, kein Filter: Das Altsystem zeigt seit dem
/// 30.11.2021 alle Verträge der Firma (<c>usp_COMM_GetContract</c>). Er wird als Id des
/// Bereichs im Modul Systemverwaltung geführt.
/// </para>
/// </remarks>
public sealed class Contract : AuditableEntity<ContractId>
{
    public const int NameMaxLength = 200;

    /// <summary>Grösste zulässige Sortierung (Vertrag und Textblock).</summary>
    public const int SortOrderMax = 999_999;

    private readonly List<ContractBlock> _blocks = [];

    private Contract(ContractId id)
        : base(id)
    {
    }

    private Contract()
    {
    }

    /// <summary>Reihenfolge in Liste und Auswahllisten (Altsystem <c>intSort</c>).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Name der Gruppe (Altsystem <c>strDescription</c>); nicht sprachabhängig.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Bereich, zu dem der Vertrag gehört, oder <c>null</c> für alle Bereiche.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>
    /// Zähler der Änderungen am Vertrag samt Textblöcken. Er sorgt dafür, dass auch eine Änderung
    /// nur an einem Textblock die Zeile des Vertrags und damit dessen Versionsmarke ändert.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblContract.intContractID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die geladenen Textblöcke samt jenen, die in dieser Sitzung gelöscht wurden.</summary>
    public IReadOnlyCollection<ContractBlock> Blocks => _blocks.AsReadOnly();

    /// <summary>Die nicht gelöschten Textblöcke nach Sortierung, dann nach Titel.</summary>
    public IEnumerable<ContractBlock> ActiveBlocks => _blocks
        .Where(block => !block.IsDeleted)
        .OrderBy(block => block.SortOrder)
        .ThenBy(block => block.Title, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(block => block.Id.Value);

    /// <summary>
    /// Legt einen Vertrag an. Ein leerer Name ist hier zulässig, damit Altdaten unverändert
    /// übernommen werden können; die Anwendungsfälle verlangen ihn als Pflichtfeld.
    /// </summary>
    public static Contract Create(ContractId id, int sortOrder, string? name, Guid? departmentId, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Vertrags darf nicht leer sein.", nameof(id));
        }

        var contract = new Contract(id) { LegacyId = legacyId };
        contract.Apply(sortOrder, name, departmentId);
        return contract;
    }

    /// <summary>Ändert die Angaben des Vertrags.</summary>
    public void Change(int sortOrder, string? name, Guid? departmentId)
    {
        Apply(sortOrder, name, departmentId);
        Revision++;
    }

    /// <summary>Fügt einen Textblock hinzu.</summary>
    /// <param name="id">Id des neuen Textblocks.</param>
    /// <param name="sortOrder">Reihenfolge innerhalb des Vertrags.</param>
    /// <param name="texts">Titel und Text je Sprache; eine fehlende Sprache hat keine eigenen Texte.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public ContractBlock AddBlock(ContractBlockId id, int sortOrder, IEnumerable<ContractBlockText>? texts, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Textblocks darf nicht leer sein.", nameof(id));
        }

        if (_blocks.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "quotation.contract.block_duplicate",
                "Dieser Textblock ist bereits vorhanden.");
        }

        var block = new ContractBlock(id, sortOrder, texts, legacyId);
        _blocks.Add(block);
        Revision++;
        return block;
    }

    /// <summary>Ändert einen nicht gelöschten Textblock.</summary>
    public void ChangeBlock(ContractBlockId blockId, int sortOrder, IEnumerable<ContractBlockText>? texts)
    {
        FindActiveBlock(blockId).Change(sortOrder, texts);
        Revision++;
    }

    /// <summary>
    /// Ersetzt die Vertragstexte eines Textblocks in den genannten Sprachen, ohne Titel,
    /// Sortierung und die übrigen Sprachen zu berühren – auch bei einem gelöschten Textblock.
    /// Gedacht für die Datenübernahme, die bei früher übernommenen Zeilen die Formatierung des
    /// Altsystems nachträgt; die Maske ändert Textblöcke über <see cref="ChangeBlock"/>.
    /// </summary>
    /// <param name="blockId">Der Textblock, auch ein gelöschter.</param>
    /// <param name="texts">Formatierter Vertragstext je Sprache; er wird wie jeder Vertragstext geprüft.</param>
    /// <returns>
    /// <c>true</c>, wenn sich ein gespeicherter Text geändert hat. Nur dann zählt die Revision;
    /// ein Aufruf, der nichts ändert, lässt den Vertrag unberührt.
    /// </returns>
    public bool ReplaceBlockTexts(ContractBlockId blockId, IReadOnlyDictionary<LanguageCode, string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);

        var block = _blocks.FirstOrDefault(entry => entry.Id == blockId)
            ?? throw new BusinessRuleViolationException(
                "quotation.contract.block_not_found",
                "Der Textblock gehört nicht zu diesem Vertrag.");

        if (!block.ReplaceTexts(texts))
        {
            return false;
        }

        Revision++;
        return true;
    }

    /// <summary>Löscht einen Textblock. Er bleibt als Historie erhalten.</summary>
    public void RemoveBlock(ContractBlockId blockId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveBlock(blockId).MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>Löscht alle Textblöcke, z. B. wenn der Vertrag selbst gelöscht wird.</summary>
    public void RemoveAllBlocks(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var block in _blocks.Where(block => !block.IsDeleted))
        {
            block.MarkDeleted(removedAt, removedBy);
        }

        Revision++;
    }

    internal static void EnsureSortOrder(int sortOrder, string rule, string fieldName)
    {
        if (sortOrder is < 0 or > SortOrderMax)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} muss eine ganze Zahl von 0 bis {SortOrderMax} sein.");
        }
    }

    internal static string Limit(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return trimmed;
    }

    private void Apply(int sortOrder, string? name, Guid? departmentId)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Vertrag unberührt.
        EnsureSortOrder(sortOrder, "quotation.contract.sort_order_out_of_range", "Die Sortierung");
        var checkedName = Limit(name, NameMaxLength, "quotation.contract.name_too_long", "Der Name");
        if (departmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "quotation.contract.department_empty",
                "Der Bereich ist ungültig.");
        }

        SortOrder = sortOrder;
        Name = checkedName;
        DepartmentId = departmentId;
    }

    private ContractBlock FindActiveBlock(ContractBlockId blockId) =>
        _blocks.FirstOrDefault(block => block.Id == blockId && !block.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "quotation.contract.block_not_found",
            "Der Textblock wurde nicht gefunden oder ist bereits gelöscht.");
}
