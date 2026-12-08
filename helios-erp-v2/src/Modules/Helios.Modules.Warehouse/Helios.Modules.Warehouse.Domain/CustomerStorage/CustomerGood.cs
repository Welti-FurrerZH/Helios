using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>
/// Gut eines Kunden im Kundenlager (Tabelle <c>warehouse.customer_goods</c>; Altsystem <c>tblCustRentGoods</c>;
/// Entwurf Kundenlager 3.6). Ein Gut ist «an Lager», solange der Lagerort gesetzt ist (3.9); Ein-, Um- und
/// Auslagerungen liefern die Bewegung, aus der der Aufrufer die Journalzeile schreibt
/// (<see cref="GoodsJournalEntry.Record"/>). Verletzte Regeln melden die Methoden als
/// <see cref="BusinessRuleViolationException"/> mit einem Namen aus <see cref="CustomerStorageRuleNames"/>.
/// </summary>
public sealed class CustomerGood : AuditableEntity<CustomerGoodId>
{
    private CustomerGood(CustomerGoodId id)
        : base(id)
    {
        Description = string.Empty;
        Remarks = string.Empty;
        Owner = string.Empty;
    }

    private CustomerGood()
    {
        Description = string.Empty;
        Remarks = string.Empty;
        Owner = string.Empty;
    }

    /// <summary>Kunde (<c>intCustomerID</c>).</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>«Nr.» (<c>intUniqueNo</c>), je Mandant eindeutig.</summary>
    public int UniqueNumber { get; private set; }

    /// <summary>«Etiketten-Nr.» (<c>intLabelNo</c>).</summary>
    public int? LabelNumber { get; private set; }

    /// <summary>«Ist Kiste» (Bereich der Etiketten-Nr. ab 600'000).</summary>
    public bool IsCrate { get; private set; }

    public string Description { get; private set; }

    public string Remarks { get; private set; }

    public string Owner { get; private set; }

    /// <summary>«Menge» (<c>decQty</c>).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>«Rücknahme» (<c>decQtyReturned</c>).</summary>
    public decimal ReturnedQuantity { get; private set; }

    /// <summary>«Nettogewicht» (<c>decWeightNet</c>).</summary>
    public decimal NetWeight { get; private set; }

    /// <summary>«Ersteinlagerung» (<c>dtmDateEntered</c>).</summary>
    public DateOnly? StoredSince { get; private set; }

    /// <summary>Lagerort; leer = nicht an Lager.</summary>
    public StorageLocationId? LocationId { get; private set; }

    /// <summary>Lagermiete-Zeile des Mietkontos (Art 2).</summary>
    public RentAccountLineId? RentAccountLineId { get; private set; }

    /// <summary>Fine-Art- und Zollfelder der Altdaten als JSON; nur aufbewahrt.</summary>
    public string? FineArtDetails { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intCustGoodsID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>«an Lager»: Der Lagerort ist gesetzt.</summary>
    public bool IsStored => LocationId is not null;

    /// <summary>Bestand: an Lager Menge − Rücknahme, sonst 0 (<c>usp_CUST_GetCustRentGoods.sql:47</c>).</summary>
    public decimal Balance => IsStored ? Quantity - ReturnedQuantity : 0m;

    /// <summary>Der Zustand für die reinen Regeln (<see cref="GoodsRules"/>).</summary>
    public GoodState State => new(Quantity, ReturnedQuantity, LocationId, RentAccountLineId);

    /// <summary>Etiketten-Nr. und Beschreibung für Meldungen («Etikett 12 – Sofa»).</summary>
    public string Caption =>
        LabelNumber is { } label
            ? string.IsNullOrWhiteSpace(Description) ? $"Etikett {label}" : $"Etikett {label} \x2013 {Description}"
            : string.IsNullOrWhiteSpace(Description) ? $"Nr. {UniqueNumber}" : $"Nr. {UniqueNumber} \x2013 {Description}";

    /// <summary>
    /// «Neu» (R-KL-30): ein neues Gut des Kunden mit neuer Nr. und Etiketten-Nr. im Bereich Objekt bzw. Kiste;
    /// Menge 0, alles übrige leer.
    /// </summary>
    /// <param name="customerId">Kunde.</param>
    /// <param name="uniqueNumber">Neue Nr. aus <see cref="IGoodsNumberAllocator.NextUniqueNumbersAsync"/>.</param>
    /// <param name="labelNumber">Neue Etiketten-Nr. aus <see cref="IGoodsNumberAllocator.NextLabelNumbersAsync"/>.</param>
    /// <param name="isCrate">Kiste (Etiketten ab 600'000) oder Objekt.</param>
    public static CustomerGood Create(Guid customerId, int uniqueNumber, int labelNumber, bool isCrate)
    {
        if (customerId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.CustomerRequired, "Bitte einen Kunden wählen.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(uniqueNumber);
        if (!LabelNumbers.IsInRange(labelNumber, isCrate))
        {
            var (from, to) = LabelNumbers.Range(isCrate);
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.LabelInvalid,
                $"Die Etiketten-Nr. {labelNumber} liegt nicht im Bereich {from} bis {to}.");
        }

        return new CustomerGood(CustomerGoodId.New())
        {
            CustomerId = customerId,
            UniqueNumber = uniqueNumber,
            LabelNumber = labelNumber,
            IsCrate = isCrate,
        };
    }

    /// <summary>
    /// Ändern im Stamm (R-KL-31): Beschreibung, Bemerkungen, Eigentümer, Etiketten-Nr., Nettogewicht und
    /// Ersteinlagerung jederzeit; die Menge nur, solange das Gut nicht an Lager ist (berichtigt F-KL-15).
    /// Ob die Etiketten-Nr. beim Kunden frei ist, prüft der Befehl (<see cref="ICustomerGoodRepository.LabelInUseAsync"/>).
    /// </summary>
    public void Update(CustomerGoodData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var description = ChangedText(Description, data.Description, CustomerStorageValues.DescriptionMaxLength, "Die Beschreibung");
        var remarks = ChangedText(Remarks, data.Remarks, CustomerStorageValues.RemarksMaxLength, "Die Bemerkungen");
        var owner = ChangedText(Owner, data.Owner, CustomerStorageValues.OwnerMaxLength, "Der Eigentümer");
        var label = LabelNumbers.Normalize(data.LabelNumber);
        var quantity = CustomerStorageValues.GoodQuantity(data.Quantity);
        var netWeight = CustomerStorageValues.NetWeight(data.NetWeight);
        if (quantity != Quantity && !GoodsRules.CanChangeQuantity(State))
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.QuantityLocked,
                $"Die Menge eines Guts an Lager ändert sich nur über Buchungen ({Caption}).");
        }

        Description = description;
        Remarks = remarks;
        Owner = owner;
        LabelNumber = label;
        Quantity = quantity;
        NetWeight = netWeight;
        StoredSince = data.StoredSince is { } since && since != default ? since : null;
    }

    /// <summary>
    /// «Speichern» im Kundenlager (R-KL-23 bis R-KL-25): Einlagerung, Umlagerung oder keine Bewegung
    /// (<see cref="GoodsRules.Place"/>); die erste Einlagerung setzt die Ersteinlagerung auf
    /// <paramref name="today"/>.
    /// </summary>
    public GoodsMovementResult Place(StorageLocationId target, RentAccountLineId line, DateOnly today)
    {
        var change = GoodsRules.Place(State, target, line);
        Apply(change.State);
        if (change.Movement.Movement == GoodsMovement.StoreIn)
        {
            SetStoredSinceIfEmpty(today);
        }

        return change.Movement;
    }

    /// <summary>
    /// «Einlagerung» am Gut (R-KL-27): nur an Lager, Menge grösser als 0. Ist die Ersteinlagerung leer (Altdaten),
    /// wird sie <paramref name="today"/> (<c>usp_CUST_SaveCustRentGoods.sql:245</c>).
    /// </summary>
    public GoodsMovementResult AddQuantity(decimal quantity, DateOnly today)
    {
        var movement = ApplyChange(GoodsRules.AddQuantity(State, quantity));
        SetStoredSinceIfEmpty(today);
        return movement;
    }

    /// <summary>«Auslagerung» einer Teilmenge (R-KL-27, R-KL-28): nur an Lager, 0 &lt; Menge ≤ Bestand.</summary>
    public GoodsMovementResult Remove(decimal quantity) => ApplyChange(GoodsRules.Remove(State, quantity));

    /// <summary>Ganze Auslagerung mit dem Bestand (R-KL-16, R-KL-29).</summary>
    public GoodsMovementResult RemoveAll() => ApplyChange(GoodsRules.RemoveAll(State));

    /// <summary>
    /// Dialog «Buchung» am Gut (R-KL-27): ganzzahlige Menge, Einlagerung oder Auslagerung; die Einlagerung setzt
    /// eine leere Ersteinlagerung auf <paramref name="today"/> wie <see cref="AddQuantity"/>.
    /// </summary>
    public GoodsMovementResult Book(GoodsBookingKind kind, decimal quantity, DateOnly today)
    {
        var movement = ApplyChange(GoodsRules.Book(State, kind, quantity));
        if (movement.Movement == GoodsMovement.StoreIn)
        {
            SetStoredSinceIfEmpty(today);
        }

        return movement;
    }

    /// <summary>Nettogewicht (R-KL-25: ohne Bewegung).</summary>
    public void SetNetWeight(decimal netWeight) => NetWeight = CustomerStorageValues.NetWeight(netWeight);

    /// <summary>
    /// Transfer zu einem anderen Kunden (R-KL-33): nur ohne Bestand, gemeldet statt still übergangen (berichtigt
    /// F-KL-21); Kunde = Ziel, Zeile leer, Rücknahme 0. Ein Gut an Lager ohne Bestand (Altdaten) verlässt vorher den
    /// Lagerort mit Menge 0 (<see cref="RemoveAll"/>); das Original liess es am Ort, und die Rücknahme 0 ergab beim
    /// neuen Kunden einen Bestand.
    /// </summary>
    /// <returns>
    /// Die Auslagerung vor dem Transfer, sonst keine Bewegung. Der Aufrufer schreibt dafür die Journalzeile (Kunde der
    /// Bewegung ist der bisherige, <see cref="GoodsMovementResult.CustomerId"/>) und ersetzt die Belegung des alten
    /// Orts (R-KL-19), alles in derselben Speicherung.
    /// </returns>
    public GoodsMovementResult TransferTo(Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.CustomerRequired, "Bitte den neuen Kunden wählen.");
        }

        if (customerId == CustomerId)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.TransferSameCustomer,
                "Das Gut gehört schon diesem Kunden.");
        }

        if (!GoodsRules.CanTransfer(State))
        {
            throw Locked();
        }

        var previousCustomerId = CustomerId;
        var previousLineId = RentAccountLineId;
        var release = ReleaseWithoutBalance();
        CustomerId = customerId;
        RentAccountLineId = null;
        ReturnedQuantity = 0m;
        return release.HasMovement ? release with { CustomerId = previousCustomerId, RentAccountLineId = previousLineId } : release;
    }

    /// <summary>
    /// Löschen (R-KL-32): nur ohne Bestand, sonst «Eintrag ist gesperrt!». Ein Gut an Lager ohne Bestand (Altdaten)
    /// verlässt vorher den Lagerort mit Menge 0 (<see cref="RemoveAll"/>), damit der Ort nicht belegt bleibt.
    /// </summary>
    /// <returns>
    /// Die Auslagerung vor dem Löschen, sonst keine Bewegung. Der Aufrufer schreibt dafür die Journalzeile und ersetzt
    /// die Belegung des alten Orts (R-KL-19), dann löscht er, alles in derselben Speicherung.
    /// </returns>
    public GoodsMovementResult EnsureDeletable()
    {
        if (!GoodsRules.CanDelete(State))
        {
            throw Locked();
        }

        return ReleaseWithoutBalance();
    }

    /// <summary>
    /// Übernimmt ein Gut aus dem Altsystem (Entwurf Kundenlager 7.3): nachsichtig, ohne Regelprüfung; Mengen
    /// und Gewicht auf zwei Stellen gerundet und in den Bereich der Spalten gekappt, Texte ungekürzt.
    /// </summary>
    public static CustomerGood Import(CustomerGoodImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.CustomerId == Guid.Empty)
        {
            throw new ArgumentException("Der Kunde ist Pflicht.", nameof(data));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(data.UniqueNumber);
        return new CustomerGood(data.Id is { IsEmpty: false } id ? id : CustomerGoodId.New())
        {
            CustomerId = data.CustomerId,
            UniqueNumber = data.UniqueNumber,
            LabelNumber = data.LabelNumber is > 0 ? data.LabelNumber : null,
            IsCrate = data.IsCrate,
            Description = data.Description?.Trim() ?? string.Empty,
            Remarks = data.Remarks?.Trim() ?? string.Empty,
            Owner = data.Owner?.Trim() ?? string.Empty,
            Quantity = CustomerStorageValues.LenientQuantity(data.Quantity),
            ReturnedQuantity = CustomerStorageValues.LenientQuantity(data.ReturnedQuantity),
            NetWeight = CustomerStorageValues.LenientWeight(data.NetWeight),
            StoredSince = data.StoredSince is { } since && since.Year > 1900 ? since : null,
            LocationId = data.LocationId is { IsEmpty: false } location ? location : null,
            RentAccountLineId = data.RentAccountLineId is { IsEmpty: false } line ? line : null,
            FineArtDetails = string.IsNullOrWhiteSpace(data.FineArtDetails) ? null : data.FineArtDetails,
            LegacyId = data.LegacyId is > 0 ? data.LegacyId : null,
        };
    }

    private GoodsMovementResult ApplyChange(GoodsChange change)
    {
        Apply(change.State);
        return change.Movement;
    }

    private void Apply(GoodState state)
    {
        Quantity = state.Quantity;
        ReturnedQuantity = state.ReturnedQuantity;
        LocationId = state.LocationId;
        RentAccountLineId = state.LineId;
    }

    /// <summary>Ein Gut an Lager (hier ohne Bestand) verlässt den Lagerort; sonst keine Bewegung.</summary>
    private GoodsMovementResult ReleaseWithoutBalance() => IsStored ? RemoveAll() : GoodsRules.NoMovement;

    private void SetStoredSinceIfEmpty(DateOnly today)
    {
        if (StoredSince is null && today != default)
        {
            StoredSince = today;
        }
    }

    private BusinessRuleViolationException Locked() =>
        new(CustomerStorageRuleNames.GoodLocked, $"Eintrag ist gesperrt! Das Gut hat Bestand an Lager ({Caption}).");

    /// <summary>Übernommene überlange Texte bleiben, solange sie nicht geändert werden; neue prüft die Höchstlänge.</summary>
    private static string ChangedText(string current, string? value, int maxLength, string fieldName)
    {
        var text = (value ?? string.Empty).Trim();
        return text == current ? current : CustomerStorageValues.Text(text, maxLength, fieldName);
    }
}

/// <summary>Felder der Maske «Güter» (R-KL-31).</summary>
/// <param name="Description">«Beschreibung».</param>
/// <param name="Remarks">«Bemerkungen».</param>
/// <param name="Owner">«Eigentümer».</param>
/// <param name="LabelNumber">«Etiketten-Nr.»; leer oder 0 = keine.</param>
/// <param name="Quantity">«Menge» (nur nicht an Lager änderbar).</param>
/// <param name="NetWeight">«Nettogewicht».</param>
/// <param name="StoredSince">«Ersteinlagerung».</param>
public sealed record CustomerGoodData(
    string Description,
    string Remarks,
    string Owner,
    int? LabelNumber,
    decimal Quantity,
    decimal NetWeight,
    DateOnly? StoredSince);

/// <summary>
/// Bewegung eines Guts für die Journalzeile (Entwurf Kundenlager 8.2).
/// </summary>
/// <param name="Movement">Art; <c>null</c> = keine Bewegung (R-KL-25), dann keine Journalzeile.</param>
/// <param name="JournalQuantity">Menge der Journalzeile.</param>
/// <param name="From">«von»: bisheriger Lagerort.</param>
/// <param name="To">«nach»: neuer Lagerort.</param>
/// <param name="IsFullyRemoved">Das Gut ist danach ganz ausgelagert (R-KL-28).</param>
public sealed record GoodsMovementResult(
    GoodsMovement? Movement,
    decimal JournalQuantity,
    StorageLocationId? From,
    StorageLocationId? To,
    bool IsFullyRemoved)
{
    /// <summary>Es gibt eine Journalzeile.</summary>
    public bool HasMovement => Movement is not null;

    /// <summary>
    /// Kunde der Bewegung, wenn er nicht mehr der Kunde des Guts ist (Auslagerung vor dem Transfer, R-KL-33);
    /// leer: der Kunde des Guts (<see cref="GoodsJournalEntry.Record"/>).
    /// </summary>
    public Guid? CustomerId { get; init; }

    /// <summary>
    /// Mietkonto-Zeile der Bewegung, wenn das Gut sie nicht mehr trägt (Auslagerung vor dem Transfer, R-KL-33): Aus ihr
    /// liest der Aufrufer den Auftrag der Journalzeile wie das Original (usp_CUST_SaveCustRentGoods.sql:232-233);
    /// leer: die Zeile des Guts.
    /// </summary>
    public RentAccountLineId? RentAccountLineId { get; init; }
}

/// <summary>Angaben eines Guts aus dem Altsystem (Entwurf Kundenlager 3.6, 7.3); Paket KV füllt sie.</summary>
public sealed record CustomerGoodImportData
{
    /// <summary>Feste Id (bei einem Neuaufbau); leer: neue Id.</summary>
    public CustomerGoodId? Id { get; init; }

    /// <summary><c>intCustGoodsID</c>.</summary>
    public int? LegacyId { get; init; }

    /// <summary><c>intCustomerID</c> umgesetzt.</summary>
    public required Guid CustomerId { get; init; }

    /// <summary><c>intUniqueNo</c>, grösser als 0.</summary>
    public required int UniqueNumber { get; init; }

    /// <summary><c>intLabelNo</c>; 0 oder kleiner wird leer.</summary>
    public int? LabelNumber { get; init; }

    /// <summary><c>intObjectType = 12</c> oder <c>intLabelNo ≥ 600'000</c>.</summary>
    public bool IsCrate { get; init; }

    public string? Description { get; init; }

    public string? Remarks { get; init; }

    public string? Owner { get; init; }

    /// <summary><c>decQty</c>; <c>NULL</c> wird 0.</summary>
    public decimal? Quantity { get; init; }

    /// <summary><c>decQtyReturned</c>; <c>NULL</c> wird 0.</summary>
    public decimal? ReturnedQuantity { get; init; }

    /// <summary><c>decWeightNet</c>; <c>NULL</c> wird 0.</summary>
    public decimal? NetWeight { get; init; }

    /// <summary><c>dtmDateEntered</c>; 01.01.1900 und früher wird leer.</summary>
    public DateOnly? StoredSince { get; init; }

    /// <summary><c>intMappingID</c> über <c>StorageLocation.LegacyMappingId</c>; leer = nicht an Lager.</summary>
    public StorageLocationId? LocationId { get; init; }

    /// <summary><c>intRentAccountDID</c> über <c>RentAccountLine.LegacyId</c>.</summary>
    public RentAccountLineId? RentAccountLineId { get; init; }

    /// <summary>Fine-Art- und Zollfelder als JSON-Objekt.</summary>
    public string? FineArtDetails { get; init; }
}
