using System.Globalization;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.LegacyImport;

/// <summary>Monatsdossier des Lagerkunden (WR-55): Kunde, Bereich, Sparte, Monat und Jahr des Ausführungsdatums, Name1, Zuständige.</summary>
internal sealed record WmsMonthDossierPlan(
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    int Year,
    int Month,
    string Name1,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId);

/// <summary>
/// Was <c>wms-orders --create-missing</c> für einen WMS-Auftrag ohne ERP-Auftrag anlegt (Entwurf «WMS-Kern» 7.3, WR-56):
/// Monatsdossier, Auftrag mit Etappe 1 über <c>CreateWarehouseOrder</c> und die Verknüpfung im Dossier.
/// </summary>
/// <param name="LegacyOrderId"><c>intOrderID</c> des WMS.</param>
/// <param name="RequestId">UUID v5 aus («wms-order», Mandant, <c>intOrderID</c>); macht die Anlage wiederholbar.</param>
/// <param name="Dossier">Das Monatsdossier.</param>
/// <param name="ChecklistId">Checkliste des Lagerkunden; leer = die erste der Sparte (WR-56).</param>
/// <param name="BranchId">Sparte des Lagerkunden im ERP (für die Vorgabe der Checkliste).</param>
/// <param name="Order">Kopf und Etappe 1; ohne Adressen und Leistungspositionen.</param>
internal sealed record WmsOrderCreatePlan(
    int LegacyOrderId,
    Guid RequestId,
    WmsMonthDossierPlan Dossier,
    Guid? ChecklistId,
    Guid BranchId,
    WarehouseOrderInput Order);

/// <summary>Ergebnis der Anlage: Auftrag und Etappe 1, oder der Grund, warum nichts entstand.</summary>
internal sealed record WmsOrderCreateOutcome(Guid OrderId, Guid TaskId, bool OrderCreated, bool DossierCreated, string? Problem)
{
    public static WmsOrderCreateOutcome Failed(string problem) => new(Guid.Empty, Guid.Empty, false, false, problem);
}

/// <summary>
/// Plant die Anlage eines fehlenden ERP-Auftrags aus der WMS-Zeile, ohne Datenbank (auch im Probelauf). Übernommen wird,
/// was <c>CreateWarehouseOrder</c> annimmt: Titel, Bestelldatum, Referenz, interne Notizen und die Etappe 1 aus der ersten
/// nicht gelöschten WMS-Etappe (Datum, Kunden-Zeiten, Datum/Zeit-Text, Volumen, Anweisungen, Hilfsmaterial, Verpackung,
/// «in der Disposition zeigen»). Kunde, Bereich und Sparte kommen aus dem Monatsdossier des Lagerkunden.
/// </summary>
internal static class WmsOrderCreatePlanner
{
    /// <summary>Konfiguration der Vorlage für Name1 des Monatsdossiers (wie der Host, <c>WmsConfiguration</c>).</summary>
    public const string TemplateKey = WmsSettings.SectionName + ":" + nameof(WmsSettings.MonthDossierName);

    public const string CustomerMissing = "--create-missing: Lagerkunde ohne ERP-Kunde, Bereich oder Sparte (Monatsdossier, WR-55); nicht übernommen";

    public const string ResponsiblesMissing = "--create-missing: Lagerkunde ohne Verantwortlichen, Berater oder Verkauf (Monatsdossier, WR-55); nicht übernommen";

    public const string DateMissing = "--create-missing: weder Datum der Etappe (dtmDateFrom) noch Bestelldatum (dtmOrderDate); nicht übernommen";

    public const string StatusDiffers = "--create-missing: Status des WMS-Auftrags (intOrderStatus) nicht 15; der ERP-Auftrag beginnt mit 15 (CreateWarehouseOrder)";

    public const string TaskStatusDiffers = "--create-missing: Status der WMS-Etappe (intStatus) über 15; die ERP-Etappe beginnt mit 15 (von Hand prüfen)";

    public const string WithoutTask = "--create-missing: WMS-Auftrag ohne Etappe; ERP-Etappe 1 mit dem Bestelldatum angelegt";

    public const string DateToDropped = "--create-missing: «Datum bis» vor «Datum von»; ohne «Datum bis» angelegt";

    public const string TimesDropped = "--create-missing: Kunden-Zeiten verkehrt (bis vor von); ohne Kunden-Zeiten angelegt";

    public const string DepotTimesDropped = "--create-missing: Depot-Zeiten (dtmGrossTimeFrom/-To) nicht übernommen (CreateWarehouseOrder nimmt nur die Kunden-Zeiten)";

    public const string RemarksDropped = "--create-missing: Bemerkungen der Etappe (strRemarks) nicht übernommen (CreateWarehouseOrder nimmt sie nicht)";

    /// <summary>
    /// Die Vorlage aus der Konfiguration (<see cref="TemplateKey"/>); ohne Eintrag die Vorgabe. Eine Vorlage ohne
    /// <c>{0}</c> (Monat) und <c>{1}</c> (Jahr) bricht den Befehl ab, bevor etwas gespeichert ist.
    /// </summary>
    public static string Template(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return WmsSettings.Default.MonthDossierName;
        }

        var template = configured.Trim();
        var valid = template.Contains("{0}", StringComparison.Ordinal) && template.Contains("{1}", StringComparison.Ordinal);
        if (valid)
        {
            try
            {
                _ = string.Format(CultureInfo.InvariantCulture, template, "Januar", "2026");
            }
            catch (FormatException)
            {
                valid = false;
            }
        }

        return valid
            ? template
            : throw new InvalidDataException($"{TemplateKey} muss eine Vorlage mit {{0}} (Monat) und {{1}} (Jahr) sein.");
    }

    /// <summary>Die Etappe, die zur Etappe 1 des neuen Auftrags wird (wie <c>SyncTasks</c>: die erste nicht gelöschte).</summary>
    public static WmsTaskRow? FirstTask(IEnumerable<WmsTaskRow> tasks) =>
        tasks.Where(task => !task.IsDeleted).OrderBy(task => task.Id).FirstOrDefault();

    /// <summary>Plant die Anlage; Befunde zu Feldern landen im Lauf, ein Grund gegen die Anlage im Ergebnis.</summary>
    public static (WmsOrderCreatePlan? Plan, string? Problem) Plan(
        WmsOrderRow row,
        IReadOnlyList<WmsTaskRow> tasks,
        WmsClient client,
        string template,
        OrderImportRun run)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(run);
        if (client.CustomerId == Guid.Empty || client.DepartmentId == Guid.Empty || client.BranchId == Guid.Empty)
        {
            return (null, CustomerMissing);
        }

        if (client.ResponsibleUserId is not { } responsible || client.ConsultantUserId is not { } consultant || client.SalesUserId is not { } sales)
        {
            return (null, ResponsiblesMissing);
        }

        var task = FirstTask(tasks);
        var orderDate = OrderLegacyValues.Date(row.OrderDate);
        if ((OrderLegacyValues.Date(task?.DateFrom) ?? orderDate) is not { } dateFrom)
        {
            return (null, DateMissing);
        }

        var orderText = new OrderTextConverter(run, WmsOrderRow.IdColumn);
        if (row.Status != 0 && row.Status != OrderStatusRules.Captured)
        {
            run.Findings.Add(StatusDiffers, WmsOrderRow.IdColumn, row.Id);
        }

        var taskInput = task is null ? WithoutTaskInput(row, dateFrom, run) : TaskInput(task, dateFrom, run);
        var key = MonthDossierKey.Of(dateFrom);
        var order = new WarehouseOrderInput(
            orderText.Line(row.Title, OrderEntry.TitleMaxLength, "Titel (strOrderTitle)", row.Id, record: true),
            orderDate ?? dateFrom,
            orderText.Line(row.CustomerOrderNumber, OrderEntry.CustomerReferenceMaxLength, "Referenz (strCustomerOrderNo1)", row.Id, record: true),
            null,
            null,
            orderText.Plain(row.Notes, OrderValues.NotesMaxLength, "interne Notizen (strNotes)", row.Id, record: true),
            taskInput,
            [],
            [],
            ContactPerson: row.ContactPerson,
            ContactPhone: row.ContactPhone,
            ContactMobile: row.ContactMobile,
            ContactEmail: row.ContactEmail,
            CostCenter: row.CostCenter);
        var dossier = new WmsMonthDossierPlan(
            client.CustomerId,
            client.DepartmentId,
            client.BranchId,
            key.Year,
            key.Month,
            MonthDossierName.Format(key.Year, key.Month, WmsValues.DefaultLanguage, template),
            responsible,
            consultant,
            sales);
        return (new WmsOrderCreatePlan(row.Id, WmsImportIds.OrderRequest(run.TenantId, row.Id), dossier, client.OrderChecklistId, client.BranchId, order), null);
    }

    private static WarehouseTaskInput WithoutTaskInput(WmsOrderRow row, DateOnly date, OrderImportRun run)
    {
        run.Findings.Add(WithoutTask, WmsOrderRow.IdColumn, row.Id);
        return new WarehouseTaskInput(string.Empty, date, null, null, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, false);
    }

    private static WarehouseTaskInput TaskInput(WmsTaskRow task, DateOnly dateFrom, OrderImportRun run)
    {
        var text = new OrderTextConverter(run, WmsTaskRow.IdColumn);
        if (task.Status > OrderStatusRules.Captured)
        {
            run.Findings.Add(TaskStatusDiffers, WmsTaskRow.IdColumn, task.Id);
        }

        var dateTo = OrderLegacyValues.Date(task.DateTo);
        if (dateTo < dateFrom)
        {
            run.Findings.Add(DateToDropped, WmsTaskRow.IdColumn, task.Id);
            dateTo = null;
        }

        var timeFrom = OrderLegacyValues.Time(task.TimeFrom);
        var timeTo = OrderLegacyValues.Time(task.TimeTo);
        if (timeFrom is { } from && timeTo is { } to && to < from)
        {
            run.Findings.Add(TimesDropped, WmsTaskRow.IdColumn, task.Id);
            (timeFrom, timeTo) = (null, null);
        }

        if (OrderLegacyValues.Time(task.GrossTimeFrom) is not null || OrderLegacyValues.Time(task.GrossTimeTo) is not null)
        {
            run.Findings.Add(DepotTimesDropped, WmsTaskRow.IdColumn, task.Id);
        }

        if (!string.IsNullOrWhiteSpace(task.Remarks))
        {
            run.Findings.Add(RemarksDropped, WmsTaskRow.IdColumn, task.Id);
        }

        return new WarehouseTaskInput(
            string.Empty,
            dateFrom,
            dateTo,
            timeFrom,
            timeTo,
            text.Line(task.DateTimeText, OrderTask.DateTimeTextMaxLength, "Datum/Zeit (strDateTimeDesc)", task.Id, record: true),
            text.Plain(task.Volume, OrderTask.TextMaxLength, "Volumen (strVolume)", task.Id, record: true),
            text.Plain(task.Instructions, OrderTask.TextMaxLength, "Anweisungen (strInstruction)", task.Id, record: true),
            text.Plain(task.AuxiliaryMaterial, OrderTask.TextMaxLength, "Hilfsmaterial (strAuxMaterial)", task.Id, record: true),
            text.Plain(task.Packing, OrderTask.TextMaxLength, "Verpackung (strPacking)", task.Id, record: true),
            task.ShowInScheduling);
    }
}
