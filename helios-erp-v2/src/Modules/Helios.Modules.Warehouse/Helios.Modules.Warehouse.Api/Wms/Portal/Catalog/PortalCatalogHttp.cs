using FluentResults;
using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>Gemeinsames der Controller der Stammdaten-Schnittstelle (Paket WP3; Entwurf «Kundenportal» 6.4, WR-P58 bis WR-P60).</summary>
public static class PortalCatalogHttp
{
    /// <summary>Anmeldeschema des Portals (V-P3, WP2).</summary>
    public const string SchemeName = PortalAuthentication.SchemeName;

    /// <summary>Anfang aller Portalrouten (WR-P59).</summary>
    public const string RoutePrefix = "api/portal/v1";

    /// <summary>
    /// Grösste Anfrage ohne Bild (WR-P60). Mit Bild gilt die Einstellung <c>MaxRequestMegabytes</c>
    /// (<see cref="PortalUploadLimitAttribute"/>), für das Bild selbst <c>MaxUploadMegabytes</c>.
    /// </summary>
    public const long MaxJsonRequestBytes = 1L * 1024 * 1024;

    /// <summary>
    /// Problem-Antwort wie <see cref="ResultProblem"/>; eine zu grosse Datei oder Anfrage ergibt 413 statt 422 (WR-P58), mit
    /// dem Titel nach der Regel: ganze Anfrage (<see cref="PortalErrors.RequestSizeRule"/>) oder einzelne Datei.
    /// </summary>
    public static ObjectResult Failure(IResultBase result, HttpContext httpContext)
    {
        var response = ResultProblem.ToObjectResult(result, httpContext);
        if (PortalCatalogResults.IsUploadTooLarge(result) && response.Value is ProblemDetails problem)
        {
            problem.Status = StatusCodes.Status413PayloadTooLarge;
            problem.Title = IsRequestTooLarge(result) ? "Die Anfrage ist zu gross." : "Die Datei ist zu gross.";
            response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        }

        return response;
    }

    private static bool IsRequestTooLarge(IResultBase result) =>
        result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule)
        && rule is string text
        && string.Equals(text, PortalErrors.RequestSizeRule, StringComparison.Ordinal);
}

/// <summary>Antwort beim Anlegen ohne eigene Einzelansicht (Gruppe, Kategorie, Hersteller, Bild).</summary>
public sealed record PortalCreated(Guid Id);
