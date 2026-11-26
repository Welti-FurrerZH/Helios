using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>Das Druckmodell einer Rechnung mit dem, was der Aufrufer dazu wissen muss.</summary>
/// <param name="Model">Die Rechnung, wie sie gedruckt wird.</param>
/// <param name="DepartmentId">Bereich der Rechnung (für Druckvorlagen und Drucklayout); <c>null</c>, wenn keiner gesetzt ist.</param>
/// <param name="IsFinal">Die Rechnung ist definitiv (Status 45) und im neuen System abgeschlossen: Ihr PDF ist ein Beleg.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter der Rechnung.</param>
/// <param name="Warnings">Was beim Lesen fehlte.</param>
public sealed record InvoicePrintSource(
    InvoicePrintModel Model,
    Guid? DepartmentId,
    bool IsFinal,
    Guid ResponsibleUserId,
    IReadOnlyList<string> Warnings);

/// <summary>Liest die Rechnung und alles, was ihr Druck zeigt (Entwurf «Rechnung» 5.7).</summary>
public interface IInvoicePrintModelLoader
{
    /// <summary>Das Druckmodell einer Rechnung; <c>NotFoundError</c>, wenn es sie nicht gibt.</summary>
    Task<Result<InvoicePrintSource>> LoadAsync(Guid invoiceId, bool asCopy, CancellationToken ct);

    /// <summary>
    /// Die Druckmodelle mehrerer Rechnungen in der Reihenfolge von <paramref name="invoiceIds"/>,
    /// gebündelt gelesen (Vertrag K-2: nie je Rechnung); <c>NotFoundError</c>, wenn eine fehlt.
    /// </summary>
    Task<Result<IReadOnlyList<InvoicePrintSource>>> LoadManyAsync(IReadOnlyList<Guid> invoiceIds, bool asCopy, CancellationToken ct);
}

/// <summary>
/// Füllt das Druckmodell. Eine definitive Rechnung (Status 45) wird aus ihren Momentaufnahmen
/// gelesen (Entwurf 3.6): Anschrift, Kunden- und Dossier-Nummer, Währung, Zahlungskondition, Bank,
/// Referenz und Zahlteil ändern sich nicht mehr, wenn sich Kunde, Adresse oder Bank ändern. Ein
/// Entwurf und eine übernommene Rechnung ohne Momentaufnahme werden aus den heutigen Stammdaten
/// gelesen. Nicht festgeschrieben sind die Angaben des Briefs: Bezeichnung des Bereichs,
/// Kontaktangaben des Sachbearbeiters, MwSt.-Nummer, «Betrifft» und Werbetext.
/// </summary>
public sealed class InvoicePrintModelLoader(
    IInvoiceRepository invoices,
    IInvoiceOrganisation organisation,
    IInvoiceDossierDirectory dossiers,
    IInvoiceCustomerDirectory customers,
    IInvoiceAddressBook addresses,
    IInvoiceFinance finance) : IInvoicePrintModelLoader
{
    /// <summary>Typgruppe «Einheit».</summary>
    public const int UnitGroupKey = 1072;

    /// <summary>Typgruppe «Zahlungskondition».</summary>
    public const int PaymentTermGroupKey = 1273;

    /// <summary>Hinweis bei einer übernommenen Rechnung.</summary>
    public const string LegacyWarning =
        "Übernommene Rechnung: Anschrift, Kundenangaben und Bank stammen aus den heutigen Stammdaten; massgebend ist der Beleg des Altsystems.";

    /// <summary>Hinweis, wenn Firma, Bereiche und Benutzer nicht lesbar sind.</summary>
    public const string OrganisationWarning =
        "Firma, Bereich und Sachbearbeiter sind nicht lesbar (Systemverwaltung nicht angeschlossen); diese Angaben fehlen im Druck.";

    /// <summary>
    /// Hinweis, wenn die Referenz einer übernommenen Rechnung nicht zum heutigen Konto passt (QR-Referenz nur
    /// mit QR-IBAN, Creditor Reference nur mit IBAN; zahlteil/B6): Die Referenz wird dann nicht gedruckt.
    /// </summary>
    public const string LegacyReferenceWarning =
        "Übernommene Rechnung: Die Zahlungsreferenz passt nicht zum heutigen Konto der Bank (QR-Referenz nur mit QR-IBAN, Creditor Reference nur mit IBAN) und wird nicht gedruckt.";

    /// <summary>
    /// Hinweis, wenn eine gebuchte Rechnung ohne Zahlungsreferenz nur über eine QR-IBAN bezahlt werden kann
    /// (zahlteil/B6, Nachprüfung): Die Bank führt keine IBAN, eine Zahlung auf die QR-IBAN verlangt aber eine QR-Referenz.
    /// </summary>
    public const string QrIbanWithoutReferenceWarning =
        "Die Rechnung hat keine Zahlungsreferenz, die Bank führt aber nur eine QR-IBAN; eine Zahlung auf eine QR-IBAN ohne QR-Referenz weist die Bank ab. Bitte bei der Bank die IBAN ergänzen.";

    /// <summary>Hinweis, wenn die MwSt.-Nr. der Firma fehlt (zahlteil/B5): Sie fehlt dann auf der definitiven Rechnung.</summary>
    public const string VatNumberMissingWarning =
        "Die MwSt.-Nr. der Firma fehlt; sie steht nicht auf der Rechnung. Bitte in den Angaben der Firma ergänzen.";

    private const int MaxIdsPerCall = 200;

    /// <inheritdoc />
    public async Task<Result<InvoicePrintSource>> LoadAsync(Guid invoiceId, bool asCopy, CancellationToken ct)
    {
        var invoice = await invoices.GetWithLinesAsync(InvoiceDocumentId.From(invoiceId), ct);
        if (invoice is null)
        {
            return Result.Fail<InvoicePrintSource>(InvoicePrintErrors.InvoiceNotFound(invoiceId));
        }

        var sources = await BuildAsync([invoice], asCopy, ct);
        return Result.Ok(sources[0]);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<InvoicePrintSource>>> LoadManyAsync(IReadOnlyList<Guid> invoiceIds, bool asCopy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(invoiceIds);
        var wanted = invoiceIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var found = new Dictionary<Guid, InvoiceDocument>();
        foreach (var chunk in wanted.Chunk(MaxIdsPerCall))
        {
            var loaded = await invoices.ListWithLinesAsync([.. chunk.Select(InvoiceDocumentId.From)], ct);
            foreach (var invoice in loaded)
            {
                found[invoice.Id.Value] = invoice;
            }
        }

        var missing = wanted.FirstOrDefault(id => !found.ContainsKey(id));
        if (missing != Guid.Empty)
        {
            return Result.Fail<IReadOnlyList<InvoicePrintSource>>(InvoicePrintErrors.InvoiceNotFound(missing));
        }

        return Result.Ok(await BuildAsync([.. wanted.Select(id => found[id])], asCopy, ct));
    }

    private async Task<IReadOnlyList<InvoicePrintSource>> BuildAsync(IReadOnlyList<InvoiceDocument> documents, bool asCopy, CancellationToken ct)
    {
        var context = await ReadContextAsync(documents, ct);
        var result = new List<InvoicePrintSource>(documents.Count);
        foreach (var invoice in documents)
        {
            result.Add(await ToSourceAsync(invoice, asCopy, context, ct));
        }

        return result;
    }

    /// <summary>Alles, was für mehrere Rechnungen gemeinsam gelesen wird: je Anbieter ein Aufruf mit allen Ids.</summary>
    private async Task<LoadContext> ReadContextAsync(IReadOnlyList<InvoiceDocument> documents, CancellationToken ct)
    {
        var company = await organisation.GetCompanyProfileAsync(ct);
        var departments = (await organisation.GetDepartmentsAsync(ct)).ToDictionary(department => department.Id);

        var clerks = new Dictionary<Guid, InvoiceUserContact>();
        foreach (var chunk in Ids(documents.Select(invoice => (Guid?)invoice.ResponsibleUserId)).Chunk(MaxIdsPerCall))
        {
            foreach (var contact in await organisation.GetUserContactsAsync(chunk, ct))
            {
                clerks[contact.Id] = contact;
            }
        }

        var dossierById = new Dictionary<Guid, InvoiceDossier>();
        foreach (var chunk in Ids(documents.Select(invoice => (Guid?)invoice.DossierId)).Chunk(MaxIdsPerCall))
        {
            foreach (var dossier in await dossiers.GetManyAsync(chunk, ct))
            {
                dossierById[dossier.Id] = dossier;
            }
        }

        // Kunden und Adressen: für Rechnungen ohne Momentaufnahme die Anschrift, für alle die E-Mail der Mail.
        var customerById = new Dictionary<Guid, InvoiceCustomer>();
        foreach (var chunk in Ids(documents.Select(invoice => (Guid?)invoice.CustomerId)).Chunk(MaxIdsPerCall))
        {
            foreach (var customer in await customers.GetManyAsync(chunk, ct))
            {
                customerById[customer.Id] = customer;
            }
        }

        var addressIds = Ids(documents.Select(invoice => AddressIdOf(invoice, customerById)));
        var addressById = new Dictionary<Guid, InvoiceAddress>();
        foreach (var chunk in addressIds.Chunk(MaxIdsPerCall))
        {
            foreach (var address in await addresses.GetManyAsync(chunk, ct))
            {
                addressById[address.Id] = address;
            }
        }

        return new LoadContext(company, departments, clerks, dossierById, customerById, addressById);
    }

    private async Task<InvoicePrintSource> ToSourceAsync(InvoiceDocument invoice, bool asCopy, LoadContext context, CancellationToken ct)
    {
        var warnings = new List<string>();
        if (!organisation.IsAvailable)
        {
            warnings.Add(OrganisationWarning);
        }

        var language = InvoicePrintFormat.Language(invoice.Language);
        var debtor = invoice.IsDraft ? null : invoice.DebtorSnapshot;
        var payment = invoice.IsDraft ? null : invoice.PaymentSnapshot;
        var isBooked = !invoice.IsDraft;
        var isFinal = invoice.IsFinal && !invoice.IsLegacy && debtor is not null && payment is not null;
        if (isBooked && !isFinal)
        {
            warnings.Add(LegacyWarning);
        }

        var currency = await CurrencyAsync(invoice, debtor, context, warnings, ct);
        var foreign = !currency.IsBase;

        context.Departments.TryGetValue(invoice.DepartmentId, out var department);
        context.Dossiers.TryGetValue(invoice.DossierId, out var dossier);
        context.Customers.TryGetValue(invoice.CustomerId, out var customer);
        var address = AddressIdOf(invoice, context.Customers) is { } addressId && context.Addresses.TryGetValue(addressId, out var foundAddress)
            ? foundAddress
            : null;
        var contact = invoice.InvoiceContactId is { } contactId ? address?.Contacts.FirstOrDefault(candidate => candidate.Id == contactId) : null;

        var units = await TypeTextsAsync(context, UnitGroupKey, language, ct);
        var paymentTerm = payment is not null && !string.IsNullOrWhiteSpace(payment.PaymentTermText)
            ? payment.PaymentTermText
            : TextOf(await TypeTextsAsync(context, PaymentTermGroupKey, language, ct), invoice.PaymentTermNumber);

        var lines = invoice.Lines;
        var uniformDiscount = UniformLineDiscount(invoice, lines);
        var printLines = lines.Select(line => ToPrintLine(line, foreign, uniformDiscount is null, units)).ToList();

        var bank = payment is not null
            ? BankFromSnapshot(payment)
            : await BankFromMasterDataAsync(invoice, context.Company, currency.IsoCode, foreign, warnings, ct);

        // zahlteil/B5: Die MwSt.-Nr. ist eine Pflichtangabe des Belegs; fehlt sie in den Angaben der Firma,
        // fällt sie im Druck weg. Ein Hinweis beim Abschliessen (über die Ablage) und bei jedem Druck des Belegs.
        if (isFinal && context.Company is { } company && string.IsNullOrWhiteSpace(company.VatNumber))
        {
            warnings.Add(VatNumberMissingWarning);
        }

        var model = new InvoicePrintModel
        {
            InvoiceId = invoice.Id.Value,
            Number = invoice.Number is > 0 ? invoice.Number : null,
            IsCreditNote = invoice.Kind == InvoiceKind.CreditNote,
            IsDraft = invoice.IsDraft,
            // Eine übernommene Rechnung entsteht hier nie als Beleg: jedes PDF davon ist eine Kopie.
            IsCopy = isBooked && (asCopy || !isFinal),
            Language = language,
            InvoiceDate = invoice.InvoiceDate,
            CurrencyIsoCode = currency.IsoCode,
            DepartmentName = department?.Name ?? string.Empty,
            Clerk = context.Clerks.TryGetValue(invoice.ResponsibleUserId, out var clerk)
                ? new InvoicePrintClerk(clerk.DisplayName, clerk.Phone, clerk.Email)
                : null,
            CompanyVatNumber = context.Company?.VatNumber ?? string.Empty,
            CompanyCity = FirstNonEmpty(payment?.CreditorCity, context.Company?.City),
            CustomerNumber = debtor is not null ? Positive(debtor.CustomerNumber) : Positive(customer?.Number),
            DossierNumber = debtor is { DossierNumber: > 0 } ? debtor.DossierNumber : dossier?.Number,
            Subject = dossier?.Name2 ?? string.Empty,
            AddressLines = AddressLines(invoice, debtor, address, contact),
            // Der Port der Adressen (P-R4) führt keine Briefanrede: Bis er sie liefert, gilt die neutrale Anrede der Sprache.
            LetterSalutation = InvoicePrintLabels.For(language).NeutralSalutation,
            RecipientEmail = FirstNonEmpty(contact?.Email, address?.Email),
            HeaderText = invoice.HeaderText,
            FooterText = invoice.FooterText,
            Lines = printLines,
            Totals = Totals(invoice, lines, foreign, uniformDiscount),
            PaymentTermText = paymentTerm,
            AdvertisementText = Advertisement(department, context.Company, language),
            PaymentSlip = isFinal ? PaymentSlip(invoice, debtor!, payment!) : null,
            Bank = bank,
        };

        var departmentId = invoice.DepartmentId == Guid.Empty ? (Guid?)null : invoice.DepartmentId;
        return new InvoicePrintSource(model, departmentId, isFinal, invoice.ResponsibleUserId, warnings);
    }

    // ---------------------------------------------------------------------------
    // Währung
    // ---------------------------------------------------------------------------

    private async Task<PrintCurrency> CurrencyAsync(
        InvoiceDocument invoice,
        InvoiceDebtorSnapshot? debtor,
        LoadContext context,
        List<string> warnings,
        CancellationToken ct)
    {
        if (debtor is not null && !string.IsNullOrWhiteSpace(debtor.CurrencyIsoCode))
        {
            return new PrintCurrency(debtor.CurrencyIsoCode.Trim().ToUpperInvariant(), debtor.IsBaseCurrency);
        }

        if (context.Currencies.TryGetValue(invoice.CurrencyId, out var known))
        {
            return known;
        }

        PrintCurrency currency;
        var rate = invoice.CurrencyId == Guid.Empty ? null : await finance.GetRateAsync(invoice.CurrencyId, invoice.InvoiceDate, ct);
        if (rate is not null && !string.IsNullOrWhiteSpace(rate.IsoCode))
        {
            currency = new PrintCurrency(rate.IsoCode.Trim().ToUpperInvariant(), rate.IsBaseCurrency);
        }
        else
        {
            var home = await finance.GetBaseCurrencyAsync(ct);
            var isBase = home is null || home.Id == invoice.CurrencyId || invoice.ExchangeRate == 1m;
            currency = new PrintCurrency(isBase ? (home?.IsoCode ?? "CHF").Trim().ToUpperInvariant() : string.Empty, isBase);
            warnings.Add("Die Währung der Rechnung ist nicht lesbar (Finanzen nicht angeschlossen oder Währung unbekannt).");
        }

        context.Currencies[invoice.CurrencyId] = currency;
        return currency;
    }

    // ---------------------------------------------------------------------------
    // Positionen und Summen
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Der Rabatt der Stufe 1 in Prozent, wenn er für alle Zeilen mit Rabatt derselbe ist (dann steht
    /// er im Summenblock und nicht bei jeder Zeile); sonst <c>null</c>.
    /// </summary>
    internal static decimal? UniformLineDiscount(InvoiceDocument invoice, IReadOnlyList<InvoiceLine> lines)
    {
        if (invoice.DiscountPercent != 0m)
        {
            return invoice.DiscountPercent;
        }

        var rates = lines.Where(line => line.Discount1Amount != 0m).Select(line => line.DiscountPercent).Distinct().ToList();
        return rates.Count == 1 ? rates[0] : null;
    }

    private static InvoicePrintLine ToPrintLine(InvoiceLine line, bool foreign, bool showLineDiscount, IReadOnlyDictionary<int, string> units)
    {
        var prefix = InvoiceBillingRules.DocumentPrefix(line.Kind);
        return new InvoicePrintLine
        {
            OrderNumber = line.OrderNumber,
            DocumentLabel = line.DocumentNumber > 0 ? prefix + line.DocumentNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            ServiceDate = line.ServiceDate,
            OrderReference = line.OrderReference,
            Quantity = line.Quantity,
            Name = line.ItemName,
            TextBlock = RichText.ToPlainText(line.TextBlock).Trim(),
            Factor = line.Factor == 0m ? 1m : line.Factor,
            UnitText = TextOf(units, line.UnitNumber),
            UnitPrice = foreign ? line.UnitPriceForeign : line.UnitPrice,
            DiscountPercent = showLineDiscount && line.Discount1Amount != 0m ? line.DiscountPercent : 0m,
            NetAmount = foreign ? line.NetAmountForeign : line.NetAmount,
            VatRatePercent = line.VatRatePercent,
            DateFrom = line.DateFrom,
            DateTo = line.DateTo,
        };
    }

    private static InvoicePrintTotals Totals(InvoiceDocument invoice, IReadOnlyList<InvoiceLine> lines, bool foreign, decimal? uniformDiscount)
    {
        var discounts = new List<InvoicePrintDiscount>();

        void Level(int level, decimal? percent, decimal amount)
        {
            if (amount != 0m)
            {
                discounts.Add(new InvoicePrintDiscount(level, percent is { } value && value != 0m ? value : null, amount));
            }
        }

        Level(1, uniformDiscount, lines.Sum(line => foreign ? line.Discount1AmountForeign : line.Discount1Amount));
        Level(2, invoice.Discount2Percent, lines.Sum(line => foreign ? line.Discount2AmountForeign : line.Discount2Amount));
        Level(3, invoice.Discount3Percent, lines.Sum(line => foreign ? line.Discount3AmountForeign : line.Discount3Amount));
        Level(4, invoice.Discount4Percent, lines.Sum(line => foreign ? line.Discount4AmountForeign : line.Discount4Amount));

        var net = foreign ? invoice.NetAmountForeign : invoice.NetAmount;
        var total = foreign ? invoice.DiscountAmountForeign : invoice.DiscountAmount;
        if (discounts.Count == 0 && total != 0m)
        {
            // Der Kopf führt einen Rabatt, die Zeilen aber keine Stufen (übernommene Rechnung): eine Zeile.
            discounts.Add(new InvoicePrintDiscount(1, uniformDiscount, total));
        }

        return new InvoicePrintTotals
        {
            NetAmount = net,
            Discounts = discounts,
            VatGroups =
            [
                .. invoice.VatTotals
                    .Select(vat => new InvoicePrintVatGroup(
                        vat.RatePercent,
                        foreign ? vat.BaseAmountForeign : vat.BaseAmount,
                        foreign ? vat.VatAmountForeign : vat.VatAmount))
                    .OrderBy(vat => vat.RatePercent ?? -1m),
            ],
            // Gerundet wird nur in der Hauswährung (R-34).
            RoundingDifference = foreign ? 0m : invoice.RoundingDifference,
            GrossAmount = foreign ? invoice.GrossAmountForeign : invoice.GrossAmount,
            AdvanceAmount = foreign ? invoice.AdvanceAmountForeign : invoice.AdvanceAmount,
            PayableAmount = foreign ? invoice.PayableAmountForeign : invoice.PayableAmount,
        };
    }

    // ---------------------------------------------------------------------------
    // Anschrift
    // ---------------------------------------------------------------------------

    /// <summary>Rechnungsadresse der Rechnung, sonst die des Kunden, sonst die Kundenadresse (R-03).</summary>
    private static Guid? AddressIdOf(InvoiceDocument invoice, Dictionary<Guid, InvoiceCustomer> customerById)
    {
        if (invoice.InvoiceAddressId is { } own && own != Guid.Empty)
        {
            return own;
        }

        return customerById.TryGetValue(invoice.CustomerId, out var customer)
            ? customer.InvoiceAddressId ?? customer.AddressId
            : null;
    }

    /// <summary>
    /// Die Zeilen der Anschrift: der freie Adresstext der Rechnung, wenn er druckbare Zeichen
    /// enthält; sonst bei einer definitiven Rechnung die Zeilen der Momentaufnahme, sonst der
    /// Adressblock der Rechnungsadresse mit der Kontaktperson unter der ersten Zeile.
    /// </summary>
    internal static IReadOnlyList<string> AddressLines(
        InvoiceDocument invoice,
        InvoiceDebtorSnapshot? debtor,
        InvoiceAddress? address,
        InvoiceAddressContact? contact)
    {
        var free = SplitLines(invoice.AddressText);
        if (free.Count > 0)
        {
            return free;
        }

        if (debtor is not null && debtor.AddressLines.Any(line => !string.IsNullOrWhiteSpace(line)))
        {
            return [.. debtor.AddressLines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim())];
        }

        if (address is null)
        {
            return [];
        }

        var lines = address.BlockLines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim()).ToList();
        var person = contact is null ? string.Empty : $"{contact.Salutation} {contact.Name}".Trim();
        if (person.Length > 0 && !lines.Contains(person, StringComparer.OrdinalIgnoreCase))
        {
            lines.Insert(Math.Min(1, lines.Count), person);
        }

        return lines;
    }

    // ---------------------------------------------------------------------------
    // Bank und Zahlteil
    // ---------------------------------------------------------------------------

    private static InvoicePrintBank? BankFromSnapshot(InvoicePaymentSnapshot payment)
    {
        if (string.IsNullOrWhiteSpace(payment.Account))
        {
            return null;
        }

        return new InvoicePrintBank(
            payment.BankName.Trim(),
            payment.Account.Trim(),
            AccountHolder(payment.CreditorName, payment.CreditorPostalCode, payment.CreditorCity),
            PaymentReference.Format(payment.Reference, payment.ReferenceType));
    }

    /// <summary>
    /// Entwurf und übernommene Rechnung: die Bank aus den heutigen Stammdaten, mit demselben Konto, das
    /// das Abschliessen wählt (<see cref="PaymentSlipData.ChooseAccount"/>: R-61, R-63 mit der QR-IBAN der
    /// Firma als Ersatz, nur in CHF); eine Referenz gibt es beim Entwurf erst mit der Nummer.
    /// </summary>
    /// <remarks>
    /// Berichtigt (zahlteil/B6): Vorher kannte der Druck den Ersatz durch die QR-IBAN der Firma nicht, und
    /// Entwurf und definitive Rechnung zeigten verschiedene Konten. Eine übernommene Rechnung trägt ihre
    /// Referenz aus dem Altsystem: Sie wird nur mit dem passenden Konto gedruckt (QR-Referenz mit QR-IBAN,
    /// Creditor Reference mit IBAN); gibt es dieses nicht, entfällt die Referenz mit einem Hinweis, denn eine
    /// QR-Referenz neben einer gewöhnlichen IBAN weist die Bank ab. Ohne verwertbare Referenz zeigt eine
    /// gebuchte Rechnung die IBAN der Bank, nie eine QR-IBAN allein.
    /// </remarks>
    private async Task<InvoicePrintBank?> BankFromMasterDataAsync(
        InvoiceDocument invoice,
        InvoiceCompanyProfile? company,
        string currencyIsoCode,
        bool foreign,
        List<string> warnings,
        CancellationToken ct)
    {
        if (invoice.BankId == Guid.Empty)
        {
            return null;
        }

        var profile = await finance.GetBankPaymentProfileAsync(invoice.BankId, ct);
        if (profile is null)
        {
            return null;
        }

        var choice = PaymentSlipData.ChooseAccount(
            invoice.Kind,
            invoice.PaymentSlipKind,
            foreign ? invoice.PayableAmountForeign : invoice.PayableAmount,
            currencyIsoCode,
            profile.QrIban,
            profile.Iban,
            profile.CurrencyIsoCode,
            company?.QrIban);
        var account = choice.Account;
        var reference = invoice.PaymentReferenceType != PaymentReferenceType.None && PaymentSlipText.Compact(invoice.PaymentReference).Length > 0
            ? invoice.PaymentReference
            : string.Empty;
        if (reference.Length > 0)
        {
            var fitting = choice.AccountFor(invoice.PaymentReferenceType);
            if (fitting.Length > 0)
            {
                account = fitting;
            }
            else
            {
                reference = string.Empty;
                warnings.Add(LegacyReferenceWarning);
                if (account.Length == 0)
                {
                    account = FirstNonEmpty(choice.Iban, choice.QrIban);
                }
            }
        }

        // Berichtigt (zahlteil/B6, Nachprüfung): Eine gebuchte Rechnung ohne verwertbare Referenz (die Übernahme
        // fand keine gültige Codierzeile) erhält keine mehr. Eine QR-IBAN ohne QR-Referenz weist die Bank ab:
        // Gedruckt wird dann die IBAN der Bank, nur ohne IBAN die QR-IBAN mit einem Hinweis. Der Entwurf zeigt
        // weiterhin das Konto des Abschliessens; seine Referenz entsteht dort mit der Nummer.
        if (!invoice.IsDraft && reference.Length == 0 && choice.QrIban.Length > 0 && account == choice.QrIban)
        {
            if (choice.Iban.Length > 0)
            {
                account = choice.Iban;
            }
            else
            {
                warnings.Add(QrIbanWithoutReferenceWarning);
            }
        }

        if (string.IsNullOrWhiteSpace(account))
        {
            return null;
        }

        return new InvoicePrintBank(
            profile.Name.Trim(),
            account,
            AccountHolder(company?.Name, company?.PostalCode, company?.City),
            PaymentReference.Format(reference, invoice.PaymentReferenceType, profile.ReferenceGroupSize));
    }

    /// <summary>
    /// Die Angaben des Zahlteils aus den Momentaufnahmen (R-61): nur bei einer Rechnung (keine
    /// Gutschrift) mit Art «QR», Konto, Zahlbetrag grösser als 0 und Währung CHF oder EUR.
    /// </summary>
    internal static InvoicePrintPaymentSlip? PaymentSlip(InvoiceDocument invoice, InvoiceDebtorSnapshot debtor, InvoicePaymentSnapshot payment)
    {
        var currency = payment.CurrencyIsoCode.Trim().ToUpperInvariant();
        if (invoice.Kind != InvoiceKind.Invoice
            || invoice.PaymentSlipKind != PaymentSlipKind.Qr
            || string.IsNullOrWhiteSpace(payment.Account)
            || payment.PayableAmount <= 0m
            || currency is not ("CHF" or "EUR"))
        {
            return null;
        }

        // Zahlungspflichtiger ist die Rechnungsadresse (Entwurf 4.11): Ihr Name ist die erste Zeile des
        // festgeschriebenen Adressblocks; der Kunde kann ein anderer sein.
        var debtorName = FirstNonEmpty(debtor.AddressLines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)), debtor.CustomerName);
        var debtorParty = SlipParty(debtorName, debtor.Street, debtor.HouseNumber, debtor.PostalCode, debtor.City, debtor.CountryIsoCode);
        if (debtorParty.Name.Length == 0)
        {
            // Ohne Namen kein Zahlungspflichtiger, auch nicht mit Adresse: QR-Code und Druckbaustein bleiben gleich (leer).
            debtorParty = new PaymentSlipParty(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        }
        var data = new PaymentSlipData(
            PaymentSlipText.Compact(payment.Account),
            SlipParty(
                payment.CreditorName,
                payment.CreditorStreet,
                payment.CreditorHouseNumber,
                payment.CreditorPostalCode,
                payment.CreditorCity,
                FirstNonEmpty(payment.CreditorCountryIsoCode, "CH")),
            debtorParty,
            // Ein Betrag für Maske, Druck und Zahlteil (R-65, F-07): der festgeschriebene Zahlbetrag.
            Math.Round(payment.PayableAmount, 2, MidpointRounding.AwayFromZero),
            currency,
            payment.ReferenceType,
            PaymentSlipText.Compact(payment.Reference),
            string.Empty);

        return new InvoicePrintPaymentSlip(
            data.Account,
            Party(data.Creditor),
            // Ohne Namen gibt es keinen Zahlungspflichtigen: Der QR-Code trägt dann sieben leere Zeilen.
            debtorParty.Name.Length > 0 ? Party(debtorParty) : null,
            data.Amount,
            data.CurrencyIsoCode,
            QrBillPayload.ReferenceTypeCode(data.ReferenceType),
            data.Reference,
            PaymentReference.Format(data.Reference, data.ReferenceType),
            data.Message,
            QrBillPayload.Build(data));
    }

    private static InvoicePrintParty Party(PaymentSlipParty party) =>
        new(party.Name, party.Street, party.HouseNumber, party.PostalCode, party.City, party.CountryIsoCode);

    /// <summary>Eine Partei des Zahlteils in der Schreibweise der Norm (Zeichenvorrat und Längen, <see cref="PaymentSlipText"/>).</summary>
    private static PaymentSlipParty SlipParty(string? name, string? street, string? houseNumber, string? postalCode, string? city, string? country) =>
        new(
            PaymentSlipText.Clean(name, PrintPaymentSlipRules.MaxNameLength),
            PaymentSlipText.Clean(street, PrintPaymentSlipRules.MaxStreetLength),
            PaymentSlipText.Clean(houseNumber, PrintPaymentSlipRules.MaxHouseNumberLength),
            PaymentSlipText.Clean(postalCode, PrintPaymentSlipRules.MaxPostalCodeLength),
            PaymentSlipText.Clean(city, PrintPaymentSlipRules.MaxCityLength),
            PaymentSlipText.Compact(country).ToUpperInvariant());

    private static string AccountHolder(string? name, string? postalCode, string? city)
    {
        var place = $"{postalCode} {city}".Trim();
        return string.Join(", ", new[] { (name ?? string.Empty).Trim(), place }.Where(part => part.Length > 0));
    }

    // ---------------------------------------------------------------------------
    // Texte
    // ---------------------------------------------------------------------------

    /// <summary>Werbetext der zweiten Seite: Bemerkung des Bereichs in der Sprache (sonst deutsch), sonst Werbetext der Firma.</summary>
    internal static string Advertisement(InvoiceDepartment? department, InvoiceCompanyProfile? company, string language)
    {
        if (department is not null)
        {
            var remark = department.Remarks.TryGetValue(language, out var own) && !RichText.IsEmpty(own)
                ? own
                : department.Remarks.TryGetValue("de", out var german) ? german : string.Empty;
            if (!RichText.IsEmpty(remark))
            {
                return RichText.Sanitize(remark);
            }
        }

        return RichText.Sanitize(company?.AdvertisementText);
    }

    private async Task<IReadOnlyDictionary<int, string>> TypeTextsAsync(LoadContext context, int groupKey, string language, CancellationToken ct)
    {
        if (!context.TypeTexts.TryGetValue((groupKey, language), out var texts))
        {
            texts = await organisation.GetTypeTextsAsync(groupKey, language, ct);
            context.TypeTexts[(groupKey, language)] = texts;
        }

        return texts;
    }

    private static string TextOf(IReadOnlyDictionary<int, string> texts, int number) =>
        texts.TryGetValue(number, out var text) ? (text ?? string.Empty).Trim() : string.Empty;

    private static IReadOnlyList<string> SplitLines(string? text) =>
        (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? string.Empty;

    private static int? Positive(int? number) => number is > 0 ? number : null;

    private static Guid[] Ids(IEnumerable<Guid?> ids) =>
        [.. ids.Where(id => id is { } value && value != Guid.Empty).Select(id => id!.Value).Distinct()];

    private sealed record PrintCurrency(string IsoCode, bool IsBase);

    private sealed record LoadContext(
        InvoiceCompanyProfile? Company,
        Dictionary<Guid, InvoiceDepartment> Departments,
        Dictionary<Guid, InvoiceUserContact> Clerks,
        Dictionary<Guid, InvoiceDossier> Dossiers,
        Dictionary<Guid, InvoiceCustomer> Customers,
        Dictionary<Guid, InvoiceAddress> Addresses)
    {
        public Dictionary<Guid, PrintCurrency> Currencies { get; } = [];

        public Dictionary<(int GroupKey, string Language), IReadOnlyDictionary<int, string>> TypeTexts { get; } = [];
    }
}
