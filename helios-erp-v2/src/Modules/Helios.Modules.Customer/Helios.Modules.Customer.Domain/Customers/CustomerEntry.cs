using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Domain.Customers;

/// <summary>
/// Kunde der Stammdaten (Altsystem: <c>tblCustomer</c>, Maske «Kunde»).
/// </summary>
/// <remarks>
/// <para>
/// Ein Kunde ist eine Adresse des Moduls Adressen mit den Angaben für Offerte, Auftrag, Rechnung
/// und Lager: Kundennummer (Debitorennummer der Buchhaltung), Gruppe, Währung, Zahlungskondition,
/// Kontierungsvorschlag, Rabatt und Sperre. Name und Anschrift stehen an der Adresse; der Kunde
/// führt nur deren Id.
/// </para>
/// <para>
/// Damit die Kundenliste auf dem Server nach dem Namen suchen und ordnen kann, ohne das Modul
/// Adressen zu kennen, trägt der Kunde eine Kopie von Name und Adressnummer
/// (<see cref="Name"/>, <see cref="AddressNumber"/>). Sie wird beim Zuordnen der Adresse und bei
/// jedem Speichern des Kunden erneuert. Massgebend für Dokumente bleibt die Adresse selbst.
/// </para>
/// <para>
/// Das Altsystem heisst das Modul wie die Tabelle; hier trägt die Entität den Namen
/// <c>CustomerEntry</c>, weil <c>Customer</c> der Namensraum des Moduls ist.
/// </para>
/// </remarks>
public sealed class CustomerEntry : AuditableEntity<CustomerEntryId>
{
    /// <summary>Name und Vorname einer Adresse in einer Zeile (400 + 1 + 200 Zeichen), aufgerundet.</summary>
    public const int NameMaxLength = 610;

    public const int RemarksMaxLength = 20000;

    public const int CostCenterMaxLength = 500;

    /// <summary>Vorgabe eines neuen Kunden wie im Altsystem (<c>usp_CUST_NewCustomer</c>: 30 Tage).</summary>
    public const int DefaultInvoicingPeriod = 30;

    /// <summary>Vorgabe eines neuen Kunden wie im Altsystem (<c>usp_CUST_NewCustomer</c>: Wert 1).</summary>
    public const int DefaultAccountProposal = 1;

    /// <summary>
    /// Kontierungsvorschlag «nach Bereich»: Nur bei diesem Wert lässt die Maske des Altsystems
    /// das Feld «Bereich» ändern (<c>Customer.resolved.xml</c>, Bedingung <c>DepartmentList.Readonly</c>).
    /// </summary>
    public const int AccountProposalByDepartment = 20;

    private CustomerEntry(CustomerEntryId id)
        : base(id)
    {
        Name = string.Empty;
        Remarks = string.Empty;
        CostCenter = string.Empty;
    }

    private CustomerEntry()
    {
        Name = string.Empty;
        Remarks = string.Empty;
        CostCenter = string.Empty;
    }

    /// <summary>
    /// «Kunden-Nr.» (Altsystem: <c>intSesamID</c>): die Debitorennummer, unter der die Buchhaltung
    /// den Kunden führt. Der Server vergibt sie beim Anlegen; danach ist sie fest. 0 kommt nur
    /// bei migrierten Altdaten vor.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>
    /// «Kundenadr.» (Altsystem: <c>intAddrID</c>): Id einer Adresse des Moduls Adressen. Leer nur
    /// bei migrierten Altdaten ohne Adresse.
    /// </summary>
    public Guid? AddressId { get; private set; }

    /// <summary>Kopie von Name und Vorname der Kundenadresse, einzeilig; für Liste und Suche.</summary>
    public string Name { get; private set; }

    /// <summary>Kopie der Adressnummer der Kundenadresse («Adr.-Nr.»); 0 = ohne Nummer.</summary>
    public int AddressNumber { get; private set; }

    /// <summary>«Rechnungsadr.» (Altsystem: <c>intInvoiceAddrID</c>); leer = Kundenadresse.</summary>
    public Guid? InvoiceAddressId { get; private set; }

    /// <summary>
    /// «Lieferadr.» (Altsystem: <c>intDeliveryAddrID</c>): abweichende Lieferadresse, selten
    /// gebraucht; leer = keine. Id einer Adresse des Moduls Adressen.
    /// </summary>
    public Guid? DeliveryAddressId { get; private set; }

    /// <summary>
    /// «Abholadr.» (Altsystem: <c>intPickupAddrID</c>): abweichende Abholadresse, selten
    /// gebraucht; leer = keine. Id einer Adresse des Moduls Adressen.
    /// </summary>
    public Guid? PickupAddressId { get; private set; }

    /// <summary>«Kundengruppe» (Altsystem: <c>intCustomerGroupID</c>).</summary>
    public CustomerGroupId? GroupId { get; private set; }

    /// <summary>«Priorität» (Altsystem: <c>intPriority</c>); Planung und Disposition ordnen danach.</summary>
    public int Priority { get; private set; }

    /// <summary>«Kundentyp» (Altsystem: <c>intType</c>): Nummer eines Werts der Typ-Gruppe 1003; 0 = keiner.</summary>
    public int TypeNumber { get; private set; }

    /// <summary>«Währung» (Altsystem: <c>intCurrencyID</c>).</summary>
    public Guid? CurrencyId { get; private set; }

    /// <summary>«Währung2» (Altsystem: <c>intCurrencyID2</c>).</summary>
    public Guid? SecondCurrencyId { get; private set; }

    /// <summary>«Bank» (Altsystem: <c>intBankID</c>): Vorschlag für die Bank einer Rechnung.</summary>
    public Guid? BankId { get; private set; }

    /// <summary>
    /// «Preisliste» (Altsystem: <c>intPriceID</c>): Id einer Preisliste des Moduls Artikel (Maske
    /// «Artikelpreise»). Offerte, Auftrag und Rechnung schlagen sie vor, wenn der Beleg keine
    /// eigene nennt. Das Modul kennt jene Stammdaten nicht; ob es die Preisliste gibt, prüft es nicht.
    /// </summary>
    public Guid? PriceListId { get; private set; }

    /// <summary>
    /// «Preisliste» als Schlüssel des Altsystems (<c>intPriceID</c>). Die Datenübernahme setzt
    /// daraus <see cref="PriceListId"/> (<see cref="AdoptLegacyPriceList"/>), sobald die Preislisten
    /// übernommen sind. Ändert oder leert ein Benutzer die Preisliste, entfällt der Schlüssel: Was
    /// der Benutzer entschieden hat, überschreibt eine erneute Übernahme nicht.
    /// </summary>
    public int? PriceListLegacyId { get; private set; }

    /// <summary>
    /// «Kontierungsvorschlag» (Altsystem: <c>intAccountProposal</c>): Nummer eines Werts der
    /// Typ-Gruppe 1206. Rechnung und Buchhaltung lesen ihn.
    /// </summary>
    public int AccountProposalNumber { get; private set; }

    /// <summary>«Bereich» (Altsystem: <c>intCompDepID</c>): Id eines Bereichs der Systemverwaltung.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>«Zahlungskondition» (Altsystem: <c>intTermOfPaymentID</c>): Nummer eines Werts der Typ-Gruppe 1273; 0 = keine.</summary>
    public int PaymentTermNumber { get; private set; }

    /// <summary>«Rabatt (%)» (Altsystem: <c>decDiscount</c>): Vorschlag für den Rabatt einer Rechnung.</summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>«Abr.-Periode (Lager)» in Tagen (Altsystem: <c>intWarehousePeriodOfInvoicing</c>).</summary>
    public int WarehouseInvoicingPeriod { get; private set; }

    /// <summary>«Abr.-Periode (Miete)» in Tagen (Altsystem: <c>intRMMPeriodOfInvoicing</c>).</summary>
    public int RentalInvoicingPeriod { get; private set; }

    /// <summary>«Aktiv». Inaktive Kunden stehen in anderen Masken nicht zur Auswahl.</summary>
    public bool IsActive { get; private set; }

    /// <summary>«Inaktiv ab» (Altsystem: <c>dtmInactiveFrom</c>); geht an die Buchhaltung.</summary>
    public DateOnly? InactiveFrom { get; private set; }

    /// <summary>
    /// «Kunde gesperrt» (Altsystem: <c>IsBalanceDueOverruled</c>). Gesperrte Kunden bietet das
    /// Altsystem in Auftrag, Rechnung und Projekt nicht zur Auswahl an (<c>usp_CUST_GetCustomerList</c>).
    /// </summary>
    public bool IsBlocked { get; private set; }

    /// <summary>«Bemerkungen» als reiner Text (im Altsystem formatiert).</summary>
    public string Remarks { get; private set; }

    /// <summary>
    /// Kostenstelle (Altsystem: <c>strCostCenter</c>). Die Maske des Altsystems hat kein Feld
    /// dafür; der Rechnungsdruck liest sie. Sie wird aufbewahrt.
    /// </summary>
    public string CostCenter { get; private set; }

    /// <summary>
    /// «Bewilligung» (Altsystem: <c>tblCustomerLicense.intLicenseType</c>): Nummern von Werten der
    /// Typ-Gruppe 1047, aufsteigend und ohne Doppel.
    /// </summary>
    public int[] LicenseTypeNumbers { get; private set; } = [];

    /// <summary>Schlüssel im Altsystem (<c>tblCustomer.intCustomerID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt einen Kunden an. Die Kundenadresse wird danach mit <see cref="AssignAddress"/> zugeordnet.</summary>
    /// <param name="id">Identität.</param>
    /// <param name="number">Kundennummer; 0 nur für migrierte Altdaten ohne Nummer.</param>
    /// <param name="data">Die übrigen Angaben.</param>
    /// <param name="legacyId">Schlüssel im Altsystem.</param>
    public static CustomerEntry Create(CustomerEntryId id, int number, CustomerData data, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Kunden darf nicht leer sein.", nameof(id));
        }

        if (number < 0)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.number_negative",
                "Die Kundennummer darf nicht negativ sein.");
        }

        var customer = new CustomerEntry(id) { Number = number, LegacyId = legacyId };
        customer.Change(data);
        return customer;
    }

    /// <summary>
    /// Ordnet die Kundenadresse zu oder erneuert die Kopie ihres Namens. Eine einmal zugeordnete
    /// Adresse lässt sich nicht durch eine andere ersetzen (wie im Altsystem: «Kundenadresse
    /// ändern» ist nur ohne Adresse möglich); Dokumente des Kunden beruhen auf ihr.
    /// </summary>
    /// <param name="addressId">Id der Adresse.</param>
    /// <param name="name">Name und Vorname der Adresse.</param>
    /// <param name="addressNumber">Adressnummer; 0 = ohne Nummer.</param>
    public void AssignAddress(Guid addressId, string? name, int addressNumber)
    {
        if (addressId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.address_empty",
                "Die Kundenadresse ist keine gültige Id.");
        }

        if (AddressId is { } current && current != addressId)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.address_fixed",
                "Die Kundenadresse lässt sich nicht mehr ändern. Für eine andere Adresse einen neuen Kunden anlegen.");
        }

        if (addressNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.address_number_negative",
                "Die Adressnummer darf nicht negativ sein.");
        }

        var newName = Limit(NormalizeName(name), NameMaxLength, "customer.customer.name_too_long", "Der Name");

        AddressId = addressId;
        Name = newName;
        AddressNumber = addressNumber;
    }

    /// <summary>Ändert alle Angaben ausser Kundennummer und Kundenadresse.</summary>
    public void Change(CustomerData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt der Kunde unverändert.
        NotNegative(data.Priority, "customer.customer.priority_negative", "Die Priorität");
        NotNegative(data.TypeNumber, "customer.customer.type_negative", "Der Kundentyp");
        NotNegative(data.AccountProposalNumber, "customer.customer.account_proposal_negative", "Der Kontierungsvorschlag");
        NotNegative(data.PaymentTermNumber, "customer.customer.payment_term_negative", "Die Zahlungskondition");
        NotNegative(data.WarehouseInvoicingPeriod, "customer.customer.warehouse_period_negative", "Die Abrechnungsperiode (Lager)");
        NotNegative(data.RentalInvoicingPeriod, "customer.customer.rental_period_negative", "Die Abrechnungsperiode (Miete)");

        if (data.DiscountPercent is < 0m or > 100m)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.discount_out_of_range",
                "Der Rabatt muss zwischen 0 und 100 Prozent liegen.");
        }

        if (decimal.Round(data.DiscountPercent, 2) != data.DiscountPercent)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.discount_precision",
                "Der Rabatt hat höchstens zwei Nachkommastellen.");
        }

        if (data.PriceListLegacyId is <= 0)
        {
            throw new BusinessRuleViolationException(
                "customer.customer.price_list_invalid",
                "Die Preisliste ist kein gültiger Schlüssel.");
        }

        NotEmpty(data.InvoiceAddressId, "customer.customer.invoice_address_empty", "Die Rechnungsadresse");
        NotEmpty(data.DeliveryAddressId, "customer.customer.delivery_address_empty", "Die Lieferadresse");
        NotEmpty(data.PickupAddressId, "customer.customer.pickup_address_empty", "Die Abholadresse");
        NotEmpty(data.GroupId?.Value, "customer.customer.group_empty", "Die Kundengruppe");
        NotEmpty(data.CurrencyId, "customer.customer.currency_empty", "Die Währung");
        NotEmpty(data.SecondCurrencyId, "customer.customer.second_currency_empty", "Die zweite Währung");
        NotEmpty(data.BankId, "customer.customer.bank_empty", "Die Bank");
        NotEmpty(data.PriceListId, "customer.customer.price_list_empty", "Die Preisliste");
        NotEmpty(data.DepartmentId, "customer.customer.department_empty", "Der Bereich");

        if ((data.LicenseTypeNumbers ?? []).Any(number => number <= 0))
        {
            throw new BusinessRuleViolationException(
                "customer.customer.license_invalid",
                "Eine Bewilligung ist kein gültiger Typ.");
        }

        var remarks = Limit(NormalizeText(data.Remarks), RemarksMaxLength, "customer.customer.remarks_too_long", "Die Bemerkungen");
        var costCenter = Limit(NormalizeName(data.CostCenter), CostCenterMaxLength, "customer.customer.cost_center_too_long", "Die Kostenstelle");

        InvoiceAddressId = data.InvoiceAddressId;
        DeliveryAddressId = data.DeliveryAddressId;
        PickupAddressId = data.PickupAddressId;
        GroupId = data.GroupId;
        Priority = data.Priority;
        TypeNumber = data.TypeNumber;
        CurrencyId = data.CurrencyId;
        SecondCurrencyId = data.SecondCurrencyId;
        BankId = data.BankId;

        // Wer die Preisliste ändert oder leert, hat entschieden: Der Schlüssel des Altsystems
        // entfällt, damit die Datenübernahme die alte Preisliste nicht wieder einträgt. Die Maske
        // gibt den Schlüssel unverändert zurück; nennt die Eingabe zur neuen Preisliste einen
        // anderen Schlüssel als den bisherigen, gilt dieser (so lässt sich eine Änderung mit dem
        // Stand aus ToData zurücknehmen).
        var priceListChanged = data.PriceListId != PriceListId;
        PriceListLegacyId = priceListChanged && data.PriceListLegacyId == PriceListLegacyId ? null : data.PriceListLegacyId;
        PriceListId = data.PriceListId;
        AccountProposalNumber = data.AccountProposalNumber;
        DepartmentId = data.DepartmentId;
        PaymentTermNumber = data.PaymentTermNumber;
        DiscountPercent = data.DiscountPercent;
        WarehouseInvoicingPeriod = data.WarehouseInvoicingPeriod;
        RentalInvoicingPeriod = data.RentalInvoicingPeriod;
        IsActive = data.IsActive;
        InactiveFrom = data.InactiveFrom;
        IsBlocked = data.IsBlocked;
        Remarks = remarks;
        CostCenter = costCenter;
        LicenseTypeNumbers = (data.LicenseTypeNumbers ?? []).Distinct().Order().ToArray();
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt die Preisliste ein, sobald die Preislisten übernommen sind.
    /// Geändert wird nur diese Angabe.
    /// </summary>
    /// <remarks>
    /// Eingetragen wird nur, wenn der Kunde den Schlüssel des Altsystems noch führt
    /// (<see cref="PriceListLegacyId"/>) und noch keine Preisliste eingetragen ist. Hat ein
    /// Benutzer die Preisliste geändert oder geleert, fehlt der Schlüssel (siehe
    /// <see cref="Change"/>), und die Übernahme lässt die Angabe in Ruhe. Der Schlüssel bleibt
    /// nach dem Eintragen bestehen; er zeigt, woher die Preisliste stammt.
    /// </remarks>
    /// <param name="priceListId">Preisliste zu <see cref="PriceListLegacyId"/>; <c>null</c> lässt den Kunden unverändert.</param>
    /// <returns>Ob die Preisliste eingetragen wurde.</returns>
    public bool AdoptLegacyPriceList(Guid? priceListId)
    {
        if (PriceListLegacyId is null || PriceListId is not null || priceListId is not { } id || id == Guid.Empty)
        {
            return false;
        }

        PriceListId = id;
        return true;
    }

    /// <summary>Die änderbaren Angaben im jetzigen Stand; Ausgangspunkt für eine Änderung einzelner Felder.</summary>
    public CustomerData ToData() =>
        new()
        {
            InvoiceAddressId = InvoiceAddressId,
            DeliveryAddressId = DeliveryAddressId,
            PickupAddressId = PickupAddressId,
            GroupId = GroupId,
            Priority = Priority,
            TypeNumber = TypeNumber,
            CurrencyId = CurrencyId,
            SecondCurrencyId = SecondCurrencyId,
            BankId = BankId,
            PriceListId = PriceListId,
            PriceListLegacyId = PriceListLegacyId,
            AccountProposalNumber = AccountProposalNumber,
            DepartmentId = DepartmentId,
            PaymentTermNumber = PaymentTermNumber,
            DiscountPercent = DiscountPercent,
            WarehouseInvoicingPeriod = WarehouseInvoicingPeriod,
            RentalInvoicingPeriod = RentalInvoicingPeriod,
            IsActive = IsActive,
            InactiveFrom = InactiveFrom,
            IsBlocked = IsBlocked,
            Remarks = Remarks,
            CostCenter = CostCenter,
            LicenseTypeNumbers = LicenseTypeNumbers,
        };

    /// <summary>
    /// Bringt einen Namen in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche und
    /// mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Mehrzeiliger Text in der gespeicherten Form: einheitliche Zeilenenden, ohne Leerraum am Rand.</summary>
    public static string NormalizeText(string? text) =>
        (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

    private static void NotNegative(int value, string rule, string fieldName)
    {
        if (value < 0)
        {
            throw new BusinessRuleViolationException(rule, $"{fieldName} darf nicht negativ sein.");
        }
    }

    private static void NotEmpty(Guid? value, string rule, string fieldName)
    {
        if (value == Guid.Empty)
        {
            throw new BusinessRuleViolationException(rule, $"{fieldName} ist keine gültige Id.");
        }
    }

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
