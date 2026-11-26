using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Application.Companies;

/// <summary>
/// Die Firma des angemeldeten Benutzers, wie die Maske «Firma» sie zeigt. Texte sind nie
/// <c>null</c>; leer bedeutet «nicht erfasst». Fremde Texte dürfen nie als HTML ausgegeben werden.
/// </summary>
public sealed record CompanyDto
{
    public required Guid Id { get; init; }

    /// <summary>Versionsmarke für die Erkennung gleichzeitiger Änderungen.</summary>
    public required uint Version { get; init; }

    public required string Name { get; init; }

    /// <summary>Ohne diese Markierung kann sich in der Firma niemand anmelden.</summary>
    public required bool IsLoginAllowed { get; init; }

    public required string Business { get; init; }

    /// <summary>Hauswährung: Id einer Währung der Finanz-Stammdaten oder <c>null</c>.</summary>
    public required Guid? CurrencyId { get; init; }

    /// <summary>Standardpreisliste: Id einer Preisliste der Maske «Artikelpreise» oder <c>null</c>.</summary>
    public required Guid? PriceListId { get; init; }

    /// <summary>
    /// Preisliste als Schlüssel des Altsystems; nur zum Lesen. Solange <see cref="PriceListId"/>
    /// fehlt, zeigt die Maske damit, welche Preisliste das Altsystem führte. <c>null</c>, sobald
    /// ein Benutzer die Preisliste geändert hat.
    /// </summary>
    public required int? PriceListLegacyId { get; init; }

    public required string VatNumber { get; init; }

    public required bool IsInvoiceValueDateEditable { get; init; }

    public required DateOnly? PeriodClosingDate { get; init; }

    /// <summary>QR-IBAN ohne Leerzeichen.</summary>
    public required string QrIban { get; init; }

    public required int? PostAccountNumber { get; init; }

    public required string PostAccountDisplay { get; init; }

    public required int? EsrRecordType { get; init; }

    public required string PaymentReferencePrefix { get; init; }

    public required bool OmitCustomerInPaymentReference { get; init; }

    /// <summary>Reiner Text; Zeilenumbrüche sind <c>\n</c>.</summary>
    public required string AdvertisementText { get; init; }

    public required string RedPaperPrinter { get; init; }

    public required string BluePaperPrinter { get; init; }

    public required string InvoicePrinter { get; init; }

    public required string DocumentPath { get; init; }

    public required string TemplatePath { get; init; }

    public required string SavePath { get; init; }

    public required string ContactPerson { get; init; }

    public required string Street { get; init; }

    public required string HouseNumber { get; init; }

    public required string PostalCode { get; init; }

    public required string City { get; init; }

    public required string State { get; init; }

    public required string Phone { get; init; }

    public required string Phone2 { get; init; }

    public required string Mobile { get; init; }

    public required string Fax { get; init; }

    public required string Email { get; init; }

    public required string Website { get; init; }
}

internal static class CompanyMapping
{
    public static CompanyDto ToDto(this Company company) => new()
    {
        Id = company.Id.Value,
        Version = company.Version,
        Name = company.Name,
        IsLoginAllowed = company.IsLoginAllowed,
        Business = company.Business,
        CurrencyId = company.CurrencyId,
        PriceListId = company.PriceListId,
        PriceListLegacyId = company.PriceListLegacyId,
        VatNumber = company.VatNumber,
        IsInvoiceValueDateEditable = company.IsInvoiceValueDateEditable,
        PeriodClosingDate = company.PeriodClosingDate,
        QrIban = company.QrIban,
        PostAccountNumber = company.PostAccountNumber,
        PostAccountDisplay = company.PostAccountDisplay,
        EsrRecordType = company.EsrRecordType,
        PaymentReferencePrefix = company.PaymentReferencePrefix,
        OmitCustomerInPaymentReference = company.OmitCustomerInPaymentReference,
        AdvertisementText = company.AdvertisementText,
        RedPaperPrinter = company.RedPaperPrinter,
        BluePaperPrinter = company.BluePaperPrinter,
        InvoicePrinter = company.InvoicePrinter,
        DocumentPath = company.DocumentPath,
        TemplatePath = company.TemplatePath,
        SavePath = company.SavePath,
        ContactPerson = company.ContactPerson,
        Street = company.Street,
        HouseNumber = company.HouseNumber,
        PostalCode = company.PostalCode,
        City = company.City,
        State = company.State,
        Phone = company.Phone,
        Phone2 = company.Phone2,
        Mobile = company.Mobile,
        Fax = company.Fax,
        Email = company.Email,
        Website = company.Website,
    };
}
