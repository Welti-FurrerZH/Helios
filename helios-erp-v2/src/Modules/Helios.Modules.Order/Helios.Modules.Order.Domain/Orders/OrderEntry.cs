using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Kopf eines Auftrags (Tabelle <c>orders.orders</c>; Altsystem <c>tblOrder</c>; Entwurf Auftrag 3.2).
/// </summary>
/// <remarks>
/// <para>
/// Der Kopf ist ein eigenes Aggregat mit eigener Versionsmarke. Etappen, Positionen, Adressen,
/// Bedarf, Zuteilungen, Verkehrsträger, Schadenfälle und Summen sind eigene Zeilen mit eigener
/// Versionsmarke und verweisen über <see cref="OrderEntryId"/> auf ihn (Entwurf 3.1, Reg. A-009):
/// So ändert das Speichern einer Position die Versionsmarke des Kopfs nicht.
/// </para>
/// <para>
/// Der Auftrag führt die Wahrheit der Beziehungen zu Dossier (<see cref="DossierId"/>) und Offerte
/// (<see cref="QuotationId"/>), Vertrag 1.4. Verweise in andere Module sind nur Ids (Entwurf 3.11).
/// </para>
/// <para>
/// Nicht in der Domäne, sondern in der Anwendung geprüft, weil sie andere Module oder Aggregate
/// brauchen oder die Datenübernahme sie nicht erfüllt: Kunde Pflicht beim Anlegen und Ändern,
/// Dossier Pflicht, sobald das Dossier angeschlossen ist (Vertrag 2.4), Sperren R-33 und R-34
/// (<c>IOrderAccessGuard</c>), Löschen nach R-38.
/// </para>
/// </remarks>
public sealed class OrderEntry : AuditableEntity<OrderEntryId>
{
    /// <summary>Status 15 «Auftrag erfasst» (Liste 1092).</summary>
    public const int CapturedStatus = OrderStatusRules.Captured;

    /// <summary>Status 30 «rückgemeldet» (Liste 1092).</summary>
    public const int ReportedStatus = OrderStatusRules.Reported;

    public const int TitleMaxLength = 500;
    public const int CustomerReferenceMaxLength = 100;
    public const int ResponsiblePersonMaxLength = OrderValues.NameMaxLength;
    public const int ContactMaxLength = OrderValues.NameMaxLength;
    public const int PhoneMaxLength = OrderValues.PhoneMaxLength;
    public const int EmailMaxLength = OrderValues.EmailMaxLength;
    public const int ObjectDescriptionMaxLength = OrderValues.LongTextMaxLength;
    public const int VolumeMaxLength = OrderValues.LongTextMaxLength;
    public const int LanguageMaxLength = 2;

    private OrderEntry(OrderEntryId id)
        : base(id)
    {
    }

    private OrderEntry()
    {
    }

    /// <summary>Auftragsnummer (<c>intOrderNo</c>); bei der Anlage vergeben und danach fest (Entwurf 3.10).</summary>
    public int Number { get; private set; }

    /// <summary>Dossier (<c>intProjectID</c>) → Modul Dossier. Wahrheit der Beziehung (Vertrag 1.4).</summary>
    public Guid? DossierId { get; private set; }

    /// <summary>Offerte (<c>intQuotationID</c>) → Modul Offerte.</summary>
    public Guid? QuotationId { get; private set; }

    /// <summary>Version der Offerte (<c>intVersion</c>); ohne Offerte 1.</summary>
    public int QuotationVersion { get; private set; } = 1;

    /// <summary>Hauptauftrag eines Unterauftrags (<c>intParentID</c>).</summary>
    public OrderEntryId? ParentOrderId { get; private set; }

    /// <summary>Auftrag des auftraggebenden Bereichs (<c>intReferenceOrderID</c>; Entwurf 4.11).</summary>
    public OrderEntryId? SourceOrderId { get; private set; }

    /// <summary>Bereich (<c>intCompDepID</c>); nach der Anlage nicht änderbar.</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Sparte (<c>intCompDepBraID</c>); nach der Anlage nicht änderbar.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Status (<c>intOrderStatus</c>, Liste 1092; Entwurf 3.9); nie von Hand.</summary>
    public int Status { get; private set; } = CapturedStatus;

    /// <summary>Sprache der Texte und Papiere: de, fr, it oder en (Vertrag 2.7).</summary>
    public string Language { get; private set; } = OrderLanguages.Default;

    /// <summary>Kurs der Auftragswährung am Auftragsdatum (R-15); ohne Fremdwährung 1.</summary>
    public decimal ExchangeRate { get; private set; } = 1m;

    public int OrderTypeNumber { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Guid? CustomerAddressId { get; private set; }
    public Guid? CustomerContactId { get; private set; }
    public Guid? AccountAddressId { get; private set; }
    public Guid? AccountContactId { get; private set; }
    public Guid? BookingAgentAddressId { get; private set; }
    public Guid? BookingAgentContactId { get; private set; }
    public Guid? OriginAgentAddressId { get; private set; }
    public Guid? OriginAgentContactId { get; private set; }
    public Guid? DestinationAgentAddressId { get; private set; }
    public Guid? DestinationAgentContactId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public DateOnly OrderDate { get; private set; }
    public DateOnly? FirstContactDate { get; private set; }
    public DateOnly? SurveyDate { get; private set; }
    public bool IsVisitRequired { get; private set; }
    public string CustomerReference { get; private set; } = string.Empty;
    public Guid? ResponsibleUserId { get; private set; }
    public Guid? ExternalUserId { get; private set; }
    public Guid? AccountManagerUserId { get; private set; }
    public string ResponsiblePerson { get; private set; } = string.Empty;
    public string Contact1 { get; private set; } = string.Empty;
    public string Contact2 { get; private set; } = string.Empty;
    public string Phone1 { get; private set; } = string.Empty;
    public string Phone2 { get; private set; } = string.Empty;
    public string Mobile { get; private set; } = string.Empty;
    public string InternalCostCenter { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public TimeOnly? ReachableFrom { get; private set; }
    public TimeOnly? ReachableTo { get; private set; }
    public int ContactTypeNumber { get; private set; }
    public int DeliveryTypeNumber { get; private set; }
    public int PaymentTermNumber { get; private set; }
    public Guid? PriceListId { get; private set; }
    public Guid? CurrencyId { get; private set; }
    public bool IsFlatRate { get; private set; }
    public decimal FlatTotal { get; private set; }
    public decimal FlatTotalForeign { get; private set; }
    public decimal DiscountPercent { get; private set; }
    public decimal Discount2Percent { get; private set; }
    public decimal Discount3Percent { get; private set; }
    public decimal Discount4Percent { get; private set; }
    public bool IsCashInvoice { get; private set; }
    public string TextIntroduction { get; private set; } = string.Empty;
    public string TextOurServices { get; private set; } = string.Empty;
    public string TextYourServices { get; private set; } = string.Empty;
    public string TextSpecial { get; private set; } = string.Empty;
    public string TextRemarks { get; private set; } = string.Empty;
    public string TextClosing { get; private set; } = string.Empty;
    public string TextFreight { get; private set; } = string.Empty;
    public string InternalNotes { get; private set; } = string.Empty;
    public string ObjectDescription { get; private set; } = string.Empty;
    public string Volume { get; private set; } = string.Empty;
    public Guid? CleaningCompanyAddressId { get; private set; }
    public int CleaningStatusNumber { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrder.intOrderID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Hat der Auftrag eine Fremdwährung? Ohne sie ist der Kurs immer 1 (RK-11).</summary>
    public bool HasForeignCurrency => CurrencyId is not null;

    /// <summary>
    /// Legt einen Auftrag an. Die Nummer vergibt vorher <see cref="IOrderNumberAllocator"/>.
    /// </summary>
    /// <param name="id">Id des Auftrags.</param>
    /// <param name="number">Auftragsnummer, grösser als 0.</param>
    /// <param name="origin">Feste Angaben aus der Anlage.</param>
    /// <param name="data">Angaben des Kopfs.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderEntry Create(OrderEntryId id, int number, OrderOrigin origin, OrderHeaderData data, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Auftrags darf nicht leer sein.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(data);

        if (number <= 0)
        {
            throw new BusinessRuleViolationException("order.order.number_invalid", "Die Auftragsnummer muss grösser als 0 sein.");
        }

        if (origin.DepartmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("order.order.department_required", "Der Auftrag braucht einen Bereich.");
        }

        if (origin.QuotationVersion < 1)
        {
            throw new BusinessRuleViolationException(
                "order.order.quotation_version_invalid",
                "Die Version der Offerte muss mindestens 1 sein.");
        }

        if (origin.ParentOrderId is { } parent && (parent.IsEmpty || parent == id))
        {
            throw new BusinessRuleViolationException(
                "order.order.parent_invalid",
                "Ein Auftrag kann nicht sein eigener Hauptauftrag sein.");
        }

        if (origin.SourceOrderId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException(
                "order.order.source_invalid",
                "Ein Auftrag kann nicht auf sich selbst als Referenzauftrag verweisen.");
        }

        var order = new OrderEntry(id)
        {
            Number = number,
            DepartmentId = origin.DepartmentId,
            BranchId = OrderValues.OptionalId(origin.BranchId),
            DossierId = OrderValues.OptionalId(origin.DossierId),
            QuotationId = OrderValues.OptionalId(origin.QuotationId),
            QuotationVersion = origin.QuotationVersion,
            ParentOrderId = origin.ParentOrderId,
            SourceOrderId = origin.SourceOrderId,
            Language = OrderLanguages.Normalize(origin.Language),
            Status = OrderValues.NotNegative(origin.Status, "order.order.status_invalid", "Der Status"),
            LegacyId = legacyId,
        };

        order.Apply(data);
        order.ExchangeRate = order.CheckRate(origin.ExchangeRate);
        return order;
    }

    /// <summary>
    /// Ändert die Angaben des Kopfs. Fällt die Fremdwährung weg, ist der Kurs wieder 1; wechselt die
    /// Währung, setzt der Befehl danach den neuen Kurs (<see cref="SetExchangeRate"/>) und rechnet
    /// neu (R-19).
    /// </summary>
    public void Update(OrderHeaderData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
        if (CurrencyId is null)
        {
            ExchangeRate = 1m;
        }
    }

    /// <summary>
    /// Setzt den Kurs der Auftragswährung (R-15: Kurs am Auftragsdatum, gespeichert am Kopf).
    /// Ohne Fremdwährung ist nur 1 zulässig (RK-11).
    /// </summary>
    public void SetExchangeRate(decimal rate) => ExchangeRate = CheckRate(rate);

    /// <summary>Hebt den Status an; er sinkt dabei nie (<c>neu = max(alt, n)</c>, Entwurf 3.9).</summary>
    public void RaiseStatus(int status) => Status = OrderStatusRules.Raise(Status, status);

    /// <summary>
    /// Ausdrückliche Rücksetzung des Status (Entwurf 3.9): auf 15, wenn die Disposition die Sperre
    /// aufhebt, oder auf 30, wenn eine Rechnung gelöscht wird. Eine Rücksetzung hebt nie an: Ist der
    /// Status schon tiefer, bleibt er.
    /// </summary>
    public void ResetStatus(int status)
    {
        if (status is not (CapturedStatus or ReportedStatus))
        {
            throw new BusinessRuleViolationException(
                "order.order.status_reset_invalid",
                $"Der Status eines Auftrags lässt sich nur auf {CapturedStatus} oder {ReportedStatus} zurücksetzen.");
        }

        Status = Math.Min(Status, status);
    }

    /// <summary>
    /// Verschiebt den Auftrag in ein anderes Dossier (Vertrag 2.4, <c>MoveOrderToDossier</c>).
    /// Wiederholbar: Liegt er schon dort, ändert sich nichts.
    /// </summary>
    public void MoveToDossier(Guid dossierId)
    {
        if (dossierId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("order.order.dossier_required", "Das Ziel-Dossier fehlt.");
        }

        if (DossierId != dossierId)
        {
            DossierId = dossierId;
        }
    }

    /// <summary>Ändert die Sprache der Texte und Papiere (de, fr, it, en).</summary>
    public void ChangeLanguage(string language) => Language = OrderLanguages.Normalize(language);

    /// <summary>Die Angaben des Kopfs als Wert, z. B. um einen Auftrag zu kopieren.</summary>
    public OrderHeaderData ToData() => new()
    {
        OrderTypeNumber = OrderTypeNumber,
        CustomerId = CustomerId,
        CustomerAddressId = CustomerAddressId,
        CustomerContactId = CustomerContactId,
        AccountAddressId = AccountAddressId,
        AccountContactId = AccountContactId,
        BookingAgentAddressId = BookingAgentAddressId,
        BookingAgentContactId = BookingAgentContactId,
        OriginAgentAddressId = OriginAgentAddressId,
        OriginAgentContactId = OriginAgentContactId,
        DestinationAgentAddressId = DestinationAgentAddressId,
        DestinationAgentContactId = DestinationAgentContactId,
        Title = Title,
        OrderDate = OrderDate,
        FirstContactDate = FirstContactDate,
        SurveyDate = SurveyDate,
        IsVisitRequired = IsVisitRequired,
        CustomerReference = CustomerReference,
        ResponsibleUserId = ResponsibleUserId,
        ExternalUserId = ExternalUserId,
        AccountManagerUserId = AccountManagerUserId,
        ResponsiblePerson = ResponsiblePerson,
        Contact1 = Contact1,
        Contact2 = Contact2,
        Phone1 = Phone1,
        Phone2 = Phone2,
        Mobile = Mobile,
        InternalCostCenter = InternalCostCenter,
        Email = Email,
        ReachableFrom = ReachableFrom,
        ReachableTo = ReachableTo,
        ContactTypeNumber = ContactTypeNumber,
        DeliveryTypeNumber = DeliveryTypeNumber,
        PaymentTermNumber = PaymentTermNumber,
        PriceListId = PriceListId,
        CurrencyId = CurrencyId,
        IsFlatRate = IsFlatRate,
        FlatTotal = FlatTotal,
        FlatTotalForeign = FlatTotalForeign,
        DiscountPercent = DiscountPercent,
        Discount2Percent = Discount2Percent,
        Discount3Percent = Discount3Percent,
        Discount4Percent = Discount4Percent,
        IsCashInvoice = IsCashInvoice,
        TextIntroduction = TextIntroduction,
        TextOurServices = TextOurServices,
        TextYourServices = TextYourServices,
        TextSpecial = TextSpecial,
        TextRemarks = TextRemarks,
        TextClosing = TextClosing,
        TextFreight = TextFreight,
        InternalNotes = InternalNotes,
        ObjectDescription = ObjectDescription,
        Volume = Volume,
        CleaningCompanyAddressId = CleaningCompanyAddressId,
        CleaningStatusNumber = CleaningStatusNumber,
    };

    private decimal CheckRate(decimal rate)
    {
        var checkedRate = OrderValues.Rate(rate, "order.order.exchange_rate_invalid", "Der Kurs");
        if (CurrencyId is null && checkedRate != 1m)
        {
            throw new BusinessRuleViolationException(
                "order.order.exchange_rate_without_currency",
                "Ohne Fremdwährung ist der Kurs immer 1.");
        }

        return checkedRate;
    }

    private void Apply(OrderHeaderData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Kopf unberührt.
        if (data.OrderDate == default)
        {
            throw new BusinessRuleViolationException("order.order.order_date_required", "Das Auftragsdatum fehlt.");
        }

        const string Prefix = "order.order.";
        var orderType = OrderValues.NotNegative(data.OrderTypeNumber, Prefix + "order_type_invalid", "Die Auftragsart");
        var contactType = OrderValues.NotNegative(data.ContactTypeNumber, Prefix + "contact_type_invalid", "Die Kontaktart");
        var deliveryType = OrderValues.NotNegative(data.DeliveryTypeNumber, Prefix + "delivery_type_invalid", "Die Lieferart");
        var paymentTerm = OrderValues.NotNegative(data.PaymentTermNumber, Prefix + "payment_term_invalid", "Die Zahlungskondition");
        var cleaningStatus = OrderValues.NotNegative(data.CleaningStatusNumber, Prefix + "cleaning_status_invalid", "Der Status der Reinigung");

        var title = OrderValues.Text(data.Title, TitleMaxLength, Prefix + "title_too_long", "Der Titel");
        var reference = OrderValues.Text(data.CustomerReference, CustomerReferenceMaxLength, Prefix + "customer_reference_too_long", "Die Referenz");
        var responsiblePerson = OrderValues.Text(data.ResponsiblePerson, ResponsiblePersonMaxLength, Prefix + "responsible_person_too_long", "Die verantwortliche Person");
        var contact1 = OrderValues.Text(data.Contact1, ContactMaxLength, Prefix + "contact_too_long", "Die Kontaktperson 1");
        var contact2 = OrderValues.Text(data.Contact2, ContactMaxLength, Prefix + "contact_too_long", "Die Kontaktperson 2");
        var phone1 = OrderValues.Text(data.Phone1, PhoneMaxLength, Prefix + "phone_too_long", "Das Telefon 1");
        var phone2 = OrderValues.Text(data.Phone2, PhoneMaxLength, Prefix + "phone_too_long", "Das Telefon 2");
        var mobile = OrderValues.Text(data.Mobile, PhoneMaxLength, Prefix + "phone_too_long", "Das Mobile");
        var costCenter = OrderValues.Text(data.InternalCostCenter, PhoneMaxLength, Prefix + "cost_center_too_long", "Die interne Kostenstelle");
        var email = OrderValues.Text(data.Email, EmailMaxLength, Prefix + "email_too_long", "Die E-Mail-Adresse");
        var objectDescription = OrderValues.PlainText(data.ObjectDescription, ObjectDescriptionMaxLength, Prefix + "object_too_long", "Das Objekt");
        var volume = OrderValues.PlainText(data.Volume, VolumeMaxLength, Prefix + "volume_too_long", "Das Volumen");
        var notes = OrderValues.PlainText(data.InternalNotes, OrderValues.NotesMaxLength, Prefix + "notes_too_long", "Die internen Notizen");

        var introduction = OrderValues.FormattedText(data.TextIntroduction, Prefix + "text_too_long", "Die Einleitung");
        var ourServices = OrderValues.FormattedText(data.TextOurServices, Prefix + "text_too_long", "Der Text «Unsere Leistungen»");
        var yourServices = OrderValues.FormattedText(data.TextYourServices, Prefix + "text_too_long", "Der Text «Ihre Leistungen»");
        var special = OrderValues.FormattedText(data.TextSpecial, Prefix + "text_too_long", "Der Text «Spezielles»");
        var remarks = OrderValues.FormattedText(data.TextRemarks, Prefix + "text_too_long", "Der Text «Bemerkungen»");
        var closing = OrderValues.FormattedText(data.TextClosing, Prefix + "text_too_long", "Der Schlusstext");
        var freight = OrderValues.FormattedText(data.TextFreight, Prefix + "text_too_long", "Das Transportgut");

        var discount1 = OrderValues.Percent(data.DiscountPercent, Prefix + "discount_invalid", "Der Gesamtrabatt");
        var discount2 = OrderValues.Percent(data.Discount2Percent, Prefix + "discount_invalid", "Die Rabattstufe 2");
        var discount3 = OrderValues.Percent(data.Discount3Percent, Prefix + "discount_invalid", "Die Rabattstufe 3");
        var discount4 = OrderValues.Percent(data.Discount4Percent, Prefix + "discount_invalid", "Die Rabattstufe 4");

        // Ohne Pauschal-Modus gibt es keinen Pauschalbetrag: das Original überschreibt ihn mit der Summe (R-21).
        var flatTotal = data.IsFlatRate ? OrderValues.Money(data.FlatTotal, Prefix + "flat_total_invalid", "Der Pauschalbetrag") : 0m;
        var flatTotalForeign = data.IsFlatRate
            ? OrderValues.Money(data.FlatTotalForeign, Prefix + "flat_total_invalid", "Der Pauschalbetrag in Fremdwährung")
            : 0m;

        OrderTypeNumber = orderType;
        CustomerId = OrderValues.OptionalId(data.CustomerId);
        CustomerAddressId = OrderValues.OptionalId(data.CustomerAddressId);
        CustomerContactId = OrderValues.OptionalId(data.CustomerContactId);
        AccountAddressId = OrderValues.OptionalId(data.AccountAddressId);
        AccountContactId = OrderValues.OptionalId(data.AccountContactId);
        BookingAgentAddressId = OrderValues.OptionalId(data.BookingAgentAddressId);
        BookingAgentContactId = OrderValues.OptionalId(data.BookingAgentContactId);
        OriginAgentAddressId = OrderValues.OptionalId(data.OriginAgentAddressId);
        OriginAgentContactId = OrderValues.OptionalId(data.OriginAgentContactId);
        DestinationAgentAddressId = OrderValues.OptionalId(data.DestinationAgentAddressId);
        DestinationAgentContactId = OrderValues.OptionalId(data.DestinationAgentContactId);
        Title = title;
        OrderDate = data.OrderDate;
        FirstContactDate = data.FirstContactDate;

        // Ohne «Besichtigung» ist das Datum gesperrt und wird geleert (X:1187-1189; laut A13 3.2).
        IsVisitRequired = data.IsVisitRequired;
        SurveyDate = data.IsVisitRequired ? data.SurveyDate : null;

        CustomerReference = reference;
        ResponsibleUserId = OrderValues.OptionalId(data.ResponsibleUserId);
        ExternalUserId = OrderValues.OptionalId(data.ExternalUserId);
        AccountManagerUserId = OrderValues.OptionalId(data.AccountManagerUserId);
        ResponsiblePerson = responsiblePerson;
        Contact1 = contact1;
        Contact2 = contact2;
        Phone1 = phone1;
        Phone2 = phone2;
        Mobile = mobile;
        InternalCostCenter = costCenter;
        Email = email;
        ReachableFrom = data.ReachableFrom;
        ReachableTo = data.ReachableTo;
        ContactTypeNumber = contactType;
        DeliveryTypeNumber = deliveryType;
        PaymentTermNumber = paymentTerm;
        PriceListId = OrderValues.OptionalId(data.PriceListId);
        CurrencyId = OrderValues.OptionalId(data.CurrencyId);
        IsFlatRate = data.IsFlatRate;
        FlatTotal = flatTotal;
        FlatTotalForeign = flatTotalForeign;
        DiscountPercent = discount1;
        Discount2Percent = discount2;
        Discount3Percent = discount3;
        Discount4Percent = discount4;
        IsCashInvoice = data.IsCashInvoice;
        TextIntroduction = introduction;
        TextOurServices = ourServices;
        TextYourServices = yourServices;
        TextSpecial = special;
        TextRemarks = remarks;
        TextClosing = closing;
        TextFreight = freight;
        InternalNotes = notes;
        ObjectDescription = objectDescription;
        Volume = volume;
        CleaningCompanyAddressId = OrderValues.OptionalId(data.CleaningCompanyAddressId);
        CleaningStatusNumber = cleaningStatus;
    }
}
