using FluentResults;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Vat;

// ---------------------------------------------------------------------------
// Abfragen der Maske «MwSt.» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle MwSt.-Codes des Mandanten mit ihren aktiven Sätzen, sortiert nach Bezeichnung
/// (Altsystem: <c>usp_COMM_GetVAT</c>).
/// </summary>
/// <param name="RateDate">Stichtag für <see cref="VatCodeDto.CurrentPercentage"/>; ohne Angabe heute.</param>
public sealed record ListVatCodes(DateOnly? RateDate = null) : IQuery<IReadOnlyList<VatCodeDto>>;

public sealed class ListVatCodesHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListVatCodes, IReadOnlyList<VatCodeDto>>
{
    public async Task<Result<IReadOnlyList<VatCodeDto>>> Handle(ListVatCodes query, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rateDate = query.RateDate ?? clock.Today;
        var codes = await repository.ListAsync(cancellationToken);

        IReadOnlyList<VatCodeDto> result = codes
            .OrderBy(code => code.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(code => code.VatKey, StringComparer.Ordinal)
            .ThenBy(code => code.Id.Value)
            .Select(code => code.ToDto(rateDate))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein MwSt.-Code mit seinen aktiven Sätzen.</summary>
public sealed record GetVatCode(Guid Id, DateOnly? RateDate = null) : IQuery<VatCodeDto>;

public sealed class GetVatCodeHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetVatCode, VatCodeDto>
{
    public async Task<Result<VatCodeDto>> Handle(GetVatCode query, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(query.Id), cancellationToken);
        return code is null
            ? Result.Fail<VatCodeDto>(VatSupport.VatCodeNotFound(query.Id))
            : Result.Ok(code.ToDto(query.RateDate ?? clock.Today));
    }
}

// ---------------------------------------------------------------------------
// Gemeinsame Leseabfragen für andere Module (Offerte, Auftrag, Rechnung, Artikel)
//
// Sie liefern «den» Satz eines Codes an einem Stichtag. Sie verlangen nur eine
// Anmeldung, nicht das Leserecht der Maske «MwSt.»: Wer eine Rechnung erfasst,
// braucht den Satz, ohne die Stammdaten pflegen zu dürfen. Der aufrufende
// Anwendungsfall prüft seine eigene Berechtigung.
// ---------------------------------------------------------------------------

/// <summary>
/// Der am Stichtag gültige Satz eines MwSt.-Codes. Gibt es den Code nicht (oder ist er
/// gelöscht), ist das Ergebnis «nicht gefunden». Gilt am Stichtag kein Satz, ist das Ergebnis
/// erfolgreich mit <see cref="VatRateOnDateDto.HasRate"/> = <c>false</c>.
/// </summary>
/// <param name="VatCodeId">Id des MwSt.-Codes.</param>
/// <param name="Date">Stichtag (nur das Datum zählt); ohne Angabe heute.</param>
public sealed record GetVatRateOn(Guid VatCodeId, DateOnly? Date = null) : IQuery<VatRateOnDateDto>;

public sealed class GetVatRateOnHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetVatRateOn, VatRateOnDateDto>
{
    public async Task<Result<VatRateOnDateDto>> Handle(GetVatRateOn query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<VatRateOnDateDto>(new UnauthorizedError());
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(query.VatCodeId), cancellationToken);
        return code is null
            ? Result.Fail<VatRateOnDateDto>(VatSupport.VatCodeNotFound(query.VatCodeId))
            : Result.Ok(code.ToRateOnDate(query.Date ?? clock.Today));
    }
}

/// <summary>
/// Alle MwSt.-Codes des Mandanten mit dem je am Stichtag gültigen Satz, sortiert nach
/// Bezeichnung – die Auswahlliste «MwSt.» der Belege (Altsystem: <c>usp_COMM_GetVATlist</c>).
/// </summary>
/// <param name="Date">Stichtag; ohne Angabe heute.</param>
/// <param name="OnlyWithRate">Nur Codes liefern, für die am Stichtag ein Satz gilt.</param>
public sealed record ListVatRatesOn(DateOnly? Date = null, bool OnlyWithRate = false)
    : IQuery<IReadOnlyList<VatRateOnDateDto>>;

public sealed class ListVatRatesOnHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListVatRatesOn, IReadOnlyList<VatRateOnDateDto>>
{
    public async Task<Result<IReadOnlyList<VatRateOnDateDto>>> Handle(ListVatRatesOn query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<VatRateOnDateDto>>(new UnauthorizedError());
        }

        var date = query.Date ?? clock.Today;
        var codes = await repository.ListAsync(cancellationToken);

        IReadOnlyList<VatRateOnDateDto> result = codes
            .OrderBy(code => code.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(code => code.VatKey, StringComparer.Ordinal)
            .ThenBy(code => code.Id.Value)
            .Select(code => code.ToRateOnDate(date))
            .Where(entry => entry.HasRate || !query.OnlyWithRate)
            .ToList();

        return Result.Ok(result);
    }
}
