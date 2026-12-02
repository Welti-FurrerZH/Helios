using System.Globalization;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Rental.Ledger;

/// <summary>Die Bereiche für die Projektbuchung: Leistungsart je Bereich, Spartennummern, Namen fürs Protokoll.</summary>
/// <param name="ServiceTypes">Bereich → Leistungsart (nur Bereiche mit Leistungsart, R-55).</param>
/// <param name="Departments">Alle Bereiche (auch gelöschte), für das Protokoll.</param>
/// <param name="BranchNumbers">Sparte → Nummer.</param>
internal sealed record RentProjectBookingDepartments(
    IReadOnlyDictionary<Guid, int> ServiceTypes,
    IReadOnlyDictionary<Guid, WarehouseDepartment> Departments,
    IReadOnlyDictionary<Guid, int> BranchNumbers)
{
    /// <summary>
    /// Leistungsart nach dem alten Bereichsschlüssel (Einstellung <c>ProjectBooking:ServiceTypes</c>); ein
    /// Bereich ohne alten Schlüssel oder ohne Eintrag in der Einstellung hat keine. Gelöschte Bereiche zählen
    /// mit (das Original liest den Bereich des Auftrags ohne Status).
    /// </summary>
    public static RentProjectBookingDepartments From(IEnumerable<WarehouseDepartment> departments, RentProjectBookingSettings booking)
    {
        ArgumentNullException.ThrowIfNull(departments);
        ArgumentNullException.ThrowIfNull(booking);
        var serviceTypes = new Dictionary<Guid, int>();
        var all = new Dictionary<Guid, WarehouseDepartment>();
        var branchNumbers = new Dictionary<Guid, int>();
        foreach (var department in departments)
        {
            if (!all.TryAdd(department.Id, department))
            {
                continue;
            }

            if (booking.ServiceTypeFor(department.LegacyId) is { } serviceType)
            {
                serviceTypes[department.Id] = serviceType;
            }

            foreach (var branch in department.Branches)
            {
                branchNumbers.TryAdd(branch.Id, branch.Number);
            }
        }

        return new RentProjectBookingDepartments(serviceTypes, all, branchNumbers);
    }

    /// <summary>Der Bereich in Worten fürs Protokoll (Name, Nummer, alter Schlüssel).</summary>
    public string Describe(Guid departmentId) =>
        Departments.TryGetValue(departmentId, out var department)
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"«{department.Name}» (Nr. {department.Number}, alter Schlüssel {(department.LegacyId is { } legacyId ? legacyId.ToString(CultureInfo.InvariantCulture) : "keiner")})")
            : string.Create(CultureInfo.InvariantCulture, $"{departmentId} (unbekannt)");
}

/// <summary>Was die Sätze einer Seite nachschlagen: Artikelnummern, Bereiche, Preise.</summary>
/// <param name="ItemNumbers">Artikel → Artikelnummer.</param>
/// <param name="Departments">Leistungsarten und Spartennummern.</param>
/// <param name="Rates">(Lauftag, Artikel) → Preis.</param>
internal sealed record RentProjectBookingContext(
    IReadOnlyDictionary<Guid, string> ItemNumbers,
    RentProjectBookingDepartments Departments,
    IReadOnlyDictionary<(DateOnly RunDate, Guid ItemId), RentItemRate> Rates);

/// <summary>Bildet die Sätze der Projektbuchung aus den Einträgen des Mietverlaufs (R-55).</summary>
internal static class RentProjectBookingMapping
{
    /// <summary>Höchstens so viele Ids je Aufruf eines Ports (V K-6).</summary>
    public const int MaxIdsPerCall = 200;

    /// <summary>Höchstens so viele Schlüssel nennt eine Zeile des Protokolls.</summary>
    public const int LoggedKeys = 20;

    /// <summary>Kurzname des Ports der Artikel für den Fehler «nicht verfügbar».</summary>
    public const string ItemCatalogPort = "warehouse_item_catalog";

    /// <summary>Kurzname des Ports der Namen (Bereiche, Sparten) für den Fehler «nicht verfügbar».</summary>
    public const string NamesPort = "warehouse_names";

    /// <summary>Sprache der Artikeltexte (wie das Original, Sprache 2 = Deutsch).</summary>
    public const string Language = "de";

    /// <summary>Der erste nicht angeschlossene Port, sonst <c>null</c>.</summary>
    public static string? UnavailablePort(IWarehouseItemCatalog items, IWarehouseNames names, IRentItemPricing pricing)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(pricing);
        if (!items.IsAvailable)
        {
            return ItemCatalogPort;
        }

        if (!names.IsAvailable)
        {
            return NamesPort;
        }

        return pricing.IsAvailable ? null : UnavailableRentItemPricing.PortName;
    }

    /// <summary>Lädt gebündelt, was die Sätze einer Seite brauchen (je Port höchstens 200 Artikel je Aufruf).</summary>
    public static async Task<RentProjectBookingContext> LoadContextAsync(
        IReadOnlyList<RentProjectBookingRow> rows,
        RentProjectBookingSettings booking,
        RentProjectBookingDepartments departments,
        IWarehouseItemCatalog items,
        IRentItemPricing pricing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(departments);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(pricing);
        var itemNumbers = new Dictionary<Guid, string>();
        foreach (var chunk in rows.Select(row => row.ItemId).Distinct().Chunk(MaxIdsPerCall))
        {
            foreach (var item in await items.GetManyAsync(chunk, Language, cancellationToken))
            {
                itemNumbers.TryAdd(item.Id, item.Number);
            }
        }

        // Der Ansatz gilt am Lauftag (das Original rechnet ihn bei der Übergabe am Morgen desselben Tages).
        var rates = new Dictionary<(DateOnly, Guid), RentItemRate>();
        foreach (var day in rows.GroupBy(row => row.RunDate))
        {
            foreach (var chunk in day.Select(row => row.ItemId).Distinct().Chunk(MaxIdsPerCall))
            {
                foreach (var rate in await pricing.GetRatesAsync(chunk, day.Key, booking.PriceListLegacyId, cancellationToken))
                {
                    rates.TryAdd((day.Key, rate.ItemId), rate);
                }
            }
        }

        return new RentProjectBookingContext(itemNumbers, departments, rates);
    }

    /// <summary>
    /// Ein Satz (R-55), sonst <c>null</c>: ohne Leistungsart des Bereichs oder ohne Artikelnummer entsteht
    /// kein Satz (das Protokoll nennt Bereich bzw. Artikel).
    /// </summary>
    public static RentProjectBookingDto? ToDto(RentProjectBookingRow row, RentProjectBookingContext context, RentProjectBookingSettings booking)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(booking);
        if (!context.Departments.ServiceTypes.TryGetValue(row.DepartmentId, out var serviceType)
            || !context.ItemNumbers.TryGetValue(row.ItemId, out var itemNumber)
            || string.IsNullOrWhiteSpace(itemNumber))
        {
            return null;
        }

        context.Rates.TryGetValue((row.RunDate, row.ItemId), out var rate);
        int? branchNumber = row.BranchId is { } branchId && context.Departments.BranchNumbers.TryGetValue(branchId, out var number) ? number : null;
        return new RentProjectBookingDto(
            row.ExportKey,
            RentProjectBookingRules.BookingDate(row.TaskDateFrom),
            row.Kind,
            row.DossierNumber,
            row.OrderNumber,
            itemNumber,
            RentProjectBookingRules.Quantity(row.Kind, row.Quantity, row.Balance),
            RentProjectBookingRules.Rate(row.Kind, rate?.HasPrice ?? false, rate?.UnitPrice ?? 0m, booking.DaysPerMonth),
            row.Text,
            serviceType,
            RentProjectBookingRules.CostCenter(branchNumber),
            booking.CompanyNumber,
            booking.UserAbacusNumber,
            row.CreatedAt);
    }

    /// <summary>Die ersten Schlüssel fürs Protokoll, durch Komma getrennt.</summary>
    public static string KeyList(IEnumerable<long> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var list = keys.ToList();
        var shown = string.Join(", ", list.Take(LoggedKeys).Select(key => key.ToString(CultureInfo.InvariantCulture)));
        return list.Count > LoggedKeys ? string.Create(CultureInfo.InvariantCulture, $"{shown} und {list.Count - LoggedKeys} weitere") : shown;
    }

    /// <summary>Schlüssel, die die Liste nie liefert (unbekannt, Lauf offen oder gescheitert, vor dem Stichtag).</summary>
    public static NotFoundError UnknownKeys(IReadOnlyList<long> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return new NotFoundError(
            $"Projektbuchungen mit diesen Schlüsseln gibt es nicht oder sie werden nicht bereitgestellt (Lauf offen oder gescheitert, " +
            $"Eintrag vor dem Stichtag): {KeyList(keys)}. Nichts wurde bestätigt.");
    }
}
