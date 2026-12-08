using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Position eines Mietkontos (Tabelle <c>warehouse.rent_account_lines</c>; Altsystem
/// <c>tblCustRentAccountDetail</c>; Entwurf Mietkonto 3.2): ein Artikel in einer Etappe eines Auftrags mit
/// Menge, Rücknahme und Journal. Eigenes Aggregat; das Journal (<see cref="RentJournalEntry"/>) hängt als
/// Unterzeilen daran. Für beide Kontoarten (Gesamtplan 2.2): Art 1 bucht das Mietkonto, Art 2 das
/// Kundenlager.
/// </summary>
/// <remarks>
/// <para>
/// Die Regeln hängen nie davon ab, ob das Journal geladen ist: Anzahl der Journalzeilen und der Verkäufe
/// stehen als eigene Spalten an der Position (<see cref="EntryCount"/>, <see cref="SaleCount"/>). Nur
/// <see cref="MarkRecordedInHistory"/> und die Prüfung auf eine doppelte Id brauchen das geladene Journal.
/// </para>
/// <para>
/// Mengen ändern sich nur über Buchungen: Lieferung erhöht <see cref="Quantity"/>, Rücknahme, Verkauf und
/// automatische Rücknahme erhöhen <see cref="ReturnedQuantity"/>.
/// </para>
/// </remarks>
public sealed class RentAccountLine : AuditableEntity<RentAccountLineId>
{
    /// <summary>Text der Journalzeile «Offener Saldo Verkauf» (R-17, <c>Sale:132-160</c>).</summary>
    public const string SaleText = "Verkauf ausstehender Saldo";

    /// <summary>Text der Journalzeile des Nachtlaufs «automatisch schliessen» (R-47, <c>AutoClose:75</c>).</summary>
    public const string AutoReturnText = "Automatische Rücknahme, Mietkonto schliessen (Verkauf)";

    private readonly List<RentJournalEntry> _entries = [];

    private RentAccountLine(RentAccountLineId id)
        : base(id)
    {
    }

    private RentAccountLine()
    {
    }

    public RentAccountId AccountId { get; private set; }

    /// <summary>Mietartikel.</summary>
    public Guid ItemId { get; private set; }

    public Guid OrderId { get; private set; }

    /// <summary>Etappe.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Auftragsposition der ersten Lieferung.</summary>
    public Guid? PositionId { get; private set; }

    /// <summary>«Menge»: Summe der Lieferungen.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>«Rücknahme»: Summe der Rücknahmen, Verkäufe und automatischen Rücknahmen.</summary>
    public decimal ReturnedQuantity { get; private set; }

    /// <summary>«Datum (Eingang)»; bei Lagermiete der Beginn der Miete (VK-1).</summary>
    public DateTimeOffset EnteredAt { get; private set; }

    public bool IsClosed { get; private set; }

    public RentCloseReason? ClosedReason { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Abschlussrechnung, die die Position geschlossen hat (R-41).</summary>
    public Guid? ClosedByInvoiceId { get; private set; }

    /// <summary>Spätestes «bis» aus der Nachmeldung der Rechnung (R-40).</summary>
    public DateOnly? LastInvoicedThrough { get; private set; }

    /// <summary>Rechnung zu <see cref="LastInvoicedThrough"/>.</summary>
    public Guid? LastInvoiceId { get; private set; }

    /// <summary>Spätestes «bis» der Perioden im Altsystem (<c>dtmLastDateTo</c>, Entwurf 7.4).</summary>
    public DateOnly? LegacyBilledThrough { get; private set; }

    /// <summary>Art der Artikelgruppe (Typgruppe 1078) als Momentaufnahme.</summary>
    public int ItemGroupTypeNumber { get; private set; }

    /// <summary>«Lagermiete» des Artikels als Momentaufnahme.</summary>
    public bool IsWarehouseRent { get; private set; }

    /// <summary>«Seriennummer» des Artikels als Momentaufnahme.</summary>
    public bool HasSerialNumbers { get; private set; }

    /// <summary>Anzeigekopie (V K-3).</summary>
    public int OrderNumber { get; private set; }

    /// <summary>Anzeigekopie.</summary>
    public DateOnly OrderDate { get; private set; }

    /// <summary>Anzeigekopie («Arbeitsschrittnr.»).</summary>
    public int TaskNumber { get; private set; }

    /// <summary>Anzeigekopie.</summary>
    public Guid? DossierId { get; private set; }

    /// <summary>Anzeigekopie.</summary>
    public long? DossierNumber { get; private set; }

    /// <summary>Anzeigekopie: Bereich des Auftrags.</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Anzeigekopie: Sparte des Auftrags.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Anzeigekopie: Dispositionsbereich der Etappe.</summary>
    public Guid? SchedulingDepartmentId { get; private set; }

    /// <summary>Anzeigekopie: der Auftrag ist gelöscht.</summary>
    public bool IsOrderDeleted { get; private set; }

    /// <summary>Auftrag vor dem Transfer (R-66).</summary>
    public Guid? TransferredFromOrderId { get; private set; }

    public DateTimeOffset? TransferredAt { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intRentAccountDID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Anzahl der Journalzeilen (auch nicht geladener).</summary>
    public int EntryCount { get; private set; }

    /// <summary>Anzahl der Journalzeilen «Verkauf» (R-19).</summary>
    public int SaleCount { get; private set; }

    /// <summary>
    /// «Festpreis je Periode» in CHF (Reg. C-091; Periodenzahl nach C-078: Lagermiete je Monat 1, Mietartikel je
    /// Halbmonat 0.5). Gesetzt verrechnen Einzelrechnung und Serie Festpreis × Periodenzahl, unabhängig
    /// von der Menge; die Menge bleibt unverändert. <c>null</c>: wie bisher Menge × Preis. Im Original verrechnet von Hand
    /// als Pauschale (R-39); dort gab es kein Feld.
    /// </summary>
    public decimal? FixedPricePerPeriod { get; private set; }

    /// <summary>Das geladene Journal (nicht sortiert; Reihenfolge siehe <see cref="EntriesInOrder"/>).</summary>
    public IReadOnlyList<RentJournalEntry> Entries => _entries;

    /// <summary>Das geladene Journal nach Valuta, Zeitpunkt der Bewegung und Id.</summary>
    public IReadOnlyList<RentJournalEntry> EntriesInOrder =>
        _entries.OrderBy(e => e.ValueDate).ThenBy(e => e.MovedAt).ThenBy(e => e.Id.Value).ToList();

    /// <summary>«Saldo» (<c>InitRA:168</c>).</summary>
    public decimal Balance => Quantity - ReturnedQuantity;

    /// <summary>Die Anzeigekopien des Auftrags.</summary>
    public RentLineReference Reference => new(
        OrderId,
        TaskId,
        PositionId,
        OrderNumber,
        OrderDate,
        TaskNumber,
        DossierId,
        DossierNumber,
        DepartmentId,
        BranchId,
        SchedulingDepartmentId,
        IsOrderDeleted);

    /// <summary>Die Momentaufnahme des Artikels.</summary>
    public RentItemSnapshot Item => new(ItemId, ItemGroupTypeNumber, IsWarehouseRent, HasSerialNumbers);

    /// <summary>Legt eine Position mit Menge und Rücknahme 0 an (R-02, R-KL-12).</summary>
    /// <param name="accountId">Konto.</param>
    /// <param name="reference">Auftrag, Etappe und Anzeigekopien.</param>
    /// <param name="item">Artikel.</param>
    /// <param name="enteredAt">Eingang (jetzt).</param>
    public static RentAccountLine Create(RentAccountId accountId, RentLineReference reference, RentItemSnapshot item, DateTimeOffset enteredAt)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(item);
        if (accountId.IsEmpty)
        {
            throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + "account", "Das Mietkonto ist ein Pflichtfeld.");
        }

        var line = new RentAccountLine(RentAccountLineId.New())
        {
            AccountId = accountId,
            ItemId = RentalValues.RequiredId(item.ItemId, "item", "Der Artikel"),
            OrderId = RentalValues.RequiredId(reference.OrderId, "order", "Der Auftrag"),
            TaskId = RentalValues.RequiredId(reference.TaskId, "task", "Die Etappe"),
            PositionId = RentalValues.OptionalId(reference.PositionId),
            EnteredAt = enteredAt.ToUniversalTime(),
        };
        RentalValues.RequiredId(reference.DepartmentId, "department", "Der Bereich");
        line.CopyReferences(reference);
        line.CopyItem(item);
        return line;
    }

    /// <summary>
    /// Lieferung (R-02, R-08) bzw. Einlagerung (R-KL-13): <c>Quantity += quantity</c> und eine Journalzeile
    /// «Lieferung». Lagermiete-Zeilen ohne Journal beginnen am Tag der Valuta (VK-1).
    /// </summary>
    /// <param name="entryId">Id der Journalzeile (bei Lagerbewegungen deterministisch, R-04).</param>
    /// <param name="quantity">Menge grösser als 0 mit höchstens zwei Nachkommastellen.</param>
    /// <param name="valueDate">Valuta.</param>
    /// <param name="text">Text der Journalzeile.</param>
    /// <param name="source">Herkunft; nie <see cref="RentEntrySource.Legacy"/>.</param>
    /// <param name="positionId">Auftragsposition der Lieferung; füllt eine leere <see cref="PositionId"/>.</param>
    /// <param name="movementId">Lagerbewegung, sonst <c>null</c>.</param>
    /// <param name="now">Zeitpunkt der Bewegung.</param>
    /// <returns>Die neue Journalzeile.</returns>
    public RentJournalEntry Deliver(
        RentJournalEntryId entryId,
        decimal quantity,
        DateOnly valueDate,
        string text,
        RentEntrySource source,
        Guid? positionId,
        Guid? movementId,
        DateTimeOffset now)
    {
        EnsureOpen();
        RentalValues.PositiveQuantity(quantity);
        RentalValues.RequiredDate(valueDate, "Die Valuta");
        var total = RentalValues.CheckedTotal(Quantity + quantity);
        var position = RentalValues.OptionalId(positionId) ?? PositionId;
        var entry = NewEntry(entryId, RentMoveType.Delivery, RentEntryKind.Delivery, quantity, ItemId, position, text, valueDate, now, source, movementId);

        if (IsWarehouseRent && EntryCount == 0)
        {
            EnteredAt = RentalValues.StartOfSwissDay(valueDate).ToUniversalTime();
        }

        PositionId ??= position;
        Quantity = total;
        Append(entry);
        return entry;
    }

    /// <summary>
    /// Rücknahme (R-03, R-08) bzw. Auslagerung (R-KL-14): <c>ReturnedQuantity += quantity</c>, höchstens bis
    /// zum Saldo (Original: still gekürzt, F-04).
    /// </summary>
    /// <param name="entryId">Id der Journalzeile.</param>
    /// <param name="quantity">Menge grösser als 0, höchstens der Saldo.</param>
    /// <param name="valueDate">Valuta.</param>
    /// <param name="text">Text der Journalzeile.</param>
    /// <param name="source">Herkunft; nie <see cref="RentEntrySource.Legacy"/>.</param>
    /// <param name="movementId">Lagerbewegung, sonst <c>null</c>.</param>
    /// <param name="now">Zeitpunkt der Bewegung.</param>
    /// <returns>Die neue Journalzeile.</returns>
    public RentJournalEntry Return(
        RentJournalEntryId entryId,
        decimal quantity,
        DateOnly valueDate,
        string text,
        RentEntrySource source,
        Guid? movementId,
        DateTimeOffset now)
    {
        EnsureOpen();
        RentalValues.PositiveQuantity(quantity);
        if (quantity > Balance)
        {
            throw new BusinessRuleViolationException(
                RentalRules.QuantityExceedsBalance,
                $"Die Rücknahme ({quantity}) ist grösser als der Saldo ({Balance}).");
        }

        var entry = NewEntry(entryId, RentMoveType.Return, RentEntryKind.Return, quantity, ItemId, PositionId, text, valueDate, now, source, movementId);
        ReturnedQuantity += quantity;
        Append(entry);
        return entry;
    }

    /// <summary>
    /// «Offener Saldo Verkauf» (R-14, R-17, R-18): Journalzeile «Verkauf» über den Saldo mit dem
    /// Verkaufsartikel und der neuen Verkaufsposition, Rücknahme = Menge, geschlossen mit Grund «Verkauf».
    /// </summary>
    /// <param name="saleItemId">Verkaufsartikel (R-15).</param>
    /// <param name="salePositionId">Neue Verkaufsposition (R-16, R-19).</param>
    /// <param name="saleDate">Valuta (heute).</param>
    /// <param name="now">Zeitpunkt der Bewegung.</param>
    /// <returns>Die neue Journalzeile.</returns>
    public RentJournalEntry SellBalance(Guid saleItemId, Guid salePositionId, DateOnly saleDate, DateTimeOffset now)
    {
        EnsureOpen();
        EnsurePositiveBalance("Verkauft wird nur ein Saldo grösser als 0.");
        var entry = NewEntry(
            RentJournalEntryId.New(),
            RentMoveType.Return,
            RentEntryKind.Sale,
            Balance,
            RentalValues.RequiredId(saleItemId, "sale_item", "Der Verkaufsartikel"),
            RentalValues.RequiredId(salePositionId, "sale_position", "Die Verkaufsposition"),
            SaleText,
            saleDate,
            now,
            RentEntrySource.Manual,
            movementId: null);

        ReturnedQuantity = Quantity;
        Append(entry);
        SaleCount++;
        CloseWith(RentCloseReason.Sale, now, invoiceId: null);
        return entry;
    }

    /// <summary>
    /// Nachtlauf «automatisch schliessen» (R-47, R-48): Journalzeile «automatische Rücknahme» über den
    /// Saldo, Rücknahme = Menge, geschlossen mit Grund «automatische Rücknahme». Auch auf geschlossenen
    /// Positionen (R-46, wie das Original); eine schon geschlossene Position behält ihren Grund.
    /// </summary>
    /// <param name="valueDate">Valuta (<see cref="Rules.RentLineRules.AutoReturnValueDate"/>).</param>
    /// <param name="now">Zeitpunkt der Bewegung (Laufzeit, F-11).</param>
    /// <returns>Die neue Journalzeile.</returns>
    public RentJournalEntry AutoReturn(DateOnly valueDate, DateTimeOffset now)
    {
        EnsurePositiveBalance("Automatisch zurückgenommen wird nur ein Saldo grösser als 0.");
        var entry = NewEntry(
            RentJournalEntryId.New(),
            RentMoveType.Return,
            RentEntryKind.AutoReturn,
            Balance,
            ItemId,
            PositionId,
            AutoReturnText,
            valueDate,
            now,
            RentEntrySource.Job,
            movementId: null);

        ReturnedQuantity = Quantity;
        Append(entry);
        if (!IsClosed)
        {
            CloseWith(RentCloseReason.AutoReturn, now, invoiceId: null);
        }

        return entry;
    }

    /// <summary>
    /// «Konto schliessen» (R-11 ohne die Saldo-Bedingung, die der Befehl der Maske prüft; R-KL-18; G-W07).
    /// Rechnungen bleiben unverändert (F-05).
    /// </summary>
    /// <param name="reason">Grund; nie <see cref="RentCloseReason.Legacy"/>.</param>
    /// <param name="now">Zeitpunkt.</param>
    /// <param name="invoiceId">Abschlussrechnung (R-41), sonst <c>null</c>.</param>
    public void Close(RentCloseReason reason, DateTimeOffset now, Guid? invoiceId = null)
    {
        if (reason == RentCloseReason.Legacy || !Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "Neue Positionen werden nie mit dem Grund «Altdaten» geschlossen.");
        }

        EnsureOpen();
        CloseWith(reason, now, invoiceId);
    }

    /// <summary>«Konto öffnen» nur bei geschlossener Position (R-12, R-KL-18; Original ohne Bedingung, F-05).</summary>
    public void Reopen()
    {
        if (!IsClosed)
        {
            throw new BusinessRuleViolationException(RentalRules.LineNotClosed, "Die Position ist nicht geschlossen.");
        }

        IsClosed = false;
        ClosedReason = null;
        ClosedAt = null;
        ClosedByInvoiceId = null;
    }

    /// <summary>
    /// Setzt den «Festpreis je Periode» (Reg. C-091) oder entfernt ihn mit <c>null</c>: nur auf einer offenen Position
    /// (Regel <see cref="RentalRules.LineClosed"/>), nicht negativ, höchstens zwei Nachkommastellen, höchstens
    /// <see cref="RentalValues.FixedPriceMax"/> (Regel <see cref="RentalRules.FixedPriceInvalid"/>). Menge, Rücknahme
    /// und Journal bleiben unverändert.
    /// </summary>
    /// <param name="fixedPricePerPeriod">CHF je Periode; <c>null</c> = kein Festpreis.</param>
    public void SetFixedPricePerPeriod(decimal? fixedPricePerPeriod)
    {
        EnsureOpen();
        FixedPricePerPeriod = fixedPricePerPeriod is { } value ? RentalValues.FixedPrice(value) : null;
    }

    /// <summary>
    /// Nachmeldung der Rechnung (R-40, R-41): setzt das späteste «bis» mit seiner Rechnung und schliesst
    /// die offene Position mit Grund «Abschlussrechnung», wenn <paramref name="closes"/> gilt
    /// (<see cref="Rules.RentLineRules.ClosesOnInvoice"/>). Wiederholbar; eine geschlossene Position bleibt
    /// mit ihrem Grund geschlossen.
    /// </summary>
    /// <remarks>
    /// Geschlossen wird nur von einer Nachmeldung, die Neues bringt (<see cref="IsKnownConfirmation"/>). Der
    /// Abgleich der Rechnung wiederholt die Nachmeldung jede Nacht für die definitiven Rechnungen der letzten
    /// 30 Tage (R-87); er schlösse sonst eine von Hand wieder geöffnete Position (R-12) still erneut. Das
    /// Original schliesst nur beim Speichern der Rechnung und kennt keine Wiederholung.
    /// </remarks>
    /// <param name="invoiceId">Rechnung.</param>
    /// <param name="invoicedThrough">Spätestes gemeldetes «bis» dieser Rechnung für die Position.</param>
    /// <param name="closes">Die Rechnung schliesst die Position (R-41).</param>
    /// <param name="now">Zeitpunkt.</param>
    public void ConfirmInvoiced(Guid invoiceId, DateOnly invoicedThrough, bool closes, DateTimeOffset now)
    {
        RentalValues.RequiredId(invoiceId, "invoice", "Die Rechnung");
        RentalValues.RequiredDate(invoicedThrough, "Das fakturierte Ende");
        var known = IsKnownConfirmation(invoiceId, invoicedThrough);
        if (LastInvoicedThrough is not { } last || invoicedThrough >= last)
        {
            LastInvoicedThrough = invoicedThrough;
            LastInvoiceId = invoiceId;
        }

        if (closes && !known && !IsClosed)
        {
            CloseWith(RentCloseReason.FinalInvoice, now, invoiceId);
        }
    }

    /// <summary>
    /// Die Nachmeldung bringt nichts Neues: dieselbe Rechnung mit demselben «bis» wie das gemeldete (eine
    /// Wiederholung), oder ein «bis» vor dem schon gemeldeten (eine ältere Rechnung, die eine neuere
    /// überholt hat). Eine solche Nachmeldung schliesst nie.
    /// </summary>
    /// <param name="invoiceId">Rechnung.</param>
    /// <param name="invoicedThrough">Gemeldetes «bis».</param>
    public bool IsKnownConfirmation(Guid invoiceId, DateOnly invoicedThrough) =>
        LastInvoicedThrough is { } last
        && (invoicedThrough < last || (invoicedThrough == last && LastInvoiceId == invoiceId));

    /// <summary>
    /// Nachmeldung einer definitiven Storno-Gutschrift (Reg. C-092, Entscheid 08.12.2026): Die Perioden
    /// <paramref name="periods"/> sind wieder frei; die nächste Rechnung bzw. Serie verrechnet sie wieder. «Fakturiert bis»
    /// (R-31) ist das Späteste aus <see cref="LegacyBilledThrough"/>, <see cref="LastInvoicedThrough"/> und den Rechnungen;
    /// die Rechnung zählt die freien Perioden schon nicht mehr, hier gehen die beiden eigenen Felder zurück.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Berichtigt (Nachprüfung ST, offen 1): <paramref name="periods"/> sind alle Perioden dieser Position, die
    /// definitive Storno-Gutschriften freigegeben haben und die keine andere Rechnung wieder hält, je mit ihrer
    /// stornierten Rechnung, nicht nur die der eben gebuchten Gutschrift. Bisher ging nur zurück, was die Rechnung
    /// <see cref="LastInvoiceId"/> trug: Wurden zwei Rechnungen derselben Position storniert, blieb «fakturiert bis» je
    /// nach Reihenfolge auf der älteren stehen, obwohl die Rechnung sie nicht mehr zählte (stille Unterfakturierung).
    /// Mit allen freien Perioden ist das Ergebnis von der Reihenfolge unabhängig.
    /// </para>
    /// <list type="bullet">
    /// <item><see cref="LastInvoicedThrough"/>: wenn <see cref="LastInvoiceId"/> leer ist (schon zurückgesetzt) oder
    /// eine der stornierten Rechnungen ist, geht es über die freien Perioden, die lückenlos dort enden, auf das «von»
    /// der frühesten − 1 Tag zurück; <see cref="LastInvoiceId"/> wird leer (welche Rechnung davor verrechnet hat, weiss
    /// das Mietkonto nicht). Trägt die Position eine andere Rechnung, hat diese die Periode inzwischen neu verrechnet;
    /// dann bleibt alles stehen. Zu früh ist harmlos: «fakturiert bis» nimmt auch die Rechnungen.</item>
    /// <item><see cref="LegacyBilledThrough"/>: ebenso, aber nur über Perioden einer übernommenen verbuchten Rechnung
    /// (<see cref="RentReleasedPeriod.IsLegacyBooked"/>; Nachprüfung ST, offen 3). Die Rechnung zählt diese nie mit;
    /// ginge das Feld über eine Periode des Nachbaus zurück, böte das Mietkonto verbuchte Altzeit erneut an.</item>
    /// <item>Hat eine der stornierten Rechnungen die Position als Abschlussrechnung geschlossen (R-41), wird sie wieder
    /// offen, wenn <see cref="LastInvoicedThrough"/> über eine ihrer Perioden zurückging. Gibt eine Teil-Gutschrift nur
    /// eine frühere Periode frei, bleibt sie geschlossen (Lücke, siehe unten).</item>
    /// </list>
    /// <para>
    /// Wiederholbar: Ein zweites Mal ändert nichts. Grenze: Eine freie Periode vor einer noch verrechneten («Lücke»)
    /// bietet das Mietkonto nicht von selbst an, weil es ab «fakturiert bis» rechnet; sie wird von Hand verrechnet
    /// (<see cref="IsStillBilled"/>, die Gutschrift erhält eine Warnung).
    /// </para>
    /// </remarks>
    /// <param name="periods">Die freien Perioden dieser Position mit ihrer stornierten Rechnung.</param>
    /// <returns><c>true</c>, wenn sich die Position geändert hat.</returns>
    public bool ReleaseInvoiced(IReadOnlyCollection<RentReleasedPeriod> periods)
    {
        ArgumentNullException.ThrowIfNull(periods);
        var released = periods
            .Where(period => period.InvoiceId != Guid.Empty && period.DateFrom != default && period.DateFrom <= period.DateTo)
            .Distinct()
            .ToList();
        if (released.Count == 0)
        {
            return false;
        }

        var changed = false;
        if (LastInvoicedThrough is { } last
            && (LastInvoiceId is null || released.Exists(period => period.InvoiceId == LastInvoiceId))
            && Unwind(last, released) is { } beforeLast)
        {
            LastInvoicedThrough = beforeLast.Through;
            LastInvoiceId = null;
            changed = true;
            if (IsClosed && ClosedReason == RentCloseReason.FinalInvoice && ClosedByInvoiceId is { } closing && beforeLast.Invoices.Contains(closing))
            {
                Reopen();
            }
        }

        var legacy = released.Where(period => period.IsLegacyBooked).ToList();
        if (LegacyBilledThrough is { } billed && legacy.Count > 0 && Unwind(billed, legacy) is { } beforeLegacy)
        {
            LegacyBilledThrough = beforeLegacy.Through;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Die freie Periode liegt noch vor «fakturiert bis» der Position (<see cref="LegacyBilledThrough"/>,
    /// <see cref="LastInvoicedThrough"/>) und wird darum nicht von selbst wieder angeboten (Lücke, oder das «bis» der
    /// Übernahme weicht von der Periode ab). Nach <see cref="ReleaseInvoiced"/> gefragt, verlangt sie eine Rechnung von Hand.
    /// </summary>
    /// <param name="period">Eine freie Periode dieser Position.</param>
    public bool IsStillBilled(RentReleasedPeriod period) =>
        RentalValues.Latest(LegacyBilledThrough, LastInvoicedThrough) is { } through && period.DateFrom <= through;

    /// <summary>
    /// Geht von <paramref name="through"/> über die freien Perioden zurück, die lückenlos dort enden; <c>null</c>, wenn
    /// keine dort endet. Jeder Schritt geht vor das «von» einer Periode, endet also nach höchstens so vielen Schritten,
    /// wie es Perioden gibt. Liefert auch die Rechnungen der übersprungenen Perioden.
    /// </summary>
    private static Unwound? Unwind(DateOnly through, List<RentReleasedPeriod> released)
    {
        Unwound? result = null;
        var invoices = new HashSet<Guid>();
        var current = through;
        for (var step = 0; step < released.Count; step++)
        {
            var ending = released.Where(period => period.DateTo == current).ToList();
            if (ending.Count == 0)
            {
                break;
            }

            invoices.UnionWith(ending.Select(period => period.InvoiceId));
            current = ending.Min(period => period.DateFrom).AddDays(-1);
            result = new Unwound(current, invoices);
        }

        return result;
    }

    /// <summary>Ergebnis von <see cref="Unwind"/>: das neue «bis» und die Rechnungen der übersprungenen Perioden.</summary>
    private sealed record Unwound(DateOnly Through, IReadOnlySet<Guid> Invoices);

    /// <summary>
    /// Führt die Anzeigekopien des Auftrags nach (R-27). Auftrag und Etappe müssen gleich bleiben (ein
    /// Wechsel geht nur über <see cref="MoveToOrder"/>); die Auftragsposition bleibt unverändert.
    /// </summary>
    /// <param name="reference">Der Stand des Auftrags.</param>
    public void UpdateReferences(RentLineReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.OrderId != OrderId || reference.TaskId != TaskId)
        {
            throw new BusinessRuleViolationException(RentalRules.ReferenceMismatch, "Auftrag und Etappe passen nicht zur Position.");
        }

        CopyReferences(reference);
    }

    /// <summary>Führt die Momentaufnahme des Artikels nach (nachts, 3.2).</summary>
    /// <param name="item">Der Stand des Artikels; derselbe Artikel.</param>
    public void UpdateItem(RentItemSnapshot item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.ItemId != ItemId)
        {
            throw new BusinessRuleViolationException(RentalRules.ReferenceMismatch, "Der Artikel passt nicht zur Position.");
        }

        CopyItem(item);
    }

    /// <summary>
    /// Transfer (R-66): hängt Auftrag, Etappe, Auftragsposition und Anzeigekopien um und merkt den alten
    /// Auftrag. Das Journal bleibt unverändert. Wiederholbar: steht die Position schon im Ziel, werden nur
    /// die Anzeigekopien nachgeführt.
    /// </summary>
    /// <param name="reference">Der neue Auftrag mit Etappe und Position.</param>
    /// <param name="now">Zeitpunkt.</param>
    public void MoveToOrder(RentLineReference reference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reference);
        EnsureOpen();
        ApplyMove(reference, now);
    }

    /// <summary>
    /// Transfer (R-66) einer geschlossenen Position: Ihre Auftragsposition ist mit einer offenen Position in den
    /// neuen Auftrag umgezogen. Wie das Original (usp_CUST_RENT_TransferRentAccount2NewProject.sql:548-562) folgt sie
    /// ihr, damit sie nach «Konto öffnen» nicht auf einer gelöschten Auftragsposition im Quellauftrag steht. Zustand,
    /// Grund und Journal bleiben unverändert.
    /// </summary>
    /// <param name="reference">Der neue Auftrag mit Etappe und Position.</param>
    /// <param name="now">Zeitpunkt.</param>
    public void FollowMovedPosition(RentLineReference reference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ApplyMove(reference, now);
    }

    private void ApplyMove(RentLineReference reference, DateTimeOffset now)
    {
        RentalValues.RequiredId(reference.OrderId, "order", "Der Auftrag");
        RentalValues.RequiredId(reference.TaskId, "task", "Die Etappe");
        RentalValues.RequiredId(reference.DepartmentId, "department", "Der Bereich");
        if (reference.OrderId != OrderId || reference.TaskId != TaskId)
        {
            TransferredFromOrderId = OrderId;
            TransferredAt = now.ToUniversalTime();
            OrderId = reference.OrderId;
            TaskId = reference.TaskId;
            PositionId = RentalValues.OptionalId(reference.PositionId) ?? PositionId;
        }
        else if (RentalValues.OptionalId(reference.PositionId) is { } position)
        {
            PositionId = position;
        }

        CopyReferences(reference);
    }

    /// <summary>Markiert eine Journalzeile «Verkauf» oder «automatische Rücknahme» als im Mietverlauf erfasst (R-52).</summary>
    /// <param name="entryId">Die Journalzeile; das Journal muss geladen sein.</param>
    /// <param name="runId">Der Lauf.</param>
    public void MarkRecordedInHistory(RentJournalEntryId entryId, RentHistoryRunId runId)
    {
        var entry = _entries.Find(e => e.Id == entryId)
            ?? throw new BusinessRuleViolationException(RentalRules.EntryUnknown, "Die Journalzeile gehört nicht zur Position oder ist nicht geladen.");
        entry.MarkRecordedInHistory(runId);
    }

    /// <summary>Fakturiert bis (R-31): das Späteste aus Altdaten, Nachmeldung und Rechnungen.</summary>
    /// <param name="fromInvoices">Spätestes «bis» auf nicht gelöschten Rechnungen, sonst <c>null</c>.</param>
    public DateOnly? BilledThrough(DateOnly? fromInvoices) =>
        RentalValues.Latest(LegacyBilledThrough, LastInvoicedThrough, fromInvoices);

    /// <summary>Die geladene Journalzeile mit dieser Id, sonst <c>null</c>.</summary>
    public RentJournalEntry? FindEntry(RentJournalEntryId entryId) => _entries.Find(e => e.Id == entryId);

    /// <summary>Übernimmt eine Position aus dem Altsystem (Entwurf 7.4): nachsichtig, ohne Regelprüfung der Mengen.</summary>
    /// <param name="data">Die umgesetzten Angaben.</param>
    public static RentAccountLine ImportLegacy(RentAccountLineLegacyData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(data.LegacyId);
        ArgumentNullException.ThrowIfNull(data.Reference);
        ArgumentNullException.ThrowIfNull(data.Item);
        if (data.AccountId.IsEmpty || data.Item.ItemId == Guid.Empty || data.Reference.OrderId == Guid.Empty || data.Reference.TaskId == Guid.Empty)
        {
            throw new ArgumentException("Konto, Artikel, Auftrag und Etappe sind Pflicht.", nameof(data));
        }

        var line = new RentAccountLine(data.Id is { IsEmpty: false } id ? id : RentAccountLineId.New())
        {
            LegacyId = data.LegacyId,
            AccountId = data.AccountId,
            ItemId = data.Item.ItemId,
            OrderId = data.Reference.OrderId,
            TaskId = data.Reference.TaskId,
            PositionId = RentalValues.OptionalId(data.Reference.PositionId),
            Quantity = RentalValues.LenientQuantity(data.Quantity),
            ReturnedQuantity = RentalValues.LenientQuantity(data.ReturnedQuantity),
            EnteredAt = data.EnteredAt.ToUniversalTime(),
            IsClosed = data.IsClosed,
            ClosedReason = data.IsClosed ? data.ClosedReason ?? RentCloseReason.Legacy : null,
            ClosedAt = data.IsClosed ? data.ClosedAt?.ToUniversalTime() : null,
            LegacyBilledThrough = data.LegacyBilledThrough,
        };
        line.CopyReferences(data.Reference);
        line.CopyItem(data.Item);
        return line;
    }

    /// <summary>
    /// Übernimmt eine Journalzeile (Entwurf 7.4). Mengen der Position bleiben wie übernommen (Abweichungen
    /// zählt der Bericht). Eine geschlossene Position mit Grund «Altdaten» erhält den Grund «Verkauf» bzw.
    /// «automatische Rücknahme», sobald eine solche Zeile dazukommt. Wiederholbar, wenn das Journal geladen
    /// ist: dieselbe <see cref="RentJournalEntryLegacyData.LegacyId"/> wird übergangen.
    /// </summary>
    /// <param name="data">Die umgesetzten Angaben.</param>
    public void ImportLegacyEntry(RentJournalEntryLegacyData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(data.LegacyId);
        if (_entries.Exists(e => e.LegacyId == data.LegacyId))
        {
            return;
        }

        var entry = RentJournalEntry.ImportLegacy(Id, data, ItemId);
        _entries.Add(entry);
        EntryCount++;
        if (entry.Kind == RentEntryKind.Sale)
        {
            SaleCount++;
        }

        if (IsClosed && ClosedReason == RentCloseReason.Legacy)
        {
            ClosedReason = entry.Kind switch
            {
                RentEntryKind.Sale => RentCloseReason.Sale,
                RentEntryKind.AutoReturn => RentCloseReason.AutoReturn,
                _ => ClosedReason,
            };
        }
    }

    private void EnsureOpen()
    {
        if (IsClosed)
        {
            throw new BusinessRuleViolationException(RentalRules.LineClosed, "Die Position ist geschlossen.");
        }
    }

    private void EnsurePositiveBalance(string message)
    {
        if (Balance <= 0m)
        {
            throw new BusinessRuleViolationException(RentalRules.BalanceZero, message);
        }
    }

    private RentJournalEntry NewEntry(
        RentJournalEntryId entryId,
        RentMoveType moveType,
        RentEntryKind kind,
        decimal quantity,
        Guid itemId,
        Guid? positionId,
        string text,
        DateOnly valueDate,
        DateTimeOffset now,
        RentEntrySource source,
        Guid? movementId)
    {
        if (!entryId.IsEmpty && _entries.Exists(e => e.Id == entryId))
        {
            throw new BusinessRuleViolationException(RentalRules.EntryDuplicate, "Diese Journalzeile ist schon gebucht.");
        }

        return RentJournalEntry.Create(entryId, Id, moveType, kind, quantity, itemId, positionId, text, valueDate, now, source, movementId);
    }

    private void Append(RentJournalEntry entry)
    {
        _entries.Add(entry);
        EntryCount++;
    }

    private void CloseWith(RentCloseReason reason, DateTimeOffset now, Guid? invoiceId)
    {
        IsClosed = true;
        ClosedReason = reason;
        ClosedAt = now.ToUniversalTime();
        ClosedByInvoiceId = RentalValues.OptionalId(invoiceId);
    }

    private void CopyReferences(RentLineReference reference)
    {
        OrderNumber = reference.OrderNumber;
        OrderDate = reference.OrderDate;
        TaskNumber = reference.TaskNumber;
        DossierId = RentalValues.OptionalId(reference.DossierId);
        DossierNumber = reference.DossierNumber;
        DepartmentId = reference.DepartmentId;
        BranchId = RentalValues.OptionalId(reference.BranchId);
        SchedulingDepartmentId = RentalValues.OptionalId(reference.SchedulingDepartmentId);
        IsOrderDeleted = reference.IsOrderDeleted;
    }

    private void CopyItem(RentItemSnapshot item)
    {
        ItemGroupTypeNumber = item.GroupTypeNumber;
        IsWarehouseRent = item.IsWarehouseRent;
        HasSerialNumbers = item.HasSerialNumbers;
    }
}

/// <summary>Eine von einer Storno-Gutschrift freigegebene Periode einer Position (Reg. C-092, <see cref="RentAccountLine.ReleaseInvoiced"/>).</summary>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
/// <param name="InvoiceId">Die stornierte Rechnung, die die Periode verrechnet hatte.</param>
/// <param name="IsLegacyBooked">
/// Die stornierte Rechnung ist eine übernommene verbuchte Rechnung; nur dann geht <see cref="RentAccountLine.LegacyBilledThrough"/>
/// zurück (Nachprüfung ST, offen 3).
/// </param>
public readonly record struct RentReleasedPeriod(DateOnly DateFrom, DateOnly DateTo, Guid InvoiceId, bool IsLegacyBooked = false);

/// <summary>Angaben einer übernommenen Position (Entwurf 7.4; für die Übernahme <c>rent-accounts</c>).</summary>
public sealed record RentAccountLineLegacyData
{
    /// <summary>Schlüssel im Altsystem (<c>intRentAccountDID</c>), grösser als 0.</summary>
    public required int LegacyId { get; init; }

    /// <summary>Feste Id (bei einem Neuaufbau); leer: neue Id.</summary>
    public RentAccountLineId? Id { get; init; }

    /// <summary>Konto (bei doppelten Konten das mit dem kleinsten Schlüssel).</summary>
    public required RentAccountId AccountId { get; init; }

    /// <summary>Auftrag, Etappe, Position und Anzeigekopien.</summary>
    public required RentLineReference Reference { get; init; }

    /// <summary>Momentaufnahme des Artikels aus dem Artikelstamm des Nachbaus.</summary>
    public required RentItemSnapshot Item { get; init; }

    /// <summary><c>decQty</c>; <c>NULL</c> wird 0.</summary>
    public decimal? Quantity { get; init; }

    /// <summary><c>decQtyReturned</c>; <c>NULL</c> wird 0.</summary>
    public decimal? ReturnedQuantity { get; init; }

    /// <summary><c>dtmDateEntered</c> (leer: <c>dtmCreatedDate</c>) in Schweizer Zeit.</summary>
    public required DateTimeOffset EnteredAt { get; init; }

    public bool IsClosed { get; init; }

    /// <summary>Grund bei <see cref="IsClosed"/>; leer: «Altdaten».</summary>
    public RentCloseReason? ClosedReason { get; init; }

    /// <summary>Zeitpunkt des Schliessens, wenn bekannt.</summary>
    public DateTimeOffset? ClosedAt { get; init; }

    /// <summary><c>dtmLastDateTo</c> ohne Zeit.</summary>
    public DateOnly? LegacyBilledThrough { get; init; }
}
