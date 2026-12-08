using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>
/// Zeile des Güterjournals (Tabelle <c>warehouse.customer_goods_journal</c>; Altsystem
/// <c>tblCustRentGoodsJournal</c>; Entwurf Kundenlager 3.6). Nur anhängen: Mengen, Orte und Typ ändern sich nie,
/// die Korrektur ändert nur Valuta und Text (R-KL-42). Eigenes Aggregat; das Gut wird nicht geladen.
/// </summary>
public sealed class GoodsJournalEntry : AuditableEntity<GoodsJournalEntryId>
{
    private GoodsJournalEntry(GoodsJournalEntryId id)
        : base(id)
    {
        Text = string.Empty;
    }

    private GoodsJournalEntry()
    {
        Text = string.Empty;
    }

    public CustomerGoodId GoodId { get; private set; }

    /// <summary>Auftrag (<c>intOrderID</c>).</summary>
    public Guid? OrderId { get; private set; }

    /// <summary>Kunde des Guts zum Zeitpunkt der Bewegung.</summary>
    public Guid? CustomerId { get; private set; }

    /// <summary>Benutzer der Bewegung.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Typ (<see cref="GoodsMovement"/>; die Altdaten kennen zusätzlich 5 bis 7).</summary>
    public int Movement { get; private set; }

    public decimal Quantity { get; private set; }

    public string Text { get; private set; }

    /// <summary>«Valuta».</summary>
    public DateOnly ValueDate { get; private set; }

    /// <summary>Zeitpunkt der Bewegung (UTC).</summary>
    public DateTimeOffset MovedAt { get; private set; }

    /// <summary>«von».</summary>
    public StorageLocationId? FromLocationId { get; private set; }

    /// <summary>«nach».</summary>
    public StorageLocationId? ToLocationId { get; private set; }

    /// <summary>Zollfelder der Altdaten als JSON; nur aufbewahrt.</summary>
    public string? FineArtDetails { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intGoodsJournalID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die bekannte Bewegung, sonst <c>null</c> (Typen 5 bis 7 der Altdaten).</summary>
    public GoodsMovement? KnownMovement =>
        Movement is >= (int)GoodsMovement.StoreIn and <= (int)GoodsMovement.Relocate ? (GoodsMovement)Movement : null;

    /// <summary>Schreibt die Journalzeile einer Bewegung des Guts (R-KL-16, R-KL-23, R-KL-24, R-KL-27).</summary>
    /// <param name="good">Das Gut (Kunde zum Zeitpunkt der Bewegung, ausser die Bewegung nennt ihn selbst).</param>
    /// <param name="orderId">Auftrag der Lagermiete-Zeile.</param>
    /// <param name="movement">Ergebnis von <see cref="CustomerGood.Place"/>, <see cref="CustomerGood.Remove"/> usw.</param>
    /// <param name="text">Text aus <see cref="Rules.StorageTexts.GoodsJournal"/>; gekürzt auf 1000 Zeichen.</param>
    /// <param name="valueDate">Valuta.</param>
    /// <param name="movedAt">Zeitpunkt der Bewegung.</param>
    /// <param name="userId">Angemeldeter Benutzer.</param>
    public static GoodsJournalEntry Record(
        CustomerGood good,
        Guid? orderId,
        GoodsMovementResult movement,
        string text,
        DateOnly valueDate,
        DateTimeOffset movedAt,
        Guid? userId)
    {
        ArgumentNullException.ThrowIfNull(good);
        ArgumentNullException.ThrowIfNull(movement);
        if (movement.Movement is not { } kind)
        {
            throw new ArgumentException("Ohne Bewegung entsteht keine Journalzeile (R-KL-25).", nameof(movement));
        }

        CustomerStorageValues.RequiredDate(valueDate);
        if (movement.JournalQuantity < 0m || !CustomerStorageValues.HasValidScale(movement.JournalQuantity))
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.QuantityInvalid,
                "Die Menge einer Journalzeile darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");
        }

        return new GoodsJournalEntry(GoodsJournalEntryId.New())
        {
            GoodId = good.Id,
            OrderId = CustomerStorageValues.OptionalId(orderId),
            CustomerId = CustomerStorageValues.OptionalId(movement.CustomerId ?? good.CustomerId),
            UserId = CustomerStorageValues.OptionalId(userId),
            Movement = (int)kind,
            Quantity = CustomerStorageValues.CheckedTotal(movement.JournalQuantity),
            Text = CustomerStorageValues.Truncate(text, CustomerStorageValues.TextMaxLength),
            ValueDate = valueDate,
            MovedAt = movedAt.ToUniversalTime(),
            FromLocationId = movement.From,
            ToLocationId = movement.To,
        };
    }

    /// <summary>
    /// Korrektur (R-KL-42): Valuta und Text; Mengen, Orte und Typ nie. Ein unveränderter übernommener Text darf
    /// länger als 1000 Zeichen sein, ein geänderter nicht.
    /// </summary>
    /// <returns><c>true</c>, wenn sich etwas geändert hat (gespeichert werden nur geänderte Zeilen, F-KL-17).</returns>
    public bool Correct(DateOnly valueDate, string? text)
    {
        if (valueDate == default)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.CorrectionValueDateRequired,
                "Das Datum (Valuta) der Journalzeile ist ein Pflichtfeld.");
        }

        var newText = (text ?? string.Empty).Trim();
        var textChanged = newText != Text;
        if (textChanged && newText.Length > CustomerStorageValues.TextMaxLength)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.CorrectionTextTooLong,
                $"Der Text darf höchstens {CustomerStorageValues.TextMaxLength} Zeichen lang sein.");
        }

        if (!textChanged && valueDate == ValueDate)
        {
            return false;
        }

        ValueDate = valueDate;
        Text = newText;
        return true;
    }

    /// <summary>Übernimmt eine Journalzeile aus dem Altsystem (Entwurf Kundenlager 7.3): nachsichtig, Text ungekürzt.</summary>
    public static GoodsJournalEntry Import(CustomerGoodId goodId, GoodsJournalImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (goodId.IsEmpty)
        {
            throw new ArgumentException("Das Gut ist Pflicht.", nameof(goodId));
        }

        return new GoodsJournalEntry(data.Id is { IsEmpty: false } id ? id : GoodsJournalEntryId.New())
        {
            GoodId = goodId,
            LegacyId = data.LegacyId is > 0 ? data.LegacyId : null,
            OrderId = CustomerStorageValues.OptionalId(data.OrderId),
            CustomerId = CustomerStorageValues.OptionalId(data.CustomerId),
            UserId = CustomerStorageValues.OptionalId(data.UserId),
            Movement = data.Movement,
            Quantity = CustomerStorageValues.LenientQuantity(data.Quantity),
            Text = data.Text?.Trim() ?? string.Empty,
            ValueDate = data.ValueDate,
            MovedAt = data.MovedAt.ToUniversalTime(),
            FromLocationId = data.FromLocationId is { IsEmpty: false } from ? from : null,
            ToLocationId = data.ToLocationId is { IsEmpty: false } to ? to : null,
            FineArtDetails = string.IsNullOrWhiteSpace(data.FineArtDetails) ? null : data.FineArtDetails,
        };
    }
}

/// <summary>Angaben einer Journalzeile aus dem Altsystem (Entwurf Kundenlager 3.6, 7.3); Paket KV füllt sie.</summary>
public sealed record GoodsJournalImportData
{
    /// <summary>Feste Id (bei einem Neuaufbau); leer: neue Id.</summary>
    public GoodsJournalEntryId? Id { get; init; }

    /// <summary><c>intGoodsJournalID</c>.</summary>
    public int? LegacyId { get; init; }

    public Guid? OrderId { get; init; }

    public Guid? CustomerId { get; init; }

    public Guid? UserId { get; init; }

    /// <summary><c>intMoveType</c> unverändert (auch 5 bis 7).</summary>
    public required int Movement { get; init; }

    /// <summary><c>decQty</c>; <c>NULL</c> wird 0.</summary>
    public decimal? Quantity { get; init; }

    public string? Text { get; init; }

    /// <summary><c>dtmValDate</c>.</summary>
    public required DateOnly ValueDate { get; init; }

    /// <summary><c>dtmMoveDate</c> + <c>dtmMoveTime</c> in Schweizer Zeit.</summary>
    public required DateTimeOffset MovedAt { get; init; }

    /// <summary><c>intMappingIDFrom</c> umgesetzt; leer = ohne.</summary>
    public StorageLocationId? FromLocationId { get; init; }

    /// <summary><c>intMappingIDTo</c> umgesetzt; leer = ohne.</summary>
    public StorageLocationId? ToLocationId { get; init; }

    /// <summary>Zollfelder als JSON-Objekt.</summary>
    public string? FineArtDetails { get; init; }
}
