using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>Das Druckmodell einer Offerte mit dem, was beim Lesen fehlte.</summary>
/// <param name="Model">Das Modell.</param>
/// <param name="DepartmentId">Bereich der Offerte (Auswahl der Druckvorlagen).</param>
/// <param name="Warnings">Was nicht gelesen werden konnte; der Druck läuft trotzdem.</param>
public sealed record OfferPrintSource(OfferPrintModel Model, Guid DepartmentId, IReadOnlyList<string> Warnings);

/// <summary>Stellt das Druckmodell einer Offerte zusammen.</summary>
public interface IOfferPrintModelLoader
{
    /// <summary>
    /// Liest Offerte, Positionen, Summen und Verkehrsträger (die Kalkulation frisch gerechnet) und
    /// über die Ports Namen, Anschriften und Bezeichnungen. Prüft keine Rechte.
    /// </summary>
    /// <returns>Das Modell; <c>NotFoundError</c>, wenn es die Offerte nicht gibt.</returns>
    Task<Result<OfferPrintSource>> LoadAsync(OfferId id, CancellationToken cancellationToken);
}

/// <summary>
/// Umsetzung von <see cref="IOfferPrintModelLoader"/>. Was ein Port nicht liefert (nicht
/// angeschlossen, Fehler des Anbieters), fehlt im Druck und wird als Hinweis gemeldet; nur eine
/// fehlende Offerte verhindert den Druck.
/// </summary>
public sealed class OfferPrintModelLoader(
    IOfferRepository offers,
    IOfferPositionReader positions,
    IOfferCarrierReader carriers,
    IOfferAmountReader amounts,
    IOfferDepartmentDirectory departments,
    IOfferCurrencyRates currencies,
    IOfferAddressBook addresses,
    IOfferPeople people,
    IOfferTypeTexts typeTexts,
    PricingOptions pricingOptions) : IOfferPrintModelLoader
{
    /// <inheritdoc />
    public async Task<Result<OfferPrintSource>> LoadAsync(OfferId id, CancellationToken cancellationToken)
    {
        var offer = await offers.GetWithStagesAsync(id, cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferPrintSource>(OfferPrintErrors.OfferNotFound(id.Value));
        }

        var warnings = new OfferPrintDiagnostics();
        var language = OfferPrintFormat.Language(offer.Language);

        // Teile der eigenen Pakete (Positionen und Summen: Paket 2, Verkehrsträger: Paket 3).
        var positionList = await positions.ListAsync(id, cancellationToken);
        var vatLines = await positions.GetVatLinesAsync(id, cancellationToken);
        var amountMap = await amounts.GetAsync([id], cancellationToken);
        var carrierList = await carriers.ListAsync(id, cancellationToken);

        // Über die Ports, je Anbieter ein Aufruf (Vertrag K-2).
        var units = await TypeTextsAsync(positionList.Count > 0, OfferTypeGroups.Unit, language, warnings, cancellationToken);
        var paymentTerms = await TypeTextsAsync(offer.PaymentTermNumber != 0, OfferTypeGroups.PaymentTerm, language, warnings, cancellationToken);
        var contactTypes = await TypeTextsAsync(offer.ContactTypeNumber != 0, OfferTypeGroups.ContactType, language, warnings, cancellationToken);
        var carrierTypes = await TypeTextsAsync(carrierList.Count > 0, OfferTypeGroups.CarrierType, language, warnings, cancellationToken);
        var persons = await PeopleAsync(offer, warnings, cancellationToken);
        var recipient = await RecipientAsync(offer.AddressId, offer.ContactId, language, "Kundenadresse", warnings, cancellationToken);
        var invoiceRecipient = await RecipientAsync(offer.InvoiceAddressId, offer.InvoiceContactId, language, "Rechnungsadresse", warnings, cancellationToken);
        var countries = await CountriesAsync(offer, language, warnings, cancellationToken);
        var customerNumber = await CustomerNumberAsync(offer.CustomerId, warnings, cancellationToken);
        var (departmentName, branchName) = await DepartmentAsync(offer, warnings, cancellationToken);
        var currency = await CurrencyAsync(offer, warnings, cancellationToken);

        if (offer.AddressId is null)
        {
            warnings.AddWarning("Die Offerte hat keine Kundenadresse; der Druck erscheint ohne Anschrift.");
        }

        var offerAmounts = OfferPrintAmounts.Zero;
        if (amountMap.TryGetValue(id, out var stored))
        {
            offerAmounts = new OfferPrintAmounts(
                stored.Subtotal,
                stored.Discount,
                stored.TotalExclVat,
                stored.VatAmount,
                stored.TotalInclVat,
                stored.SubtotalForeign,
                stored.DiscountForeign,
                stored.TotalExclVatForeign);
            if (stored.IsLegacySnapshot)
            {
                warnings.AddWarning("Die Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet.");
            }
        }
        else if (positionList.Count > 0 || offer.IsFlatRate)
        {
            warnings.AddWarning("Die Summen der Offerte sind noch nicht gerechnet.");
        }

        var positionsByStage = positionList
            .GroupBy(position => position.StageId)
            .ToDictionary(group => group.Key, group => group.Select(position => ToPrint(position, units)).ToList());

        var model = new OfferPrintModel
        {
            Number = offer.Number,
            Title = offer.Title,
            OfferDate = offer.OfferDate,
            FirstContactDate = offer.FirstContactDate,
            SurveyDate = offer.IsSurveyRequired ? offer.SurveyDate : null,
            Language = language,
            DepartmentName = departmentName,
            BranchName = branchName,
            CustomerNumber = customerNumber,
            Reference = offer.Reference,
            PaymentTermText = TextOf(paymentTerms, offer.PaymentTermNumber),
            ContactTypeText = TextOf(contactTypes, offer.ContactTypeNumber),
            VolumeText = offer.VolumeText,
            ObjectText = offer.ObjectText,
            Recipient = recipient,
            InvoiceRecipient = invoiceRecipient,
            ContactDetails = new OfferPrintContactDetails(
                offer.ContactPerson1,
                offer.ContactPerson2,
                offer.ContactPhone1,
                offer.ContactPhone2,
                offer.ContactMobile,
                offer.ContactEmail),
            Clerk = PersonOf(persons, offer.ClerkUserId),
            Consultant = PersonOf(persons, offer.ConsultantUserId),
            Sales = PersonOf(persons, offer.SalesUserId),
            Currency = currency,
            Amounts = offerAmounts,
            VatLines = vatLines.Select(line => new OfferPrintVatLine("", line.RatePercent, line.BaseAmount, line.VatAmount)).ToList(),
            IsFlatRate = offer.IsFlatRate,
            DiscountPercent = offer.DiscountPercent,
            OptionStagesCountInTotal = pricingOptions.OptionStagesCountInTotal,
            Texts = new OfferPrintTexts(
                offer.IntroText,
                offer.OurServicesText,
                offer.YourServicesText,
                offer.SpecialText,
                offer.RemarksText,
                offer.ClosingText,
                offer.FreightText),
            Stages = offer.Stages.Select(stage => new OfferPrintStage
            {
                Id = stage.Id.Value,
                Number = stage.Number,
                Name = stage.Name,
                DescriptionText = stage.DescriptionText,
                DateFrom = stage.DateFrom,
                DateTo = stage.DateTo,
                DateTimeText = stage.DateTimeText,
                IsOption = stage.IsOption,
                Addresses = stage.Addresses.Select(address => new OfferPrintStageAddress
                {
                    TypeNumber = address.TypeNumber,
                    SortOrder = address.SortOrder,
                    CompanyName = address.CompanyName,
                    Name = address.Name,
                    FirstName = address.FirstName,
                    Street1 = address.Street1,
                    Street2 = address.Street2,
                    Zip = address.Zip,
                    City = address.City,
                    CountryName = address.CountryId is { } countryId && countries.TryGetValue(countryId, out var country) ? country : "",
                    Floor = address.Floor,
                    Distance = address.Distance,
                    Elevator = address.Elevator,
                    Remarks = address.Remarks,
                }).ToList(),
                Positions = positionsByStage.TryGetValue(stage.Id.Value, out var stagePositions) ? stagePositions : [],
            }).ToList(),
            Carriers = carrierList.Select(carrier => new OfferPrintCarrier
            {
                TypeText = TextOf(carrierTypes, carrier.CarrierTypeNumber),
                VolumeM3 = carrier.VolumeM3,
                WeightKg = carrier.WeightKg,
                EtsDate = carrier.EtsDate,
                EtsCity = carrier.EtsCity,
                EtaDate = carrier.EtaDate,
                EtaCity = carrier.EtaCity,
                Duration = carrier.Duration,
                CollisCount = carrier.CollisCount,
                PickupDate = carrier.PickupDate,
                DeliveryDate = carrier.DeliveryDate,
                PackingDate = carrier.PackingDate,
            }).ToList(),
        };

        return Result.Ok(new OfferPrintSource(model, offer.DepartmentId, warnings.Warnings));
    }

    private static OfferPrintPosition ToPrint(OfferPositionDto position, IReadOnlyDictionary<int, string> units) =>
        new()
        {
            Kind = position.Kind,
            SortOrder = position.SortOrder,
            ItemNumber = position.ItemNumber,
            ItemName = position.ItemName,
            UnitText = TextOf(units, position.UnitNumber),
            Period = position.Period,
            Quantity = position.Quantity,
            UnitPrice = position.UnitPrice,
            UnitPriceForeign = position.UnitPriceForeign,
            DiscountPercent = position.DiscountPercent,
            NetAmount = position.NetAmount,
            DiscountAmount = position.DiscountAmount,
            TotalAmount = position.TotalAmount,
            NetAmountForeign = position.NetAmountForeign,
            DiscountAmountForeign = position.DiscountAmountForeign,
            TotalAmountForeign = position.TotalAmountForeign,
        };

    private static string TextOf(IReadOnlyDictionary<int, string> texts, int number) =>
        number != 0 && texts.TryGetValue(number, out var text) ? text : "";

    private static OfferPrintPerson? PersonOf(IReadOnlyDictionary<Guid, OfferPersonEntry> persons, Guid? userId) =>
        userId is { } id && persons.TryGetValue(id, out var person)
            ? new OfferPrintPerson(person.DisplayName, person.FirstName, person.LastName, person.Function, person.Phone, person.Email)
            {
                Initials = person.Initials,
            }
            : null;

    private async Task<IReadOnlyDictionary<int, string>> TypeTextsAsync(
        bool needed,
        int groupKey,
        string language,
        OfferPrintDiagnostics warnings,
        CancellationToken cancellationToken)
    {
        if (!needed)
        {
            return new Dictionary<int, string>();
        }

        var result = await typeTexts.GetTextsAsync(groupKey, language, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Die Bezeichnungen des Typs {groupKey} konnten nicht gelesen werden: {Message(result)}");
            return new Dictionary<int, string>();
        }

        if (!typeTexts.IsAvailable)
        {
            warnings.AddWarning("Die Typen der Systemverwaltung sind noch nicht angeschlossen; Einheiten und Bezeichnungen fehlen.");
        }

        return result.Value;
    }

    private async Task<IReadOnlyDictionary<Guid, OfferPersonEntry>> PeopleAsync(
        Offer offer,
        OfferPrintDiagnostics warnings,
        CancellationToken cancellationToken)
    {
        var ids = new[] { offer.ClerkUserId, offer.ConsultantUserId, offer.SalesUserId }
            .Where(id => id is { } value && value != Guid.Empty)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, OfferPersonEntry>();
        }

        var result = await people.FindManyAsync(ids, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Die zuständigen Personen konnten nicht gelesen werden: {Message(result)}");
            return new Dictionary<Guid, OfferPersonEntry>();
        }

        if (!people.IsAvailable)
        {
            warnings.AddWarning("Die Benutzer sind noch nicht angeschlossen; die Namen der zuständigen Personen fehlen.");
        }
        else if (result.Value.Any(person => !person.HasContactDetails))
        {
            warnings.AddWarning(
                "Vorname, Nachname, Funktion, Telefon und E-Mail der zuständigen Personen sind noch nicht verfügbar "
                + "(Marken TelDirekt, EMail und ähnliche bleiben leer).");
        }

        var byId = new Dictionary<Guid, OfferPersonEntry>();
        foreach (var person in result.Value)
        {
            byId.TryAdd(person.UserId, person);
        }

        return byId;
    }

    private async Task<OfferPrintRecipient?> RecipientAsync(
        Guid? addressId,
        Guid? contactId,
        string language,
        string label,
        OfferPrintDiagnostics warnings,
        CancellationToken cancellationToken)
    {
        if (addressId is not { } id || id == Guid.Empty)
        {
            return null;
        }

        var result = await addresses.GetAddressAsync(id, contactId, language, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Die {label} konnte nicht gelesen werden: {Message(result)}");
            return null;
        }

        if (result.Value is not { } entry)
        {
            warnings.AddWarning("Die Adressen sind noch nicht angeschlossen; der Druck erscheint ohne Anschrift.");
            return null;
        }

        return OfferRecipientFormat.ToRecipient(entry);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> CountriesAsync(
        Offer offer,
        string language,
        OfferPrintDiagnostics warnings,
        CancellationToken cancellationToken)
    {
        var ids = offer.Stages
            .SelectMany(stage => stage.Addresses)
            .Select(address => address.CountryId)
            .OfType<Guid>()
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var result = await addresses.GetCountryNamesAsync(ids, language, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Die Länder der Etappenadressen konnten nicht gelesen werden: {Message(result)}");
            return new Dictionary<Guid, string>();
        }

        return result.Value;
    }

    private async Task<string> CustomerNumberAsync(Guid? customerId, OfferPrintDiagnostics warnings, CancellationToken cancellationToken)
    {
        if (customerId is not { } id || id == Guid.Empty)
        {
            return "";
        }

        var result = await addresses.GetCustomerNumberAsync(id, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Die Kundennummer konnte nicht gelesen werden: {Message(result)}");
            return "";
        }

        return result.Value is { } number ? number.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
    }

    private async Task<(string Department, string Branch)> DepartmentAsync(
        Offer offer,
        OfferPrintDiagnostics warnings,
        CancellationToken cancellationToken)
    {
        var result = await departments.GetAsync(offer.DepartmentId, cancellationToken);
        if (result.IsFailed)
        {
            warnings.AddWarning($"Bereich und Sparte konnten nicht gelesen werden: {Message(result)}");
            return ("", "");
        }

        var branch = offer.BranchId is { } branchId
            ? result.Value.Branches.FirstOrDefault(candidate => candidate.Id == branchId)?.Name ?? ""
            : "";
        return (result.Value.Name, branch);
    }

    private async Task<OfferPrintCurrency> CurrencyAsync(Offer offer, OfferPrintDiagnostics warnings, CancellationToken cancellationToken)
    {
        var home = await currencies.GetHomeCurrencyAsync(cancellationToken);
        var homeCode = home.IsSuccess && home.Value is { IsoCode.Length: > 0 } found
            ? found.IsoCode
            : OfferPrintCurrency.DefaultHomeCode;

        if (offer.CurrencyId is not { } currencyId || currencyId == Guid.Empty)
        {
            return OfferPrintCurrency.Home(homeCode);
        }

        var rate = await currencies.GetRateAsync(currencyId, offer.OfferDate, cancellationToken);
        if (rate.IsFailed)
        {
            warnings.AddWarning($"Die Währung der Offerte konnte nicht gelesen werden: {Message(rate)}");
            return new OfferPrintCurrency("", "", homeCode, true);
        }

        return rate.Value.IsBaseCurrency
            ? OfferPrintCurrency.Home(homeCode)
            : new OfferPrintCurrency(rate.Value.IsoCode, "", homeCode, true);
    }

    private static string Message(IResultBase result) =>
        result.Errors.Count > 0 ? result.Errors[0].Message : "unbekannter Fehler";
}
