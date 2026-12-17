using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Spreadsheets;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Reports;

// Abfragen der Listen (Entwurf 5.9, 8.4): Definitionen, eine Seite, Excel. Recht warehouse.wms.reports.view (WR-M97);
// der Lagerkunde muss im Sichtbereich liegen (WR-M99 über IWmsClientDirectory).

/// <summary>Liefert die Definitionen der 16 Auswertungen.</summary>
public sealed class ListWmsReportsHandler(ICurrentUser currentUser) : IQueryHandler<ListWmsReports, IReadOnlyList<WmsReportDefinitionDto>>
{
    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WmsReportDefinitionDto>>> Handle(ListWmsReports request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsReportPermissions.View);
        return Task.FromResult(permission.IsFailed
            ? permission.ToResult<IReadOnlyList<WmsReportDefinitionDto>>()
            : Result.Ok(WmsReportCatalog.All));
    }
}

/// <summary>
/// Lagerkunden der Filterzeile mit dem Recht der Listen allein (WR-M97); ohne diese Abfrage bräuchte die Maske das
/// Leserecht der Maske «Lagerkunde». Sichtbereich wie die Seite und der Export (<see cref="WmsReportAccess"/>).
/// </summary>
public sealed class ListWmsReportClientsHandler(IWmsReportClients source, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListWmsReportClients, IReadOnlyList<WmsReportClientOptionDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsReportClientOptionDto>>> Handle(ListWmsReportClients request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsReportPermissions.View);
        if (permission.IsFailed)
        {
            return permission.ToResult<IReadOnlyList<WmsReportClientOptionDto>>();
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        var rows = await source.ListAsync(visible, ListWmsReportClients.MaxClients, cancellationToken).ConfigureAwait(false);
        return Result.Ok(rows);
    }
}

/// <summary>Prüft die Form der Seitenabfrage.</summary>
public sealed class GetWmsReportValidator : AbstractValidator<GetWmsReport>
{
    /// <summary>Regeln.</summary>
    public GetWmsReportValidator()
    {
        RuleFor(query => query.Filter).NotNull();
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(0, WmsReportSettings.MaxPageSize);
    }
}

/// <summary>Prüft die Form des Exports.</summary>
public sealed class ExportWmsReportValidator : AbstractValidator<ExportWmsReport>
{
    /// <summary>Regeln.</summary>
    public ExportWmsReportValidator() => RuleFor(query => query.Filter).NotNull();
}

/// <summary>Eine Seite einer Auswertung (auf dem Server geblättert).</summary>
public sealed class GetWmsReportHandler(
    IEnumerable<IWmsReport> reports,
    IWmsClientDirectory clients,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    WmsReportSettings settings)
    : IQueryHandler<GetWmsReport, WmsReportPageDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsReportPageDto>> Handle(GetWmsReport request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = await WmsReportAccess.PrepareAsync(reports, clients, currentUser, clock, request.Kind, request.Filter, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailed)
        {
            return prepared.ToResult<WmsReportPageDto>();
        }

        var (report, filter, _) = prepared.Value;
        var pageSize = request.PageSize > 0 ? request.PageSize : Math.Clamp(settings.PageSize, 1, WmsReportSettings.MaxPageSize);
        var skip = (int)Math.Min(int.MaxValue, (long)(request.Page - 1) * pageSize);
        var data = await report.RunAsync(filter, skip, pageSize, cancellationToken).ConfigureAwait(false);
        return data.IsFailed
            ? data.ToResult<WmsReportPageDto>()
            : Result.Ok(new WmsReportPageDto(request.Kind, data.Value.Columns, data.Value.Rows, data.Value.TotalCount, data.Value.Totals, data.Value.Notes));
    }
}

/// <summary>
/// Die ganze Auswertung als Excel (WR-M80): Blatt «Daten» mit Kopfzeilen (Titel, Lagerkunde, Filter, «Stand»), danach
/// die Tabelle mit Zahlen als Zahl und Datum als Datum, darunter die Summen; mehr als
/// <see cref="WmsReportSettings.MaxExportRows"/> Zeilen → «Bitte Filter einschränken». Die Auswertung läuft mit der
/// langen Frist des Exports (<see cref="WmsReportTimeouts.Export"/>, Abgleich N K8).
/// </summary>
public sealed class ExportWmsReportHandler(
    IEnumerable<IWmsReport> reports,
    IWmsClientDirectory clients,
    ICurrentUser currentUser,
    ISpreadsheetWriter writer,
    IDateTimeProvider clock,
    WmsReportSettings settings,
    IWmsReportCommandTimeout commandTimeout)
    : IQueryHandler<ExportWmsReport, WmsReportFile>
{
    /// <summary>Name des Blatts.</summary>
    public const string SheetName = "Daten";

    /// <summary>Text der ersten Zelle der Summenzeile.</summary>
    public const string TotalLabel = "Total";

    /// <inheritdoc />
    public async Task<Result<WmsReportFile>> Handle(ExportWmsReport request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = await WmsReportAccess.PrepareAsync(reports, clients, currentUser, clock, request.Kind, request.Filter, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailed)
        {
            return prepared.ToResult<WmsReportFile>();
        }

        var (report, filter, client) = prepared.Value;
        var maxRows = Math.Clamp(settings.MaxExportRows, 1, WmsReportSettings.MaxExportRowsLimit);
        Result<WmsReportData> data;
        using (commandTimeout.Extend(WmsReportTimeouts.Export(settings)))
        {
            data = await report.RunAsync(filter, 0, maxRows, cancellationToken).ConfigureAwait(false);
        }

        if (data.IsFailed)
        {
            return data.ToResult<WmsReportFile>();
        }

        if (data.Value.TotalCount > maxRows || data.Value.Rows.Count < data.Value.TotalCount)
        {
            return Result.Fail<WmsReportFile>(WmsReportRules.TooManyRows(maxRows));
        }

        var now = clock.NowInSwitzerland;
        var definition = report.Definition;
        var sheet = BuildSheet(definition, filter, client, data.Value, now);
        var content = writer.Write([sheet]);
        var fileName = WmsReportRules.FileName(definition, client?.Number, DateOnly.FromDateTime(now.DateTime));
        return Result.Ok(new WmsReportFile(content, fileName, data.Value.Rows.Count));
    }

    /// <summary>Das Blatt «Daten» (eigene Methode für die Tests).</summary>
    internal static SpreadsheetSheet BuildSheet(
        WmsReportDefinitionDto definition,
        WmsReportFilter filter,
        WmsClientInfo? client,
        WmsReportData data,
        DateTimeOffset now)
    {
        var titles = new List<string>
        {
            definition.Title,
            client is null ? "Lagerkunde: alle" : string.Create(CultureInfo.InvariantCulture, $"Lagerkunde: {client.Number} {client.Name}").TrimEnd(),
            WmsReportRules.FilterText(filter),
            "Stand " + now.ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("de-CH")),
        };
        titles.AddRange(data.Notes);

        var columns = data.Columns.Select(column => new SpreadsheetColumn(column.Header, (SpreadsheetValueKind)(int)column.Kind, column.WidthChars)).ToList();
        var rows = new List<IReadOnlyList<object?>>(data.Rows.Count + 1);
        rows.AddRange(data.Rows);
        if (data.Totals is { } totals)
        {
            var total = totals.ToArray();
            if (total.Length > 0 && total[0] is null)
            {
                total[0] = TotalLabel;
            }

            rows.Add(total);
        }

        return new SpreadsheetSheet(SheetName, titles, columns, rows);
    }
}

/// <summary>Gemeinsame Prüfung der Abfragen: Recht, Auswertung, Filter, Sichtbereich des Lagerkunden.</summary>
internal static class WmsReportAccess
{
    public static async Task<Result<(IWmsReport Report, WmsReportFilter Filter, WmsClientInfo? Client)>> PrepareAsync(
        IEnumerable<IWmsReport> reports,
        IWmsClientDirectory clients,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        WmsReportKind kind,
        WmsReportFilter? filter,
        CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsReportPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var report = reports.FirstOrDefault(candidate => candidate.Kind == kind);
        if (report is null || WmsReportCatalog.Find(kind) is null)
        {
            return Result.Fail(WarehouseErrors.Rule(WmsReportRuleNames.UnknownKind, "Diese Auswertung gibt es nicht."));
        }

        var today = DateOnly.FromDateTime(clock.NowInSwitzerland.DateTime);
        var valid = WmsReportRules.ValidateFilter(report.Definition, filter, today);
        if (valid.IsFailed)
        {
            return valid.ToResult();
        }

        WmsClientInfo? client = null;
        if (valid.Value.ClientId is { } clientId)
        {
            var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
            client = await clients.GetAsync(clientId, cancellationToken).ConfigureAwait(false);
            if (client is null || client.IsDeleted || (visible is not null && !visible.Contains(clientId)))
            {
                return Result.Fail(WmsErrors.ClientNotFound(clientId));
            }
        }

        return Result.Ok((report, valid.Value, client));
    }
}
