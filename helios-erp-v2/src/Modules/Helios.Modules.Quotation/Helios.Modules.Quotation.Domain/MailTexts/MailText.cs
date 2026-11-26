using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>Angaben eines Mailtextes ohne seine Textblöcke.</summary>
/// <param name="DepartmentId">Bereich, für den der Mailtext gilt; <c>null</c> = kein Bereich.</param>
/// <param name="SortOrder">Reihenfolge in Listen (Feld «Sortierung»).</param>
/// <param name="Name">Name der Gruppe (Feld «Name»).</param>
/// <param name="Usage">Verwendung.</param>
/// <param name="DaysBack">Nachfass-Mail: Anzahl Tage nach dem Offertdatum (Spalte «Tage»).</param>
/// <param name="DiscountPercent">Nachfass-Mail: neuer Rabatt der Offerte in Prozent (Spalte «Rabatt»).</param>
public sealed record MailTextSettings(
    Guid? DepartmentId,
    int SortOrder,
    string? Name,
    MailTextUsage Usage = MailTextUsage.General,
    int DaysBack = 0,
    decimal DiscountPercent = 0m);

/// <summary>Angaben eines Textblocks beim Anlegen oder Ändern eines Mailtextes.</summary>
/// <param name="Id">Bestehender Textblock, der geändert wird; <c>null</c> für einen neuen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Mailtextes.</param>
/// <param name="Texts">Titel und Text je Sprache; eine nicht genannte Sprache hat keinen eigenen Text.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
public sealed record MailTextBlockData(
    MailTextBlockId? Id,
    int SortOrder,
    IReadOnlyList<MailTextContent> Texts,
    int? LegacyId = null);

/// <summary>
/// Mailtext der Stammdaten (Altsystem: <c>tblMailText</c> «Gruppe» mit <c>tblMailTextDetail</c>
/// «Textblock», Maske «Mailtext»): Vorlagen für die Mails, mit denen Offerten verschickt werden.
/// </summary>
/// <remarks>
/// <para>
/// Wie ein Mailtext gewählt wird (Altsystem):
/// </para>
/// <list type="bullet">
/// <item>
/// Versand einer Offerte: Die Druckvorlage (<c>tblTemplate</c>) nennt Gruppe und Textblock
/// (<c>intMailTextID</c>, <c>intMailTextDetailID</c>); <c>usp_COMM_LL_GetTemplate</c> liefert den
/// Text in der Sprache der Offerte. Der Betreff ist fest «Offerte» und die Offertnummer.
/// </item>
/// <item>
/// Nachfass-Mail: Der Dienst «QuotationRecalcService» nimmt je Bereich die Gruppe mit der
/// Verwendung <see cref="MailTextUsage.QuotationFollowUp"/>, berechnet offene Offerten, deren
/// Datum mindestens <see cref="DaysBack"/> Tage zurückliegt, mit dem Rabatt
/// <see cref="DiscountPercent"/> neu und verschickt den ersten Textblock in der Sprache des
/// Empfängers. Der Betreff ist der Titel des Textblocks, gefolgt von «, Offerte» und der Nummer.
/// </item>
/// </list>
/// <para>
/// Jede Änderung, auch die eines Textblocks, erhöht <see cref="Revision"/> und schreibt damit
/// die Zeile des Mailtextes: So ändert sich seine Versionsmarke auch dann, wenn nur ein
/// Textblock geändert wurde.
/// </para>
/// </remarks>
public sealed class MailText : AuditableEntity<MailTextId>
{
    public const int NameMaxLength = 200;
    public const int DaysBackMax = 3650;
    public const decimal DiscountPercentMax = 100m;

    private readonly List<MailTextBlock> _blocks = [];

    private MailText(MailTextId id)
        : base(id)
    {
    }

    private MailText()
    {
    }

    /// <summary>Bereich (Modul Systemverwaltung), für den der Mailtext gilt; ohne Fremdschlüssel.</summary>
    public Guid? DepartmentId { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Name der Gruppe, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; } = string.Empty;

    public MailTextUsage Usage { get; private set; }

    /// <summary>Nachfass-Mail: Anzahl Tage nach dem Offertdatum, ab der die Mail verschickt wird.</summary>
    public int DaysBack { get; private set; }

    /// <summary>Nachfass-Mail: Rabatt in Prozent, mit dem die Offerte neu berechnet wird (Platzhalter «Rabatt»).</summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>Zähler der Änderungen am Mailtext und an seinen Textblöcken.</summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblMailText.intMailTextID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Textblöcke, auch die gelöschten.</summary>
    public IReadOnlyCollection<MailTextBlock> Blocks => _blocks.AsReadOnly();

    /// <summary>Die nicht gelöschten Textblöcke in ihrer Reihenfolge.</summary>
    public IReadOnlyList<MailTextBlock> ActiveBlocks =>
        _blocks.Where(block => !block.IsDeleted)
            .OrderBy(block => block.SortOrder)
            .ThenBy(block => block.Id.Value)
            .ToList();

    /// <summary>
    /// Legt einen Mailtext an. Ein leerer Name und ein fehlender Bereich sind hier zulässig,
    /// damit Altdaten unverändert übernommen werden können; die Anwendungsfälle verlangen sie.
    /// </summary>
    public static MailText Create(
        MailTextId id,
        MailTextSettings settings,
        IEnumerable<MailTextBlockData>? blocks = null,
        int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Mailtextes darf nicht leer sein.", nameof(id));
        }

        var checkedSettings = Validate(settings);
        var mailText = new MailText(id) { LegacyId = legacyId };

        var seen = new HashSet<MailTextBlockId>();
        var created = new List<MailTextBlock>();
        foreach (var block in blocks ?? [])
        {
            var blockId = block.Id ?? MailTextBlockId.New();
            if (blockId.IsEmpty || !seen.Add(blockId))
            {
                throw new BusinessRuleViolationException(
                    "quotation.mailtext.block_duplicate",
                    "Ein Textblock ist mehrfach oder ohne gültige Id angegeben.");
            }

            created.Add(new MailTextBlock(blockId, block.SortOrder, MailTextBlock.Validate(block.SortOrder, block.Texts), block.LegacyId));
        }

        mailText.Apply(checkedSettings);
        mailText._blocks.AddRange(created);
        return mailText;
    }

    /// <summary>
    /// Ändert den Mailtext und seine Textblöcke als Ganzes: Genannte Textblöcke mit Id werden
    /// geändert, solche ohne Id kommen neu dazu, nicht genannte werden gelöscht (sie bleiben
    /// als gelöschte Zeile erhalten).
    /// </summary>
    public void Change(
        MailTextSettings settings,
        IEnumerable<MailTextBlockData>? blocks,
        DateTimeOffset changedAt,
        string changedBy)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Mailtext unberührt.
        var checkedSettings = Validate(settings);

        var active = _blocks.Where(entry => !entry.IsDeleted).ToDictionary(entry => entry.Id);
        var changes = new List<(MailTextBlock Block, int SortOrder, MailTextBlock.Values Values)>();
        var additions = new List<MailTextBlock>();
        var mentioned = new HashSet<MailTextBlockId>();

        foreach (var block in blocks ?? [])
        {
            var values = MailTextBlock.Validate(block.SortOrder, block.Texts);
            if (block.Id is not { } blockId)
            {
                additions.Add(new MailTextBlock(MailTextBlockId.New(), block.SortOrder, values, block.LegacyId));
                continue;
            }

            if (!active.TryGetValue(blockId, out var existing))
            {
                throw new BusinessRuleViolationException(
                    "quotation.mailtext.block_unknown",
                    "Ein Textblock gehört nicht zu diesem Mailtext oder wurde inzwischen gelöscht.");
            }

            if (!mentioned.Add(blockId))
            {
                throw new BusinessRuleViolationException(
                    "quotation.mailtext.block_duplicate",
                    "Ein Textblock ist mehrfach oder ohne gültige Id angegeben.");
            }

            changes.Add((existing, block.SortOrder, values));
        }

        Apply(checkedSettings);
        foreach (var (block, sortOrder, values) in changes)
        {
            block.Apply(sortOrder, values);
        }

        foreach (var block in active.Values.Where(entry => !mentioned.Contains(entry.Id)))
        {
            block.MarkDeleted(changedAt, changedBy);
        }

        _blocks.AddRange(additions);
        Revision++;
    }

    /// <summary>Löscht einen Textblock; er bleibt als gelöschte Zeile erhalten.</summary>
    public void RemoveBlock(MailTextBlockId blockId, DateTimeOffset removedAt, string removedBy)
    {
        var block = _blocks.FirstOrDefault(entry => entry.Id == blockId && !entry.IsDeleted)
            ?? throw new BusinessRuleViolationException(
                "quotation.mailtext.block_unknown",
                "Ein Textblock gehört nicht zu diesem Mailtext oder wurde inzwischen gelöscht.");

        block.MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>
    /// Ersetzt die Texte der Mail eines Textblocks in den genannten Sprachen, ohne Titel,
    /// Sortierung und die übrigen Sprachen zu berühren – auch bei einem gelöschten Textblock.
    /// Gedacht für die Datenübernahme, die bei früher übernommenen Zeilen die Formatierung des
    /// Altsystems nachträgt; die Maske ändert Textblöcke über <see cref="Change"/>.
    /// </summary>
    /// <param name="blockId">Der Textblock, auch ein gelöschter.</param>
    /// <param name="bodies">Formatierter Text je Sprache; er wird wie jeder Text der Mail geprüft.</param>
    /// <returns>
    /// <c>true</c>, wenn sich ein gespeicherter Text geändert hat. Nur dann zählt die Revision;
    /// ein Aufruf, der nichts ändert, lässt den Mailtext unberührt.
    /// </returns>
    public bool ReplaceBlockBodies(MailTextBlockId blockId, IReadOnlyDictionary<LanguageCode, string> bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);

        var block = _blocks.FirstOrDefault(entry => entry.Id == blockId)
            ?? throw new BusinessRuleViolationException(
                "quotation.mailtext.block_unknown",
                "Der Textblock gehört nicht zu diesem Mailtext.");

        if (!block.ReplaceBodies(bodies))
        {
            return false;
        }

        Revision++;
        return true;
    }

    /// <summary>Name in gespeicherter Form: einzeilig, ohne Leerraum am Rand.</summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void Apply(MailTextSettings settings)
    {
        DepartmentId = settings.DepartmentId;
        SortOrder = settings.SortOrder;
        Name = settings.Name ?? string.Empty;
        Usage = settings.Usage;
        DaysBack = settings.DaysBack;
        DiscountPercent = settings.DiscountPercent;
    }

    /// <summary>Prüft die Angaben und liefert sie in gespeicherter Form.</summary>
    private static MailTextSettings Validate(MailTextSettings settings)
    {
        if (settings.DepartmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.department_invalid",
                "Der Bereich ist ungültig.");
        }

        if (settings.SortOrder < 0)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.sort_order_negative",
                "Die Sortierung darf nicht negativ sein.");
        }

        var name = NormalizeName(settings.Name);
        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.name_too_long",
                $"Der Name darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        if (!Enum.IsDefined(settings.Usage))
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.usage_invalid",
                "Die Verwendung ist ungültig.");
        }

        if (settings.DaysBack is < 0 or > DaysBackMax)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.days_back_out_of_range",
                $"Die Anzahl Tage muss zwischen 0 und {DaysBackMax} liegen.");
        }

        var discount = Math.Round(settings.DiscountPercent, 2, MidpointRounding.AwayFromZero);
        if (discount is < 0m or > DiscountPercentMax)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.discount_out_of_range",
                "Der Rabatt muss zwischen 0 und 100 Prozent liegen.");
        }

        return settings with { Name = name, DiscountPercent = discount };
    }
}
