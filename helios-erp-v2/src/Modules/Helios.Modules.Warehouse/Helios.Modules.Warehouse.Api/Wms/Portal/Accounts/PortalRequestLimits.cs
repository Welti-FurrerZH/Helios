using FluentResults;
using Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>
/// Kennzeichnet eine Portal-Aktion mit Dateien (Bild, Dokumente zum Auftrag): Die Anfrage darf so gross sein, wie die
/// Einstellung <c>MaxRequestMegabytes</c> sagt (WR-P60, Standard 25 MB). Die Grenze setzt <see cref="PortalRequestLimitFilter"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class PortalUploadLimitAttribute : Attribute
{
    /// <summary>Grösste Anfrage mit Dateien in Bytes; nie kleiner als 1 MB.</summary>
    public static long RequestBytes(PortalSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Math.Max(1, settings.MaxRequestMegabytes) * PortalCatalogLimits.BytesPerMegabyte;
    }
}

/// <summary>
/// Grösse der Portalanfragen (WR-P58, WR-P60): Aktionen mit <see cref="PortalUploadLimitAttribute"/> erhalten die Grenze aus
/// <c>MaxRequestMegabytes</c>, alle übrigen behalten die Grenze ihres <c>[RequestSizeLimit]</c> (1 MB). Eine grössere Anfrage
/// ergibt 413 im Portalformat, bevor der Körper gelesen wird; ohne Längenangabe (chunked) wird der Körper vorab gelesen,
/// damit auch dort 413 statt eines Serverfehlers folgt. Nur Routen unter <c>/api/portal</c>; registriert in
/// <see cref="PortalApiRegistration.AddWmsPortalApi"/>.
/// </summary>
public sealed class PortalRequestLimitFilter : IAsyncResourceFilter
{
    private static readonly PathString PortalApi = new("/api/portal");

    /// <inheritdoc />
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var httpContext = context.HttpContext;
        if (!httpContext.Request.Path.StartsWithSegments(PortalApi, StringComparison.OrdinalIgnoreCase))
        {
            await next();
            return;
        }

        var feature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        var limit = feature?.MaxRequestBodySize;
        if (context.ActionDescriptor.EndpointMetadata.OfType<PortalUploadLimitAttribute>().Any())
        {
            limit = PortalUploadLimitAttribute.RequestBytes(httpContext.RequestServices.GetRequiredService<PortalSettings>());
            if (feature is { IsReadOnly: false })
            {
                feature.MaxRequestBodySize = limit;
            }
        }

        if (limit is { } maximum && !await FitsAsync(httpContext, maximum))
        {
            context.Result = PortalCatalogHttp.Failure(
                Result.Fail(PortalErrors.RequestTooLarge(
                    $"Die Anfrage ist zu gross (höchstens {Math.Max(1, maximum / PortalCatalogLimits.BytesPerMegabyte)} MB).")),
                httpContext);
            return;
        }

        await next();
    }

    private static async Task<bool> FitsAsync(HttpContext httpContext, long maximum)
    {
        var request = httpContext.Request;
        if (request.ContentLength is { } length)
        {
            return length <= maximum;
        }

        if (httpContext.Features.Get<IHttpRequestBodyDetectionFeature>() is { CanHaveBody: false })
        {
            return true;
        }

        request.EnableBuffering();
        try
        {
            await request.Body.DrainAsync(maximum, httpContext.RequestAborted);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return false;
        }
        catch (InvalidDataException)
        {
            return false;
        }

        request.Body.Position = 0;
        return true;
    }
}
