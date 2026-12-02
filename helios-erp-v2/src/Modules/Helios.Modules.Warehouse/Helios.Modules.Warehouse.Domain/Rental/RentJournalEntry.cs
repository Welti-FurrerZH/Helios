using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Journalzeile einer Position (Tabelle <c>warehouse.rent_journal_entries</c>; Altsystem
/// <c>tblCustRentAccountJournal</c>; Entwurf Mietkonto 3.3). Unveränderlich: korrigiert wird mit einer
/// weiteren Buchung. Nur der Merker «im Verlauf erfasst» ändert sich (R-52).
/// </summary>
public sealed class RentJournalEntry : AuditableEntity<RentJournalEntryId>
{
    private RentJournalEntry(RentJournalEntryId id)
        : base(id)
    {
    }

    private RentJournalEntry()
    {
    }

    public RentAccountLineId LineId { get; private set; }

    /// <summary>Richtung (Typgruppe 1009).</summary>
    public RentMoveType MoveType { get; private set; }

    public RentEntryKind Kind { get; private set; }

    /// <summary>Menge ohne Vorzeichen; die Richtung steht in <see cref="MoveType"/> (<c>Book:93-94</c>).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Artikel; beim Verkauf der Verkaufsartikel (<c>Sale:140</c>).</summary>
    public Guid ItemId { get; private set; }

    /// <summary>Auftragsposition; beim Verkauf die neue Verkaufsposition (<c>Sale:138</c>).</summary>
    public Guid? PositionId { get; private set; }

    /// <summary>Text wie angezeigt («Lieferung: …», «Rücknahme: …»).</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>«Datum (Valuta)».</summary>
    public DateOnly ValueDate { get; private set; }

    /// <summary>«Datum» und «Zeit» der Bewegung.</summary>
    public DateTimeOffset MovedAt { get; private set; }

    public RentEntrySource Source { get; private set; }

    /// <summary>Id der Lagerbewegung bei Quelle «Lager» (R-04).</summary>
    public Guid? MovementId { get; private set; }

    /// <summary>
    /// Nichts mehr für den Mietverlauf offen (ersetzt den Merker 999'999'999 in
    /// <c>intInvoiceItemPeriodID</c>, <c>History:145-161</c>). Neue Zeilen der Art «Verkauf» und
    /// «automatische Rücknahme» stehen auf <c>false</c>, bis der Lauf sie erfasst (R-52); alle übrigen
    /// auf <c>true</c>.
    /// </summary>
    public bool IsRecordedInHistory { get; private set; }

    /// <summary>Lauf des Mietverlaufs, der die Zeile erfasst hat.</summary>
    public RentHistoryRunId? HistoryRunId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intRAJournalID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Menge mit Vorzeichen: Lieferung positiv, alles andere negativ.</summary>
    public decimal SignedQuantity => MoveType == RentMoveType.Delivery ? Quantity : -Quantity;

    /// <summary>Rücknahme, Verkauf oder automatische Rücknahme (R-37 «Rücklieferungen»).</summary>
    public bool IsReturn => MoveType == RentMoveType.Return;

    internal static RentJournalEntry Create(
        RentJournalEntryId id,
        RentAccountLineId lineId,
        RentMoveType moveType,
        RentEntryKind kind,
        decimal quantity,
        Guid itemId,
        Guid? positionId,
        string text,
        DateOnly valueDate,
        DateTimeOffset movedAt,
        RentEntrySource source,
        Guid? movementId)
    {
        if (id.IsEmpty)
        {
            throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + "entry", "Die Journalzeile braucht eine Id.");
        }

        if (source == RentEntrySource.Legacy || !Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(nameof(source), source, "Neue Journalzeilen stammen nie aus dem Altsystem.");
        }

        return new RentJournalEntry(id)
        {
            LineId = lineId,
            MoveType = moveType,
            Kind = kind,
            Quantity = quantity,
            ItemId = RentalValues.RequiredId(itemId, "item", "Der Artikel"),
            PositionId = RentalValues.OptionalId(positionId),
            Text = RentalValues.BookingText(text),
            ValueDate = RentalValues.RequiredDate(valueDate, "Die Valuta"),
            MovedAt = movedAt.ToUniversalTime(),
            Source = source,
            MovementId = RentalValues.OptionalId(movementId),
            IsRecordedInHistory = !RecordsInHistory(kind),
        };
    }

    internal static RentJournalEntry ImportLegacy(RentAccountLineId lineId, RentJournalEntryLegacyData data, Guid fallbackItemId) =>
        new(data.Id is { IsEmpty: false } id ? id : RentJournalEntryId.New())
        {
            LineId = lineId,
            MoveType = Enum.IsDefined(data.MoveType) ? data.MoveType : RentMoveType.Return,
            Kind = Enum.IsDefined(data.Kind) ? data.Kind : RentEntryKind.Return,
            Quantity = RentalValues.LenientQuantity(data.Quantity),
            ItemId = data.ItemId != Guid.Empty ? data.ItemId : fallbackItemId,
            PositionId = RentalValues.OptionalId(data.PositionId),
            Text = data.Text ?? string.Empty,
            ValueDate = data.ValueDate,
            MovedAt = data.MovedAt.ToUniversalTime(),
            Source = RentEntrySource.Legacy,
            IsRecordedInHistory = data.IsRecordedInHistory,
            LegacyId = data.LegacyId,
        };

    /// <summary>Verkauf und automatische Rücknahme meldet der Mietverlauf einmal (R-52).</summary>
    public static bool RecordsInHistory(RentEntryKind kind) => kind is RentEntryKind.Sale or RentEntryKind.AutoReturn;

    internal void MarkRecordedInHistory(RentHistoryRunId runId)
    {
        if (IsRecordedInHistory)
        {
            return;
        }

        IsRecordedInHistory = true;
        HistoryRunId = runId;
    }
}

/// <summary>Angaben einer übernommenen Journalzeile (Entwurf 7.4; für die Übernahme <c>rent-journal</c>).</summary>
public sealed record RentJournalEntryLegacyData
{
    /// <summary>Schlüssel im Altsystem (<c>intRAJournalID</c>), grösser als 0.</summary>
    public required int LegacyId { get; init; }

    /// <summary>Feste Id (bei einem Neuaufbau); leer: neue Id.</summary>
    public RentJournalEntryId? Id { get; init; }

    /// <summary><c>intMoveType</c>: 1 Lieferung, jeder andere Wert Rücknahme (<c>RentLegacyEntryKinds.MoveTypeFromLegacy</c>).</summary>
    public required RentMoveType MoveType { get; init; }

    /// <summary>Aus dem Text abgeleitet (<c>RentLegacyEntryKinds.FromLegacy</c>).</summary>
    public required RentEntryKind Kind { get; init; }

    /// <summary><c>decQty</c>; <c>NULL</c> wird 0.</summary>
    public decimal? Quantity { get; init; }

    /// <summary>Artikel; leer: Artikel der Position.</summary>
    public Guid ItemId { get; init; }

    public Guid? PositionId { get; init; }

    /// <summary><c>strText</c> wie gespeichert (ungekürzt).</summary>
    public string? Text { get; init; }

    /// <summary><c>dtmValDate</c>; leer: Datum der Bewegung.</summary>
    public required DateOnly ValueDate { get; init; }

    /// <summary><c>dtmMoveDate</c> + <c>dtmMoveTime</c> in Schweizer Zeit.</summary>
    public required DateTimeOffset MovedAt { get; init; }

    /// <summary>Aus <c>intInvoiceItemPeriodID</c> und Text (<c>RentLegacyEntryKinds.IsRecordedInHistory</c>).</summary>
    public required bool IsRecordedInHistory { get; init; }
}
