using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>
/// Angaben der Firma beim Ändern, mit der Versionsmarke des gelesenen Stands. Fehlende Texte
/// gelten als leer.
/// </summary>
public sealed record UpdateCompanyRequest
{
    public uint Version { get; init; }

    public string? Name { get; init; }

    public bool IsLoginAllowed { get; init; }

    public string? Business { get; init; }

    public Guid? CurrencyId { get; init; }

    /// <summary>Standardpreisliste: Id einer Preisliste der Maske «Artikelpreise» oder <c>null</c>.</summary>
    public Guid? PriceListId { get; init; }

    public string? VatNumber { get; init; }

    public bool IsInvoiceValueDateEditable { get; init; }

    public DateOnly? PeriodClosingDate { get; init; }

    public string? QrIban { get; init; }

    public int? PostAccountNumber { get; init; }

    public string? PostAccountDisplay { get; init; }

    public int? EsrRecordType { get; init; }

    public string? PaymentReferencePrefix { get; init; }

    public bool OmitCustomerInPaymentReference { get; init; }

    public string? AdvertisementText { get; init; }

    public string? RedPaperPrinter { get; init; }

    public string? BluePaperPrinter { get; init; }

    public string? InvoicePrinter { get; init; }

    public string? DocumentPath { get; init; }

    public string? TemplatePath { get; init; }

    public string? SavePath { get; init; }

    public string? ContactPerson { get; init; }

    public string? Street { get; init; }

    public string? HouseNumber { get; init; }

    public string? PostalCode { get; init; }

    public string? City { get; init; }

    public string? State { get; init; }

    public string? Phone { get; init; }

    public string? Phone2 { get; init; }

    public string? Mobile { get; init; }

    public string? Fax { get; init; }

    public string? Email { get; init; }

    public string? Website { get; init; }

    internal CompanyProfile ToProfile() => new()
    {
        Name = Name ?? string.Empty,
        Business = Business,
        CurrencyId = CurrencyId,
        PriceListId = PriceListId,
        VatNumber = VatNumber,
        IsInvoiceValueDateEditable = IsInvoiceValueDateEditable,
        PeriodClosingDate = PeriodClosingDate,
        QrIban = QrIban,
        PostAccountNumber = PostAccountNumber,
        PostAccountDisplay = PostAccountDisplay,
        EsrRecordType = EsrRecordType,
        PaymentReferencePrefix = PaymentReferencePrefix,
        OmitCustomerInPaymentReference = OmitCustomerInPaymentReference,
        AdvertisementText = AdvertisementText,
        RedPaperPrinter = RedPaperPrinter,
        BluePaperPrinter = BluePaperPrinter,
        InvoicePrinter = InvoicePrinter,
        DocumentPath = DocumentPath,
        TemplatePath = TemplatePath,
        SavePath = SavePath,
        ContactPerson = ContactPerson,
        Street = Street,
        HouseNumber = HouseNumber,
        PostalCode = PostalCode,
        City = City,
        State = State,
        Phone = Phone,
        Phone2 = Phone2,
        Mobile = Mobile,
        Fax = Fax,
        Email = Email,
        Website = Website,
    };
}

/// <summary>
/// Maske «Firma»: die Firma des angemeldeten Benutzers. Die Firma ist der Mandant; es gibt hier
/// deshalb weder eine Liste aller Firmen noch Anlegen oder Löschen, und die Adresse trägt keine
/// Id – sie ergibt sich aus der Anmeldung.
/// </summary>
[Route("api/v1/system/company")]
public sealed class CompaniesController(ISender sender) : ApiController(sender)
{
    /// <summary>Die eigene Firma.</summary>
    [HttpGet(Name = "Companies.GetOwn")]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCompany(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Die Preislisten, auf die die Preisfindung zurückfällt, wenn weder Beleg noch Kunde eine
    /// nennen: die der eigenen Firma und, mit <paramref name="departmentId"/>, die des Bereichs.
    /// Verlangt nur eine Anmeldung, nicht das Leserecht der Maske «Firma».
    /// </summary>
    /// <param name="departmentId">Bereich des Belegs; ohne Angabe nur die Preisliste der Firma.</param>
    [HttpGet("pricing-defaults")]
    [ProducesResponseType<CompanyPricingDefaultsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PricingDefaults([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCompanyPricingDefaults(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ändert die eigene Firma und liefert sie im Stand nach dem Speichern zurück. Eine Änderung
    /// von «Anmeldung erlaubt» verlangt das Kennzeichen «Administrator».
    /// </summary>
    [HttpPut]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update([FromBody] UpdateCompanyRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateCompany(body.Version, body.IsLoginAllowed, body.ToProfile()),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetCompany(), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
