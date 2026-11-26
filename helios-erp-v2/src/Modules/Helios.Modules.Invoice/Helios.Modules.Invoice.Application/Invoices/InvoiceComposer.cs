using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Was vom gespeicherten Stand in die Rechnung einfliesst.</summary>
/// <param name="InvoiceId">Die gespeicherte Rechnung; ihre eigenen Akonto-Abzüge zählen nicht als «bereits angerechnet».</param>
/// <param name="PreviousDiscountPercent">Gesamtrabatt vor der Änderung (für Vertrag RK-7); <c>null</c> = unbekannt.</param>
/// <param name="CurrencyId">Gespeicherte Währung.</param>
/// <param name="ExchangeRate">Gespeicherter Kurs; gilt ersatzweise, wenn der Kurs nicht lesbar ist.</param>
public sealed record InvoiceBaseline(Guid? InvoiceId, decimal? PreviousDiscountPercent, Guid? CurrencyId, decimal? ExchangeRate)
{
    public static InvoiceBaseline None { get; } = new(null, null, null, null);

    public static InvoiceBaseline Of(InvoiceDocument invoice) =>
        new(invoice.Id.Value, invoice.DiscountPercent, invoice.CurrencyId, invoice.ExchangeRate);
}

/// <summary>Schalter des Zusammenstellens.</summary>
/// <param name="AssignSequence">Reihenfolge nach R-90 vergeben (Speichern); sonst bleibt die Reihenfolge der Eingabe.</param>
/// <param name="ApplyCustomerDefaults">Der Kunde wurde eben gewählt: interner Kunde erhält den MwSt.-Code der Einstellung (R-44).</param>
/// <param name="InvoiceDate">Rechnungsdatum; ohne Angabe heute.</param>
/// <param name="KeepStoredExchangeRate">
/// Abschliessen: Bei unveränderter Währung gilt der gespeicherte Kurs, damit die Beträge so definitiv
/// werden, wie der Entwurf sie zeigt.
/// </param>
public sealed record InvoiceComposeOptions(
    bool AssignSequence = false,
    bool ApplyCustomerDefaults = false,
    DateOnly? InvoiceDate = null,
    bool KeepStoredExchangeRate = false);

/// <summary>Kopf, Positionen und Beträge einer Rechnung, wie der Server sie aus der Eingabe bildet (5.3, 5.4).</summary>
public sealed record ComposedInvoice(
    InvoiceHeaderData Header,
    IReadOnlyList<InvoiceLineData> Lines,
    InvoiceAmountsResult Amounts,
    IReadOnlyList<InvoiceAdvanceDeductionData> Deductions,
    IReadOnlyList<string> Warnings,
    InvoiceCustomer? Customer,
    InvoiceCurrency? BaseCurrency,
    string CurrencyIsoCode,
    bool IsForeignCurrency,
    bool RoundToFiveCentimes,
    IReadOnlyDictionary<Guid, string> AccountNames,
    IReadOnlyDictionary<Guid, InvoiceVatRate> VatCodes,
    IReadOnlyCollection<Guid> UnknownItemIds,
    IReadOnlyCollection<Guid> ForeignLeadingLineIds);

/// <summary>
/// Bildet aus der Eingabe der Maske den Kopf, die Positionen und die Beträge: Sprache, Kurs (R-45),
/// Angaben des Artikels (R-26), Konto (R-55), MwSt.-Satz am Stichtag (R-41 bis R-43), Preise in
/// beiden Währungen (R-46, R-47), Akonto (R-51, R-52) und die Rechnung über den Rechenkern (4.5).
/// Liest nur; gespeichert wird in <see cref="InvoiceDraftWriter"/>.
/// </summary>
public sealed class InvoiceComposer(
    IInvoiceCustomerDirectory customers,
    IInvoiceAddressBook addresses,
    IInvoiceItemCatalog items,
    IInvoiceFinance finance,
    IInvoiceOrderGateway orders,
    IInvoiceReadStore readStore,
    IInvoiceRepository repository,
    InvoiceSettings settings,
    IDateTimeProvider clock)
{
    public const string SwissFranc = "CHF";

    public async Task<Result<ComposedInvoice>> ComposeAsync(
        InvoiceHeaderInput header,
        IReadOnlyList<InvoiceLineInput> lines,
        IReadOnlyList<InvoiceAdvanceInput> advances,
        InvoiceBaseline baseline,
        InvoiceComposeOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(advances);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(options);

        var warnings = new List<string>();
        var today = clock.Today;

        // Kunde und Sprache (3.1: Sprache der Rechnungsadresse, sonst der Kundenadresse, sonst de).
        var customerId = InvoiceSupport.NonEmpty(header.CustomerId);
        var customer = customerId is { } wantedCustomer
            ? await customers.GetAsync(wantedCustomer, cancellationToken).ConfigureAwait(false)
            : null;
        var language = await ReadLanguageAsync(header, customer, cancellationToken).ConfigureAwait(false);

        // Währung und Kurs (R-45).
        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        var currencyId = InvoiceSupport.NonEmpty(header.CurrencyId) ?? baseCurrency?.Id ?? Guid.Empty;
        var isForeign = baseCurrency is not null && currencyId != Guid.Empty && currencyId != baseCurrency.Id;
        var roundToFive = baseCurrency is null || string.Equals(baseCurrency.IsoCode, SwissFranc, StringComparison.OrdinalIgnoreCase);
        var currencyIso = baseCurrency?.IsoCode ?? string.Empty;

        // R-76: Quelle einer Gutschrift aus einer Rechnung (Kurs, unveränderte Abschrift).
        var source = header.Kind == InvoiceKind.CreditNote && InvoiceSupport.NonEmpty(header.SourceInvoiceId) is { } sourceId
            ? await repository.GetWithLinesAsync(InvoiceDocumentId.From(sourceId), cancellationToken).ConfigureAwait(false)
            : null;
        var rate = 1m;
        if (isForeign)
        {
            (rate, currencyIso) = await ReadRateAsync(header, lines, currencyId, baseline, today, warnings, cancellationToken).ConfigureAwait(false);
            if (options.KeepStoredExchangeRate && baseline.CurrencyId == currencyId && baseline.ExchangeRate is { } storedRate and > 0m)
            {
                rate = storedRate;
            }

            // R-76: Die Gutschrift aus einer Rechnung rechnet mit deren Kurs, damit die Beträge unverändert bleiben.
            if (source is not null && source.CurrencyId == currencyId && source.ExchangeRate > 0m)
            {
                rate = source.ExchangeRate;
            }
        }

        // R-44: interner Kunde, eben gewählt.
        var headerVatCodeId = InvoiceSupport.NonEmpty(header.VatCodeId);
        Guid? forcedVatCodeId = null;
        if (options.ApplyCustomerDefaults && customer is { IsInternal: true } && InvoiceSupport.NonEmpty(settings.InternalVatCodeId) is { } internalCode)
        {
            forcedVatCodeId = internalCode;
            headerVatCodeId = internalCode;
        }

        // Artikel, Konten, Sätze: je ein Aufruf mit allen Ids (Vertrag K-2).
        var itemsById = await ReadItemsAsync(lines, language, cancellationToken).ConfigureAwait(false);
        var accountIds = InvoiceSupport.Ids(lines.Select(line =>
            InvoiceSupport.NonEmpty(line.LedgerAccountId) ?? itemsById.GetValueOrDefault(line.ItemId)?.LedgerAccountId));
        var accountsById = new Dictionary<Guid, InvoiceLedgerAccount>();
        foreach (var chunk in InvoiceSupport.Chunks(accountIds))
        {
            foreach (var account in await finance.GetLedgerAccountsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                accountsById[account.Id] = account;
            }
        }

        var periodEndDate = header.PeriodEndDate ?? today;
        var fallbackDate = header.ValueDate ?? periodEndDate;
        var ratesByDate = new Dictionary<DateOnly, IReadOnlyDictionary<Guid, InvoiceVatRate>>();
        foreach (var date in lines.Select(line => line.ServiceDate ?? fallbackDate).Append(fallbackDate).Distinct())
        {
            var vatRates = await finance.ListVatRatesAsync(date, cancellationToken).ConfigureAwait(false);
            ratesByDate[date] = vatRates.GroupBy(vat => vat.VatCodeId).ToDictionary(group => group.Key, group => group.First());
        }

        // Rabatte auf zwei Stellen, wie sie gespeichert werden (decimal(5,2) bzw. (10,2)): Gerechnet wird
        // mit dem gespeicherten Satz, damit das Abschliessen dieselben Beträge ergibt wie der Entwurf.
        var discountPercent = Percent(header.DiscountPercent);
        var discount2Percent = Percent(header.Discount2Percent);
        var discount3Percent = Percent(header.Discount3Percent);
        var discount4Percent = Percent(header.Discount4Percent);
        var clearDiscounts = baseline.PreviousDiscountPercent is { } previous && previous != 0m && discountPercent == 0m;
        var copy = CreditNoteCopy.Create(source, header.Kind, currencyId, isForeign, [discountPercent, discount2Percent, discount3Percent, discount4Percent]);
        var heldAmounts = new Dictionary<Guid, InvoiceLineAmounts>();
        var unknownItems = new HashSet<Guid>();
        var foreignLeading = new HashSet<Guid>();
        var accountNames = new Dictionary<Guid, string>();
        var vatCodes = new Dictionary<Guid, InvoiceVatRate>();
        var composed = new List<InvoiceLineData>(lines.Count);
        var withoutRate = false;

        foreach (var line in lines)
        {
            var id = line.Id is { } given && given != Guid.Empty ? InvoiceLineId.From(given) : InvoiceLineId.New();
            var item = itemsById.GetValueOrDefault(line.ItemId);
            if (item is null)
            {
                unknownItems.Add(line.ItemId);
            }

            // R-40: Code der Position; R-44: interner Kunde, eben gewählt.
            var vatCodeId = forcedVatCodeId ?? InvoiceSupport.NonEmpty(line.VatCodeId);
            var serviceDate = line.ServiceDate ?? fallbackDate;

            // R-76: Eine Abschrift, die der Benutzer nicht geändert hat, behält Art, Konto, Satz,
            // Schlüssel und Beträge ihrer Position in der Rechnung; erst eine geänderte wird neu gerechnet.
            var held = copy?.Take(line, vatCodeId, fallbackDate);

            // Angaben des Artikels: bei Positionen von Hand und ohne Auftragsposition aus dem Artikel,
            // sonst wie der Auftrag bzw. die kopierte Rechnung sie führt. Eine Zeile der Rückmeldung
            // behält «Rabattberechtigt» und «Pauschalpreis» ihres Vorschlags (InvoiceLineProposal): die
            // der Auftragsposition desselben Artikels, auch wenn eine andere Zeile sie besetzt, sonst die
            // des Artikels. Berichtigt (Nachprüfung B-rechnen): Die zweite Zeile ohne Auftragsposition
            // las sie aus dem Artikel und rechnete anders als die erste.
            var fromCatalog = item is not null
                && (line.Origin == InvoiceLineOrigin.Manual
                    || (InvoiceSupport.NonEmpty(line.OrderPositionId) is null
                        && line.Origin is not InvoiceLineOrigin.Copy and not InvoiceLineOrigin.Feedback));
            var isOverwritable = item?.IsOverwritable ?? line.IsOverwritable;
            var isDiscountAllowed = held?.IsDiscountAllowed ?? (fromCatalog ? item!.IsDiscountAllowed : line.IsDiscountAllowed);
            var isFlatPrice = held?.IsFlatPrice ?? (fromCatalog ? item!.IsFlatPrice : line.IsFlatPrice);
            var kind = held?.Kind ?? line.Kind ?? item?.Kind ?? PriceLineKind.Other;

            // R-26: Bezeichnung des Artikels in der Sprache der Rechnung; bei überschreibbarem Artikel der Text des Benutzers.
            // Die Abschrift einer Gutschrift behält den Text der Rechnung (R-76).
            var typedName = (line.ItemName ?? string.Empty).Trim();
            var keepsText = typedName.Length > 0 && (isOverwritable || line.Origin == InvoiceLineOrigin.Copy);
            var name = item is null || keepsText ? typedName : item.Name;

            // R-55, R-56: Konto der Position, sonst Inlandkonto des Artikels. R-76: Die Abschrift einer
            // Gutschrift bucht auf das Konto der Rechnung, auch wenn dessen Id fehlt (übernommene Rechnung).
            var typedAccountNumber = (line.LedgerAccountNumber ?? string.Empty).Trim();
            var keepsAccountNumber = header.Kind == InvoiceKind.CreditNote && line.Origin == InvoiceLineOrigin.Copy && typedAccountNumber.Length > 0;
            var accountId = held is not null
                ? held.LedgerAccountId
                : InvoiceSupport.NonEmpty(line.LedgerAccountId) ?? (keepsAccountNumber ? null : item?.LedgerAccountId);
            var account = accountId is { } wantedAccount ? accountsById.GetValueOrDefault(wantedAccount) : null;
            var accountNumber = held?.LedgerAccountNumber ?? account?.AccountNumber ?? (accountId is null ? typedAccountNumber : string.Empty);
            if (account is not null)
            {
                accountNames[id.Value] = account.Description;
            }

            // R-41 bis R-43: Satz am Stichtag; die unveränderte Abschrift behält Satz und Schlüssel der Rechnung (R-76).
            var vat = vatCodeId is { } code ? ratesByDate[serviceDate].GetValueOrDefault(code) : null;
            if (vat is not null)
            {
                vatCodes[vat.VatCodeId] = vat;
            }

            var vatRatePercent = held is not null ? held.VatRatePercent : vat?.RatePercent;
            var vatKey = held is { VatKey.Length: > 0 } ? held.VatKey : vat?.VatKey ?? string.Empty;
            withoutRate |= vatCodeId is not null && vatRatePercent is null;

            // R-46, R-47: Preise in beiden Währungen.
            var (unitPrice, unitPriceForeign) = held is not null ? (held.UnitPrice, held.UnitPriceForeign) : Prices(line, isForeign, rate);
            if (line.IsForeignPriceLeading && isForeign)
            {
                foreignLeading.Add(id.Value);
            }

            var data = new InvoiceLineData
            {
                Id = id,
                Sequence = composed.Count + 1,
                Origin = Origin(header.Kind, line),
                OrderId = InvoiceSupport.NonEmpty(line.OrderId),
                OrderNumber = line.OrderNumber,
                OrderReference = (line.OrderReference ?? string.Empty).Trim(),
                OrderTaskId = InvoiceSupport.NonEmpty(line.OrderTaskId),
                DocumentNumber = line.DocumentNumber,
                OrderPositionId = InvoiceSupport.NonEmpty(line.OrderPositionId),
                ItemId = line.ItemId,
                ItemNumber = item?.Number ?? (line.ItemNumber ?? string.Empty).Trim(),
                ItemName = name,
                UnitNumber = item?.UnitNumber ?? line.UnitNumber,
                IsOverwritable = isOverwritable,
                IsDiscountAllowed = isDiscountAllowed,
                IsFlatPrice = isFlatPrice,
                Kind = kind,
                TextBlock = line.TextBlock ?? string.Empty,
                LedgerAccountId = accountId,
                LedgerAccountNumber = accountNumber,
                Quantity = held?.Quantity ?? MoneyRounding.Round2(line.Quantity),
                Factor = held?.Factor ?? MoneyRounding.Round2(line.Factor),
                UnitPrice = unitPrice,
                UnitPriceForeign = unitPriceForeign,
                DiscountPercent = held?.DiscountPercent ?? Percent(line.DiscountPercent),
                VatCodeId = vatCodeId,
                VatRatePercent = vatRatePercent,
                VatKey = vatKey,
                ServiceDate = line.ServiceDate,
                DateFrom = line.DateFrom,
                DateTo = line.DateTo,
                IsFinalInvoice = line.IsFinalInvoice,
                HasReturns = line.HasReturns,
                IsAdvance = settings.IsAdvanceAccount(accountNumber),
                Periods = [.. (line.Periods ?? []).Select(ToPeriod)],
            };

            if (held is not null)
            {
                heldAmounts[id.Value] = held.ToAmounts();
            }
            else if (clearDiscounts)
            {
                // Vertrag RK-7: Gesamtrabatt von ≠ 0 auf 0 gesetzt.
                data = data with { DiscountPercent = Percent(PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(ToPriceLine(data))) };
            }

            composed.Add(data);
        }

        if (options.AssignSequence)
        {
            composed = Sequence(composed, fallbackDate);
        }

        // Akonto (R-51, R-52).
        var advance = await AdvanceAsync(header, advances, baseline, currencyId, isForeign, rate, roundToFive, cancellationToken).ConfigureAwait(false);
        if (advance.IsFailed)
        {
            return Result.Fail<ComposedInvoice>(advance.Errors);
        }

        var (advanceAmount, advanceForeign, deductions) = advance.Value;

        var headerData = new InvoiceHeaderData
        {
            Kind = header.Kind,
            DossierId = InvoiceSupport.NonEmpty(header.DossierId) ?? Guid.Empty,
            TargetDossierId = InvoiceSupport.NonEmpty(header.TargetDossierId),
            DepartmentId = InvoiceSupport.NonEmpty(header.DepartmentId) ?? Guid.Empty,
            BranchId = InvoiceSupport.NonEmpty(header.BranchId),
            ResponsibleUserId = InvoiceSupport.NonEmpty(header.ResponsibleUserId) ?? Guid.Empty,
            CustomerId = customerId ?? Guid.Empty,
            InvoiceAddressId = InvoiceSupport.NonEmpty(header.InvoiceAddressId),
            InvoiceContactId = InvoiceSupport.NonEmpty(header.InvoiceContactId),
            AddressText = header.AddressText ?? string.Empty,
            Language = language,
            InvoiceDate = options.InvoiceDate ?? today,
            ValueDate = header.ValueDate,
            PeriodEndDate = periodEndDate,
            PaymentTermNumber = header.PaymentTermNumber,
            CurrencyId = currencyId,
            ExchangeRate = rate,
            VatCodeId = headerVatCodeId ?? Guid.Empty,
            BankId = InvoiceSupport.NonEmpty(header.BankId) ?? Guid.Empty,
            // R-76: Eine Gutschrift erhält keinen Zahlteil.
            PaymentSlipKind = header.Kind == InvoiceKind.CreditNote ? PaymentSlipKind.None : header.PaymentSlipKind,
            DiscountPercent = discountPercent,
            Discount2Percent = discount2Percent,
            Discount3Percent = discount3Percent,
            Discount4Percent = discount4Percent,
            HeaderText = header.HeaderText ?? string.Empty,
            FooterText = header.FooterText ?? string.Empty,
            AdvanceAmount = advanceAmount,
            AdvanceAmountForeign = advanceForeign,
            SourceInvoiceId = InvoiceSupport.NonEmpty(header.SourceInvoiceId),
        };

        var amounts = InvoiceAmounts.Calculate(
            new InvoiceAmountsInput(
                headerData.DiscountPercent,
                headerData.Discount2Percent,
                headerData.Discount3Percent,
                headerData.Discount4Percent,
                rate,
                roundToFive,
                advanceAmount,
                advanceForeign,
                [.. composed.Select(line => line.ToAmountsLine())]),
            new PricingOptions(),
            heldAmounts);

        // R-76: Die vollständige, unveränderte Abschrift übernimmt auch Kopfsummen, MwSt.-Gruppen und Rundung der Rechnung.
        if (copy is { IsComplete: true } && heldAmounts.Count == composed.Count)
        {
            amounts = InvoiceAmounts.WithStoredTotals(amounts, copy.Source.ToStoredAmounts(), advanceAmount, advanceForeign);
        }

        if (amounts.LinesWithoutVatCode > 0)
        {
            warnings.Add(InvoiceMessages.LineWithoutVatCode);
        }

        if (withoutRate || amounts.GroupsWithoutRate > 0)
        {
            warnings.Add(InvoiceMessages.LineWithoutVatRate + " Sie werden ohne MwSt. gerechnet.");
        }

        if (unknownItems.Count > 0)
        {
            warnings.Add(InvoiceMessages.ItemUnknown);
        }

        return Result.Ok(new ComposedInvoice(
            headerData,
            composed,
            amounts,
            deductions,
            warnings,
            customer,
            baseCurrency,
            currencyIso,
            isForeign,
            roundToFive,
            accountNames,
            vatCodes,
            unknownItems,
            foreignLeading));
    }

    /// <summary>
    /// R-73, R-76: Eine Gutschrift besetzt keine Auftragsposition (ihre Positionen mit Bezug sind
    /// Abschriften, F-25); eine Rechnung besetzt jede Auftragsposition, die sie nennt.
    /// </summary>
    internal static InvoiceLineOrigin Origin(InvoiceKind kind, InvoiceLineInput line)
    {
        var hasPosition = InvoiceSupport.NonEmpty(line.OrderPositionId) is not null;
        if (kind == InvoiceKind.CreditNote)
        {
            return hasPosition ? InvoiceLineOrigin.Copy : line.Origin;
        }

        if (line.Origin == InvoiceLineOrigin.Copy)
        {
            return hasPosition ? InvoiceLineOrigin.OrderPosition : InvoiceLineOrigin.Manual;
        }

        return line.Origin;
    }

    /// <summary>Prozent auf zwei Stellen, kaufmännisch gerundet, wie <see cref="InvoiceValues.Percent"/> sie speichert.</summary>
    internal static decimal Percent(decimal value) =>
        Math.Round(value, InvoiceValues.PercentScale, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Abzug einer Akontorechnung in Fremdwährung. Trägt die Akontorechnung die Währung dieser Rechnung,
    /// gilt ihr Rest in dieser Währung: beim ganzen Rest unverändert, sonst anteilig
    /// <c>R2(Betrag / Rest × Rest_F)</c>. Sonst (Akonto in Hauswährung oder anderer Währung) <c>R2(Betrag / k)</c> (R-51).
    /// </summary>
    /// <param name="amount">Angerechneter Betrag in Hauswährung, höchstens der Rest.</param>
    /// <param name="row">Die Akontorechnung mit ihrem Rest.</param>
    /// <param name="currencyId">Währung dieser Rechnung.</param>
    /// <param name="isForeign">Diese Rechnung lautet auf eine Fremdwährung.</param>
    /// <param name="rate">Kurs dieser Rechnung.</param>
    internal static decimal AdvanceForeign(decimal amount, AdvanceInvoiceRow row, Guid currencyId, bool isForeign, decimal rate)
    {
        if (!isForeign)
        {
            return amount;
        }

        if (row.CurrencyId != currencyId || row.RemainingAmount <= 0m || row.RemainingAmountForeign <= 0m)
        {
            return CurrencyConversion.ToForeign(amount, rate);
        }

        return amount == row.RemainingAmount
            ? row.RemainingAmountForeign
            : MoneyRounding.Round2(amount / row.RemainingAmount * row.RemainingAmountForeign);
    }

    /// <summary>
    /// R-51: Akonto von Hand (ohne Akontorechnung) in Haus- und Fremdwährung. Eingabe in Fremdwährung:
    /// Sie gilt unverändert, die Hauswährung ist <see cref="InvoiceAmounts.AdvanceFromForeign"/> (Original:
    /// <c>AkontoFC_Validated</c> lässt <c>decAkontoFC</c> stehen). Eingabe in Hauswährung: Der mitgegebene
    /// Betrag in Fremdwährung bleibt, solange er diesen Betrag ergibt (gespeicherter Stand beim Rechnen
    /// und Abschliessen), sonst <c>R2(Akonto / k)</c>. Berichtigt (Nachprüfung B-rechnen): Die Eingabe in
    /// Fremdwährung wurde aus dem auf 5 Rappen gerundeten Betrag zurückgerechnet (EUR 1234.56 zu 0.93
    /// ergab EUR 1234.57).
    /// </summary>
    internal static (decimal Amount, decimal AmountForeign) TypedAdvance(InvoiceHeaderInput header, bool isForeign, decimal rate, bool roundToFive)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (!isForeign)
        {
            var home = MoneyRounding.Round2(header.AdvanceAmount);
            return (home, home);
        }

        var foreign = MoneyRounding.Round2(header.AdvanceAmountForeign);
        if (header.IsAdvanceInForeignCurrency)
        {
            return (InvoiceAmounts.AdvanceFromForeign(foreign, rate, roundToFive), foreign);
        }

        var amount = MoneyRounding.Round2(header.AdvanceAmount);
        return InvoiceAmounts.AdvanceFromForeign(foreign, rate, roundToFive) == amount
            ? (amount, foreign)
            : (amount, InvoiceAmounts.AdvanceToForeign(amount, rate));
    }

    /// <summary>R-46, R-47: Preis in Haus- und Fremdwährung; es führt das sichtbare Feld.</summary>
    internal static (decimal UnitPrice, decimal UnitPriceForeign) Prices(InvoiceLineInput line, bool isForeign, decimal rate)
    {
        var price = MoneyRounding.Round2(line.UnitPrice);
        var foreign = MoneyRounding.Round2(line.UnitPriceForeign);
        if (!isForeign)
        {
            return (price, price);
        }

        if (line.IsForeignPriceLeading)
        {
            return (CurrencyConversion.ToHome(foreign, rate), foreign);
        }

        // Trägt die Rechnung Währung und Kurs des Auftrags, passen p und pf zusammen und bleiben unverändert.
        var isConsistent = foreign != 0m && Math.Abs(CurrencyConversion.ToHome(foreign, rate) - price) <= 0.01m;
        return (price, isConsistent ? foreign : CurrencyConversion.ToForeign(price, rate));
    }

    /// <summary>R-90: nach Stichtag, Auftragsnummer, Dokumentnr., Art, Artikelnummer; von Hand erfasste am Ende ihrer Gruppe.</summary>
    internal static List<InvoiceLineData> Sequence(IReadOnlyList<InvoiceLineData> lines, DateOnly fallbackDate)
    {
        var order = PriceLineKinds.DisplayOrder;
        return
        [
            .. lines
                .Select((line, index) => (Line: line, Index: index))
                .OrderBy(entry => entry.Line.ServiceDate ?? fallbackDate)
                .ThenBy(entry => entry.Line.OrderNumber)
                .ThenBy(entry => entry.Line.DocumentNumber)
                .ThenBy(entry => entry.Line.Origin == InvoiceLineOrigin.Manual ? 1 : 0)
                .ThenBy(entry => KindOrder(order, entry.Line.Kind))
                .ThenBy(entry => entry.Line.ItemNumber, StringComparer.Ordinal)
                .ThenBy(entry => entry.Index)
                .Select((entry, index) => entry.Line with { Sequence = index + 1 }),
        ];
    }

    private static int KindOrder(IReadOnlyList<PriceLineKind> order, PriceLineKind kind)
    {
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == kind)
            {
                return index;
            }
        }

        return order.Count;
    }

    private static PriceLine ToPriceLine(InvoiceLineData line) =>
        new(
            line.Id.Value,
            line.Kind,
            false,
            line.Quantity,
            line.Factor,
            line.UnitPrice,
            line.UnitPriceForeign,
            line.DiscountPercent,
            line.IsDiscountAllowed,
            line.IsFlatPrice,
            line.VatCodeId);

    private static InvoiceLinePeriodData ToPeriod(InvoiceLinePeriodInput period) => new()
    {
        Id = period.Id is { } id && id != Guid.Empty ? InvoiceLinePeriodId.From(id) : null,
        OrderId = InvoiceSupport.NonEmpty(period.OrderId),
        ItemId = period.ItemId,
        RentAccountLineId = InvoiceSupport.NonEmpty(period.RentAccountLineId),
        Period = period.Period,
        Quantity = period.Quantity,
        DateFrom = period.DateFrom,
        DateTo = period.DateTo,
        IsFinalInvoice = period.IsFinalInvoice,
    };

    private async Task<string> ReadLanguageAsync(InvoiceHeaderInput header, InvoiceCustomer? customer, CancellationToken cancellationToken)
    {
        var addressIds = InvoiceSupport.Ids([header.InvoiceAddressId, customer?.AddressId]);
        if (addressIds.Count == 0)
        {
            return InvoiceLanguages.Default;
        }

        var found = await addresses.GetManyAsync(addressIds, cancellationToken).ConfigureAwait(false);
        var address = found.FirstOrDefault(entry => entry.Id == header.InvoiceAddressId)
            ?? found.FirstOrDefault(entry => entry.Id == customer?.AddressId);
        return InvoiceLanguages.NormalizeOrDefault(address?.Language);
    }

    /// <summary>R-45: Kurs des Auftrags, wenn die Währung von ihm stammt; sonst der Kurs am Valutadatum, sonst heute.</summary>
    private async Task<(decimal Rate, string IsoCode)> ReadRateAsync(
        InvoiceHeaderInput header,
        IReadOnlyList<InvoiceLineInput> lines,
        Guid currencyId,
        InvoiceBaseline baseline,
        DateOnly today,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var periodRate = await finance.GetRateAsync(currencyId, header.ValueDate ?? today, cancellationToken).ConfigureAwait(false);
        var isoCode = periodRate?.IsoCode ?? string.Empty;

        var orderIds = InvoiceSupport.Ids(lines.Select(line => line.OrderId));
        if (orderIds.Count > 0)
        {
            var headers = new List<InvoicingOrderHeader>();
            foreach (var chunk in InvoiceSupport.Chunks(orderIds))
            {
                headers.AddRange(await orders.GetOrderHeadersAsync(chunk, cancellationToken).ConfigureAwait(false));
            }

            var first = headers.OrderBy(order => order.Number).FirstOrDefault();
            if (first is not null && first.CurrencyId == currencyId && first.ExchangeRate > 0m)
            {
                return (first.ExchangeRate, isoCode);
            }
        }

        if (periodRate is { Rate: > 0m })
        {
            if (!periodRate.IsPeriodValid)
            {
                warnings.Add("Für die Währung gilt am Stichtag keine Kursperiode; gerechnet wird mit dem Kurs der Währung.");
            }

            return (periodRate.Rate, isoCode);
        }

        if (baseline.CurrencyId == currencyId && baseline.ExchangeRate is { } stored and > 0m)
        {
            warnings.Add("Der Kurs der Währung ist nicht lesbar; gerechnet wird mit dem gespeicherten Kurs.");
            return (stored, isoCode);
        }

        warnings.Add("Für die Währung ist kein Kurs erfasst; gerechnet wird mit Kurs 1.");
        return (1m, isoCode);
    }

    private async Task<Dictionary<Guid, InvoiceItem>> ReadItemsAsync(
        IReadOnlyList<InvoiceLineInput> lines,
        string language,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, InvoiceItem>();
        foreach (var chunk in InvoiceSupport.Chunks(lines.Select(line => line.ItemId)))
        {
            foreach (var item in await items.GetManyAsync(chunk, language, cancellationToken).ConfigureAwait(false))
            {
                result[item.Id] = item;
            }
        }

        return result;
    }

    /// <summary>
    /// R-51: «Akonto» ist eine Eingabe ≥ 0. R-52: Mit gewählten Akontorechnungen ergibt die Summe der
    /// angerechneten Beträge das Akonto; je gewählte Rechnung entsteht ein Abzug, höchstens ihr Rest.
    /// Der Abzug in Fremdwährung folgt <see cref="AdvanceForeign"/>; das Akonto in Fremdwährung ist die
    /// Summe der Abzüge in Fremdwährung.
    /// </summary>
    private async Task<Result<(decimal Amount, decimal AmountForeign, IReadOnlyList<InvoiceAdvanceDeductionData> Deductions)>> AdvanceAsync(
        InvoiceHeaderInput header,
        IReadOnlyList<InvoiceAdvanceInput> advances,
        InvoiceBaseline baseline,
        Guid currencyId,
        bool isForeign,
        decimal rate,
        bool roundToFive,
        CancellationToken cancellationToken)
    {
        if (advances.Count == 0)
        {
            var (typed, typedForeign) = TypedAdvance(header, isForeign, rate, roundToFive);
            if (typed < 0m || typedForeign < 0m)
            {
                return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.AdvanceNegative, InvoiceMessages.AdvanceNegative));
            }

            return Result.Ok<(decimal, decimal, IReadOnlyList<InvoiceAdvanceDeductionData>)>((typed, typedForeign, []));
        }

        if (InvoiceSupport.NonEmpty(header.DossierId) is not { } dossierId || InvoiceSupport.NonEmpty(header.CustomerId) is not { } customerId)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.AdvanceInvalid, InvoiceMessages.AdvanceInvalid));
        }

        var open = await readStore.ListAdvanceInvoicesAsync(dossierId, customerId, baseline.InvoiceId, cancellationToken).ConfigureAwait(false);
        var openById = open.ToDictionary(row => row.InvoiceId);
        var deductions = new List<InvoiceAdvanceDeductionData>();
        foreach (var group in advances.GroupBy(entry => entry.AdvanceInvoiceId))
        {
            var amount = MoneyRounding.Round2(group.Sum(entry => entry.Amount));
            if (amount <= 0m || !openById.TryGetValue(group.Key, out var row) || amount > row.RemainingAmount)
            {
                return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.AdvanceInvalid, InvoiceMessages.AdvanceInvalid));
            }

            deductions.Add(new InvoiceAdvanceDeductionData(group.Key, amount, AdvanceForeign(amount, row, currencyId, isForeign, rate)));
        }

        return Result.Ok<(decimal, decimal, IReadOnlyList<InvoiceAdvanceDeductionData>)>(
            (deductions.Sum(entry => entry.Amount), deductions.Sum(entry => entry.AmountForeign), deductions));
    }
}

/// <summary>
/// R-76: Abschrift einer Rechnung als Gutschrift. Eine Position, die der Benutzer nicht geändert hat,
/// findet hier ihre Position in der Rechnung und behält deren Art, Konto, Satz, Schlüssel und Beträge
/// (Original: <c>usp_INVOv2_CopyInvoice.sql</c> kopiert Konto, Satz und Beträge). Verglichen wird, was
/// die Beträge bestimmt; jede Position der Rechnung wird höchstens einmal vergeben.
/// </summary>
internal sealed class CreditNoteCopy
{
    private readonly List<InvoiceLine> _open;
    private readonly DateOnly _sourceFallbackDate;
    private readonly bool _isForeign;

    private CreditNoteCopy(InvoiceDocument source, bool isForeign)
    {
        Source = source;
        _open = [.. source.Lines];
        _sourceFallbackDate = source.ValueDate ?? source.PeriodEndDate;
        _isForeign = isForeign;
    }

    /// <summary>Die abgeschriebene Rechnung.</summary>
    public InvoiceDocument Source { get; }

    /// <summary>Jede Position der Rechnung ist unverändert vergeben.</summary>
    public bool IsComplete => _open.Count == 0 && Source.Lines.Count > 0;

    /// <summary>
    /// Nur eine Gutschrift aus einer abgeschlossenen Rechnung in deren Währung und mit deren Rabatten
    /// hält Beträge fest; ein geänderter Gesamtrabatt oder eine andere Währung ändert jede Position.
    /// </summary>
    public static CreditNoteCopy? Create(InvoiceDocument? source, InvoiceKind kind, Guid currencyId, bool isForeign, IReadOnlyList<decimal> discounts)
    {
        ArgumentNullException.ThrowIfNull(discounts);
        if (source is not { IsLocked: true } || kind != InvoiceKind.CreditNote || source.CurrencyId != currencyId)
        {
            return null;
        }

        decimal[] stored = [source.DiscountPercent, source.Discount2Percent, source.Discount3Percent, source.Discount4Percent];
        return stored.SequenceEqual(discounts) ? new CreditNoteCopy(source, isForeign) : null;
    }

    /// <summary>Die unveränderte Position der Rechnung zu dieser Abschrift; sie wird damit vergeben.</summary>
    /// <param name="line">Die Eingabe.</param>
    /// <param name="vatCodeId">Der wirksame MwSt.-Code der Eingabe.</param>
    /// <param name="fallbackDate">Stichtag ohne eigenes Datum.</param>
    public InvoiceLine? Take(InvoiceLineInput line, Guid? vatCodeId, DateOnly fallbackDate)
    {
        if (line.Origin != InvoiceLineOrigin.Copy)
        {
            return null;
        }

        var index = _open.FindIndex(sourceLine => Matches(sourceLine, line, vatCodeId, fallbackDate));
        if (index < 0)
        {
            return null;
        }

        var found = _open[index];
        _open.RemoveAt(index);
        return found;
    }

    private bool Matches(InvoiceLine sourceLine, InvoiceLineInput line, Guid? vatCodeId, DateOnly fallbackDate) =>
        sourceLine.ItemId == line.ItemId
        && line.Kind == sourceLine.Kind
        && MoneyRounding.Round2(line.Quantity) == sourceLine.Quantity
        && MoneyRounding.Round2(line.Factor) == sourceLine.Factor
        && MoneyRounding.Round2(line.UnitPrice) == sourceLine.UnitPrice
        && (!_isForeign || MoneyRounding.Round2(line.UnitPriceForeign) == sourceLine.UnitPriceForeign)
        && InvoiceComposer.Percent(line.DiscountPercent) == sourceLine.DiscountPercent
        && line.IsDiscountAllowed == sourceLine.IsDiscountAllowed
        && line.IsFlatPrice == sourceLine.IsFlatPrice
        && vatCodeId == sourceLine.VatCodeId
        && (line.ServiceDate ?? fallbackDate) == (sourceLine.ServiceDate ?? _sourceFallbackDate)
        && InvoiceSupport.NonEmpty(line.LedgerAccountId) == sourceLine.LedgerAccountId
        && (sourceLine.LedgerAccountId is not null
            || string.Equals((line.LedgerAccountNumber ?? string.Empty).Trim(), sourceLine.LedgerAccountNumber, StringComparison.Ordinal));
}
