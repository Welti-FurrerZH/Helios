using Helios.Modules.Finance.Domain.Vat;

namespace Helios.Modules.Finance.Application.Vat;

/// <summary>Datierter Satz eines MwSt.-Codes.</summary>
/// <param name="Percentage">Steuersatz in Prozent, z. B. 8.10.</param>
public sealed record VatRateDto(
    Guid Id,
    string Label,
    string VatKey,
    decimal Percentage,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    uint Version);

/// <summary>MwSt.-Code mit seinen aktiven Sätzen.</summary>
/// <param name="VatKey">U-St.-Schlüssel des Codes für die Buchhaltung.</param>
/// <param name="CurrentPercentage">
/// Am Stichtag gültiger Satz in Prozent; <c>null</c>, wenn kein Satz den Stichtag abdeckt.
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record VatCodeDto(
    Guid Id,
    string Name,
    string VatKey,
    decimal? CurrentPercentage,
    uint Version,
    IReadOnlyList<VatRateDto> Rates);

/// <summary>
/// Ein MwSt.-Code mit dem an einem Stichtag gültigen Satz – das, was Offerte, Auftrag und
/// Rechnung brauchen (Altsystem: <c>usp_COMM_GetVATlist</c> und die Unterabfragen auf
/// <c>tblVAT</c> in den Rechnungs-Prozeduren).
/// </summary>
/// <param name="VatCodeId">Id des Codes; darauf verweisen Belege und Artikel.</param>
/// <param name="Name">Bezeichnung des Codes.</param>
/// <param name="VatKey">U-St.-Schlüssel des Codes; geht an die Buchhaltung (Abacus).</param>
/// <param name="Date">Stichtag der Abfrage.</param>
/// <param name="RateId">Id des gültigen Satzes; <c>null</c>, wenn am Stichtag keiner gilt.</param>
/// <param name="Percentage">
/// Steuersatz in Prozent; <c>null</c>, wenn am Stichtag kein Satz gilt. Das Altsystem lieferte
/// dann stillschweigend 0; der Aufrufer muss den Fall hier ausdrücklich behandeln.
/// </param>
/// <param name="RateVatKey">U-St.-Schlüssel des gültigen Satzes (für den Druck); leer, wenn keiner erfasst ist.</param>
/// <param name="ValidFrom">Erster Tag der Gültigkeit des Satzes.</param>
/// <param name="ValidTo">Letzter Tag der Gültigkeit des Satzes.</param>
public sealed record VatRateOnDateDto(
    Guid VatCodeId,
    string Name,
    string VatKey,
    DateOnly Date,
    Guid? RateId,
    decimal? Percentage,
    string RateVatKey,
    DateOnly? ValidFrom,
    DateOnly? ValidTo)
{
    /// <summary>Gibt an, ob am Stichtag ein Satz gilt.</summary>
    public bool HasRate => RateId is not null;
}

internal static class VatMapping
{
    public static VatCodeDto ToDto(this VatCode code, DateOnly rateDate) =>
        new(
            code.Id.Value,
            code.Name,
            code.VatKey,
            code.RateOn(rateDate)?.Percentage,
            code.Version,
            code.ActiveRates
                .OrderBy(rate => rate.ValidFrom)
                .ThenBy(rate => rate.ValidTo)
                .Select(rate => new VatRateDto(
                    rate.Id.Value,
                    rate.Label,
                    rate.VatKey,
                    rate.Percentage,
                    rate.ValidFrom,
                    rate.ValidTo,
                    rate.Version))
                .ToList());

    public static VatRateOnDateDto ToRateOnDate(this VatCode code, DateOnly date)
    {
        var rate = code.RateOn(date);
        return new VatRateOnDateDto(
            code.Id.Value,
            code.Name,
            code.VatKey,
            date,
            rate?.Id.Value,
            rate?.Percentage,
            rate?.VatKey ?? string.Empty,
            rate?.ValidFrom,
            rate?.ValidTo);
    }
}
