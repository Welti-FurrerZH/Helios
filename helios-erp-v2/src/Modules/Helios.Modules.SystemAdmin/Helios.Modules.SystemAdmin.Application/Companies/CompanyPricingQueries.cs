using FluentResults;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Companies;

// ---------------------------------------------------------------------------
// Preislisten von Firma und Bereich für andere Masken (Offerte, Auftrag, Rechnung)
// ---------------------------------------------------------------------------
//
// Die Preisfindung (Modul Artikel, Abfrage FindItemPrice) nimmt die Preisliste des Belegs, sonst
// jene des Kunden, und fällt auf eine Standardpreisliste zurück. Die Standardpreisliste steht an
// Bereich und Firma; diese Abfrage liefert sie, ohne das Leserecht der Masken «Firma» und
// «Bereich» zu verlangen:
//
//   var defaults = await sender.Send(new GetCompanyPricingDefaults(departmentId), cancellationToken);
//   var price = await sender.Send(new FindItemPrice(itemId, date,
//       PriceListId: documentPriceListId ?? customer.PriceListId,
//       FallbackPriceListId: defaults.Value.FallbackPriceListId,
//       FallbackPriceListLegacyId: defaults.Value.FallbackPriceListLegacyId), cancellationToken);

/// <summary>Die Preislisten von Firma und Bereich, auf die die Preisfindung zurückfällt.</summary>
/// <remarks>
/// Jede Preisliste kommt in beiden Formen: als Id einer Preisliste der Maske «Artikelpreise» und
/// als Schlüssel des Altsystems. Der Schlüssel gilt nur, solange die Id fehlt (übernommene Daten,
/// deren Preisliste noch nicht zugeordnet ist); <c>FindItemPrice</c> nimmt beide Formen an.
/// </remarks>
/// <param name="CompanyPriceListId">Preisliste der Firma der Sitzung; <c>null</c> ohne Preisliste.</param>
/// <param name="CompanyPriceListLegacyId">Preisliste der Firma als Schlüssel des Altsystems.</param>
/// <param name="DepartmentId">Der verlangte Bereich; <c>null</c>, wenn keiner verlangt wurde oder es ihn nicht (mehr) gibt.</param>
/// <param name="DepartmentPriceListId">Preisliste des Bereichs; <c>null</c> ohne Bereich oder ohne Preisliste.</param>
/// <param name="DepartmentPriceListLegacyId">Preisliste des Bereichs als Schlüssel des Altsystems.</param>
/// <param name="FallbackPriceListId">
/// Die Standardpreisliste für diesen Bereich: die des Bereichs, wenn er eine führt, sonst die der Firma.
/// </param>
/// <param name="FallbackPriceListLegacyId">Dieselbe Standardpreisliste als Schlüssel des Altsystems.</param>
public sealed record CompanyPricingDefaultsDto(
    Guid? CompanyPriceListId,
    int? CompanyPriceListLegacyId,
    Guid? DepartmentId,
    Guid? DepartmentPriceListId,
    int? DepartmentPriceListLegacyId,
    Guid? FallbackPriceListId,
    int? FallbackPriceListLegacyId);

/// <summary>
/// Die Preislisten der Firma der Sitzung und, mit <paramref name="DepartmentId"/>, des Bereichs
/// (Altsystem: <c>udf_ITEM_GetItemPrice</c> liest die Preisliste der Firma als Standard, die
/// Artikelliste jene des Bereichs).
/// </summary>
/// <remarks>
/// <para>
/// Die Abfrage setzt nur eine Anmeldung voraus: Wer einen Beleg erfasst, braucht Preise, ohne
/// Firma und Bereiche verwalten zu dürfen. Geliefert werden allein die Preislisten.
/// </para>
/// <para>
/// Ein unbekannter oder gelöschter Bereich hat keine Preisliste; es gilt dann die der Firma, und
/// <see cref="CompanyPricingDefaultsDto.DepartmentId"/> bleibt leer.
/// </para>
/// </remarks>
/// <param name="DepartmentId">Bereich des Belegs; ohne Angabe nur die Preisliste der Firma.</param>
public sealed record GetCompanyPricingDefaults(Guid? DepartmentId = null) : IQuery<CompanyPricingDefaultsDto>;

public sealed class GetCompanyPricingDefaultsHandler(
    ICompanyRepository companies,
    IDepartmentRepository departments,
    ICurrentUser currentUser)
    : IQueryHandler<GetCompanyPricingDefaults, CompanyPricingDefaultsDto>
{
    public async Task<Result<CompanyPricingDefaultsDto>> Handle(GetCompanyPricingDefaults query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.TenantId is not { IsEmpty: false } companyId)
        {
            return Result.Fail<CompanyPricingDefaultsDto>(new UnauthorizedError());
        }

        var company = await companies.GetAsync(companyId, cancellationToken);
        if (company is null)
        {
            return Result.Fail<CompanyPricingDefaultsDto>(CompanySupport.CompanyNotFound(companyId.Value));
        }

        // Der Datenzugriff der Bereiche arbeitet in der Firma der laufenden Anfrage; ein Bereich
        // einer anderen Firma oder ein gelöschter gilt als nicht vorhanden.
        Department? department = null;
        if (query.DepartmentId is { } wanted && wanted != Guid.Empty)
        {
            department = await departments.GetByIdAsync(DepartmentId.From(wanted), cancellationToken);
        }

        var departmentHasList = department is { PriceListId: not null } or { PriceListLegacyId: not null };

        return Result.Ok(new CompanyPricingDefaultsDto(
            company.PriceListId,
            company.PriceListLegacyId,
            department?.Id.Value,
            department?.PriceListId,
            department?.PriceListLegacyId,
            departmentHasList ? department!.PriceListId : company.PriceListId,
            departmentHasList ? department!.PriceListLegacyId : company.PriceListLegacyId));
    }
}
