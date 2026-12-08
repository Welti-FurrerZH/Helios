using System.Data.Common;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

// Nachschlagetabellen der Übernahme der Rechnung (Paket R8; Entwurf Rechnung 7.4): die Datensätze
// der anderen Module nach ihrem Schlüssel des Altsystems, auch gelöschte (ein Verweis darauf geht so
// nicht verloren). Nur lesend. Auftragspositionen (rund 1.25 Mio.) werden je Block nachgeschlagen
// (OrderReportLookups.PositionsAsync), alles andere liegt als Ganzes im Speicher.

/// <summary>Ein übernommener Kunde: Id, Kundennummer (Debitorennummer) und seine Adresse.</summary>
internal sealed record InvoiceCustomerTarget(Guid Id, int Number, Guid? AddressId);

/// <summary>Ein übernommener Auftrag: Id, Nummer und Kundenreferenz (Kopie auf die Position).</summary>
internal sealed record InvoiceOrderTarget(Guid Id, int Number, string Reference);

/// <summary>Ein Satz eines MwSt.-Codes mit seiner Gültigkeit.</summary>
internal readonly record struct InvoiceVatRatePeriod(DateOnly ValidFrom, DateOnly ValidTo, decimal Percentage);

/// <summary>Ein übernommener MwSt.-Code: Id, heutiger Schlüssel und die Sätze mit ihrer Gültigkeit.</summary>
internal sealed record InvoiceVatTarget(Guid Id, string VatKey, IReadOnlyList<InvoiceVatRatePeriod> Rates)
{
    /// <summary>Der Satz am Stichtag; <c>null</c> ohne Satz.</summary>
    public decimal? RateOn(DateOnly date)
    {
        foreach (var rate in Rates)
        {
            if (date >= rate.ValidFrom && date <= rate.ValidTo)
            {
                return rate.Percentage;
            }
        }

        return null;
    }
}

/// <summary>Momentaufnahme eines Artikels aus dem heutigen Artikelstamm (Entwurf 7.4).</summary>
internal sealed record InvoiceItemTarget(
    Guid Id,
    string Number,
    string Name,
    string NameFr,
    string NameIt,
    string NameEn,
    int UnitNumber,
    PriceLineKind Kind,
    bool IsOverwritable,
    bool IsDiscountAllowed,
    bool IsFlatPrice)
{
    /// <summary>Bezeichnung in der Sprache der Rechnung, ersatzweise Deutsch.</summary>
    public string NameIn(string language)
    {
        var translated = language switch
        {
            "fr" => NameFr,
            "it" => NameIt,
            "en" => NameEn,
            _ => Name,
        };
        return string.IsNullOrWhiteSpace(translated) ? Name : translated;
    }
}

/// <summary>Alles, was die Übernahme der Rechnung aus den anderen Modulen nachschlägt.</summary>
internal sealed class InvoiceImportTargets
{
    private static readonly IReadOnlyDictionary<int, Guid> _none = new Dictionary<int, Guid>();

    /// <summary>Dossiers nach <c>intProjectID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Dossiers { get; init; } = _none;

    /// <summary>Benutzer nach <c>intUserID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Users { get; init; } = _none;

    /// <summary>Kunden nach <c>intCustomerID</c>.</summary>
    public IReadOnlyDictionary<int, InvoiceCustomerTarget> Customers { get; init; } = new Dictionary<int, InvoiceCustomerTarget>();

    /// <summary>Adressen nach <c>intAddrID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Addresses { get; init; } = _none;

    /// <summary>Sprache je Adresse (Id der Adresse im neuen System).</summary>
    public IReadOnlyDictionary<Guid, string> AddressLanguages { get; init; } = new Dictionary<Guid, string>();

    /// <summary>Kontakte nach <c>intAddrDID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Contacts { get; init; } = _none;

    /// <summary>Währungen nach <c>intCurrencyID</c> (Währung oder Kursperiode).</summary>
    public IReadOnlyDictionary<int, Guid> Currencies { get; init; } = _none;

    /// <summary>Die Hauswährung ist CHF: Summen werden auf 5 Rappen gerundet (nur für den Vergleich mit der Neuberechnung).</summary>
    public bool RoundTotalsToFiveCentimes { get; init; }

    /// <summary>MwSt.-Codes nach <c>intVATID</c> (Code oder einer seiner Sätze).</summary>
    public IReadOnlyDictionary<int, InvoiceVatTarget> VatCodes { get; init; } = new Dictionary<int, InvoiceVatTarget>();

    /// <summary>Banken nach <c>intBankID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Banks { get; init; } = _none;

    /// <summary>Bereiche nach <c>intCompDepID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Departments { get; init; } = _none;

    /// <summary>Sparten nach <c>intCompDepBraID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Branches { get; init; } = _none;

    /// <summary>Artikel nach <c>intItemID</c>.</summary>
    public IReadOnlyDictionary<int, InvoiceItemTarget> Items { get; init; } = new Dictionary<int, InvoiceItemTarget>();

    /// <summary>Aufträge nach <c>intOrderID</c>.</summary>
    public IReadOnlyDictionary<int, InvoiceOrderTarget> Orders { get; init; } = new Dictionary<int, InvoiceOrderTarget>();

    /// <summary>Etappen nach <c>intOrderTaskID</c>.</summary>
    public IReadOnlyDictionary<int, Guid> Tasks { get; init; } = _none;

    /// <summary>Buchungskonten der Kontoart 1, deren Nummer eindeutig ist: Kontonummer → Id.</summary>
    public IReadOnlyDictionary<string, Guid> LedgerAccounts { get; init; } = new Dictionary<string, Guid>(StringComparer.Ordinal);

    /// <summary>Kontoart (Typ 1152, Wert 1), auf die sich die Zuordnung der Kontonummer beschränkt (Entwurf 7.4).</summary>
    public const int LedgerAccountType = 1;

    public static async Task<InvoiceImportTargets> LoadAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var finance = services.GetRequiredService<FinanceDbContext>();
        var addressContext = services.GetRequiredService<AddressDbContext>();
        var orderContext = services.GetRequiredService<OrderDbContext>();

        var departments = await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken);
        var currencies = await OrderCurrencies.LoadAsync(finance, tenantId, cancellationToken);
        var (addresses, languages) = await AddressesAsync(addressContext, tenantId, cancellationToken);
        var tasks = await OrderImportLookups.TasksAsync(orderContext, tenantId, cancellationToken);

        return new InvoiceImportTargets
        {
            Dossiers = await OrderImportLookups.DossiersAsync(services.GetRequiredService<ProjectDbContext>(), tenantId, cancellationToken),
            Users = await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            Customers = await CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Addresses = addresses,
            AddressLanguages = languages,
            Contacts = await OrderImportLookups.ContactsAsync(addressContext, tenantId, cancellationToken),
            Currencies = currencies.ByLegacyId,
            RoundTotalsToFiveCentimes = currencies.RoundTotalsToFiveCentimes,
            VatCodes = await VatCodesAsync(finance, tenantId, cancellationToken),
            Banks = await BanksAsync(finance, tenantId, cancellationToken),
            Departments = departments.Departments,
            Branches = departments.Branches,
            Items = await ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            Orders = await OrdersAsync(orderContext, tenantId, cancellationToken),
            Tasks = tasks.ToDictionary(entry => entry.Key, entry => entry.Value.Id),
            LedgerAccounts = await LedgerAccountsAsync(finance, tenantId, cancellationToken),
        };
    }

    private static async Task<IReadOnlyDictionary<int, InvoiceCustomerTarget>> CustomersAsync(CustomerDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var customers = await context.Set<CustomerEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(customer => customer.TenantId == tenantId && customer.LegacyId != null)
            .Select(customer => new { customer.Id, LegacyId = customer.LegacyId!.Value, customer.Number, customer.AddressId })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, InvoiceCustomerTarget>(customers.Count);
        foreach (var customer in customers)
        {
            map.TryAdd(customer.LegacyId, new InvoiceCustomerTarget(customer.Id.Value, customer.Number, customer.AddressId));
        }

        return map;
    }

    private static async Task<(IReadOnlyDictionary<int, Guid> ByLegacyId, IReadOnlyDictionary<Guid, string> Languages)> AddressesAsync(
        AddressDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var addresses = await context.Set<AddressEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(address => address.TenantId == tenantId)
            .Select(address => new { address.Id, address.LegacyId, address.Language })
            .ToListAsync(cancellationToken);

        var byLegacyId = new Dictionary<int, Guid>(addresses.Count);
        var languages = new Dictionary<Guid, string>(addresses.Count);
        foreach (var address in addresses)
        {
            languages[address.Id.Value] = address.Language;
            if (address.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, address.Id.Value);
            }
        }

        return (byLegacyId, languages);
    }

    private static async Task<IReadOnlyDictionary<int, InvoiceVatTarget>> VatCodesAsync(FinanceDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        // Die Sätze werden mit dem Code mitgeladen (auch die gelöschter Codes).
        var codes = await context.Set<VatCode>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(code => code.Rates)
            .Where(code => code.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        // Zuerst die Codes selbst, dann ihre Sätze: Das Altsystem führt beide in tblVAT; ein Verweis
        // auf einen Satz meint seinen Code.
        var map = new Dictionary<int, InvoiceVatTarget>();
        var targets = new Dictionary<Guid, InvoiceVatTarget>();
        foreach (var code in codes)
        {
            var target = new InvoiceVatTarget(
                code.Id.Value,
                code.VatKey,
                [.. code.Rates.Where(rate => !rate.IsDeleted).Select(rate => new InvoiceVatRatePeriod(rate.ValidFrom, rate.ValidTo, rate.Percentage))]);
            targets[code.Id.Value] = target;
            if (code.LegacyId is { } legacyId)
            {
                map.TryAdd(legacyId, target);
            }
        }

        foreach (var code in codes)
        {
            foreach (var rate in code.Rates)
            {
                if (rate.LegacyId is { } legacyId)
                {
                    map.TryAdd(legacyId, targets[code.Id.Value]);
                }
            }
        }

        return map;
    }

    private static async Task<IReadOnlyDictionary<int, Guid>> BanksAsync(FinanceDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var banks = await context.Set<Bank>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(bank => bank.TenantId == tenantId && bank.LegacyId != null)
            .Select(bank => new { bank.Id, LegacyId = bank.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, Guid>(banks.Count);
        foreach (var bank in banks)
        {
            map.TryAdd(bank.LegacyId, bank.Id.Value);
        }

        return map;
    }

    private static async Task<IReadOnlyDictionary<string, Guid>> LedgerAccountsAsync(FinanceDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var accounts = await context.Set<LedgerAccount>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(account => account.TenantId == tenantId && !account.IsDeleted && account.TypeNumber == LedgerAccountType)
            .Select(account => new { account.Id, account.AccountNumber })
            .ToListAsync(cancellationToken);

        return accounts
            .Where(account => !string.IsNullOrWhiteSpace(account.AccountNumber))
            .GroupBy(account => account.AccountNumber.Trim(), StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Id.Value, StringComparer.Ordinal);
    }

    private static async Task<IReadOnlyDictionary<int, InvoiceItemTarget>> ItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var groups = (await context.Set<ItemGroup>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId)
                .Select(group => new { group.Id, group.TypeNumber, group.IsWarehouseRent })
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.Id);

        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new
            {
                item.Id,
                LegacyId = item.LegacyId!.Value,
                item.Number,
                item.Name,
                item.NameFr,
                item.NameIt,
                item.NameEn,
                item.UnitNumber,
                item.GroupId,
                item.IsOverwritable,
                item.IsDiscountAllowed,
                item.IsFlatPrice,
            })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, InvoiceItemTarget>(items.Count);
        foreach (var item in items)
        {
            var group = item.GroupId is { } groupId && groups.TryGetValue(groupId, out var found) ? found : null;
            map.TryAdd(item.LegacyId, new InvoiceItemTarget(
                item.Id.Value,
                item.Number ?? string.Empty,
                item.Name ?? string.Empty,
                item.NameFr ?? string.Empty,
                item.NameIt ?? string.Empty,
                item.NameEn ?? string.Empty,
                Math.Max(0, item.UnitNumber),
                PriceLineKinds.FromItemGroup(Math.Max(0, group?.TypeNumber ?? 0), group?.IsWarehouseRent ?? false),
                item.IsOverwritable,
                item.IsDiscountAllowed,
                item.IsFlatPrice));
        }

        return map;
    }

    private static async Task<IReadOnlyDictionary<int, InvoiceOrderTarget>> OrdersAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var orders = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.LegacyId != null)
            .Select(order => new { order.Id, LegacyId = order.LegacyId!.Value, order.Number, order.CustomerReference })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, InvoiceOrderTarget>(orders.Count);
        foreach (var order in orders)
        {
            map.TryAdd(order.LegacyId, new InvoiceOrderTarget(order.Id.Value, order.Number, order.CustomerReference ?? string.Empty));
        }

        return map;
    }
}

/// <summary>Der alte Schlüssel einer Periode (<c>intInvoiceItemPeriodID</c>) mit ihrer Rechnung.</summary>
internal sealed record InvoicePeriodLegacyKey(InvoiceDocumentId InvoiceId, int? LegacyId);

/// <summary>Zugriffe der Übernahme auf die Tabellen der Rechnung.</summary>
internal static class InvoiceImportStore
{
    /// <summary>Bereits übernommene Rechnungen des Mandanten: alter Schlüssel → Id, auch gelöschte.</summary>
    public static async Task<Dictionary<int, Guid>> KnownAsync(DbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var known = await KnownQuery(context, tenantId)
            .Select(invoice => new { invoice.Id, LegacyId = invoice.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, Guid>(known.Count);
        foreach (var invoice in known)
        {
            map.TryAdd(invoice.LegacyId, invoice.Id.Value);
        }

        return map;
    }

    // Die Abfragen stehen für sich, damit die Tests ihre Übersetzung nach SQL ohne Datenbank prüfen.

    public static IQueryable<InvoiceDocument> KnownQuery(DbContext context, Guid tenantId) =>
        context.Set<InvoiceDocument>()
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantId && invoice.LegacyId != null);

    /// <summary>Die Köpfe bereits übernommener Rechnungen zu alten Schlüsseln; nicht verfolgt, ohne Zeilen.</summary>
    public static IQueryable<InvoiceDocument> HeadsQuery(DbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds)
    {
        var wanted = legacyIds.ToList();
        return KnownQuery(context, tenantId).Where(invoice => wanted.Contains(invoice.LegacyId!.Value));
    }

    /// <summary>Abzüge, die eine der genannten Rechnungen als Akonto anrechnen (auch logisch gelöschte: der Verweis besteht in der Datenbank).</summary>
    public static IQueryable<InvoiceAdvanceDeduction> AdvanceUseQuery(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.Select(InvoiceDocumentId.From).ToList();
        return context.Set<InvoiceAdvanceDeduction>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(deduction => deduction.TenantId == tenantId && wanted.Contains(deduction.AdvanceInvoiceId));
    }

    /// <summary>Welche der genannten Rechnungen eine andere Rechnung als Akonto anrechnet.</summary>
    public static async Task<HashSet<Guid>> AdvanceUseAsync(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0)
        {
            return [];
        }

        var used = await AdvanceUseQuery(context, tenantId, invoiceIds)
            .Select(deduction => deduction.AdvanceInvoiceId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. used.Select(id => id.Value)];
    }

    /// <summary>
    /// Das Journal der genannten Rechnungen, auch logisch gelöschte Einträge; nicht verfolgt. Der
    /// Neuaufbau legt es mit denselben Ids wieder an (uebernahme/B4). Über den Index (InvoiceId, At).
    /// </summary>
    public static IQueryable<InvoiceJournalEntry> JournalQuery(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.Select(InvoiceDocumentId.From).ToList();
        return context.Set<InvoiceJournalEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(entry => entry.TenantId == tenantId && wanted.Contains(entry.InvoiceId));
    }

    /// <summary>
    /// Die alten Schlüssel (<c>intInvoiceItemPeriodID</c>) der Perioden der genannten Rechnungen, je Rechnung: Trägt eine
    /// unveränderte Rechnung genau die Perioden, die der Export ihr heute gibt (eigene und zugeordnete verwaiste, Fehler E)?
    /// Über den Index der Perioden nach Rechnung.
    /// </summary>
    public static IQueryable<InvoicePeriodLegacyKey> PeriodLegacyIdsQuery(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.Select(InvoiceDocumentId.From).ToList();
        return context.Set<InvoiceLinePeriod>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(period => period.TenantId == tenantId && wanted.Contains(period.InvoiceId) && period.LegacyId != null)
            .Select(period => new InvoicePeriodLegacyKey(period.InvoiceId, period.LegacyId));
    }

    /// <summary>Die alten Schlüssel der Perioden je genannter Rechnung (<see cref="PeriodLegacyIdsQuery"/>); eine Rechnung ohne fehlt.</summary>
    public static async Task<Dictionary<Guid, HashSet<int>>> PeriodLegacyIdsAsync(
        DbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> invoiceIds,
        CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0)
        {
            return [];
        }

        var keys = await PeriodLegacyIdsQuery(context, tenantId, invoiceIds).ToListAsync(cancellationToken);
        var map = new Dictionary<Guid, HashSet<int>>();
        foreach (var key in keys)
        {
            if (key.LegacyId is not { } legacyId)
            {
                continue;
            }

            if (!map.TryGetValue(key.InvoiceId.Value, out var ids))
            {
                ids = [];
                map[key.InvoiceId.Value] = ids;
            }

            ids.Add(legacyId);
        }

        return map;
    }

    /// <summary>Gutschriften des neuen Systems (nicht gelöscht), die aus einer der genannten Rechnungen entstanden; je Gutschrift die Quelle.</summary>
    public static IQueryable<Guid?> CreditNoteSourcesQuery(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.ToList();
        return context.Set<InvoiceDocument>()
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantId
                && !invoice.IsDeleted
                && invoice.SourceInvoiceId != null
                && wanted.Contains(invoice.SourceInvoiceId.Value))
            .Select(invoice => invoice.SourceInvoiceId);
    }

    /// <summary>Nicht gelöschte Auftragspositionen mit Bezug auf eine der genannten Rechnungen; je Position die Rechnung.</summary>
    public static IQueryable<Guid?> PositionReferencesQuery(DbContext orderContext, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.ToList();
        return orderContext.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId
                && !position.IsDeleted
                && position.InvoiceId != null
                && wanted.Contains(position.InvoiceId.Value))
            .Select(position => position.InvoiceId);
    }

    /// <summary>
    /// Nicht gelöschte Ist-Zeilen der Rückmeldung mit Bezug auf eine der genannten Rechnungen (gesetzt von
    /// «order-report-links» oder beim Verrechnen); je Ist-Zeile die Rechnung. Über den Index der Ist-Zeilen
    /// nach Rechnung.
    /// </summary>
    public static IQueryable<Guid?> ReportRowReferencesQuery(DbContext orderContext, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds)
    {
        var wanted = invoiceIds.ToList();
        return orderContext.Set<OrderTaskReportResource>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId
                && !row.IsDeleted
                && row.InvoiceId != null
                && wanted.Contains(row.InvoiceId.Value))
            .Select(row => row.InvoiceId);
    }

    /// <summary>
    /// Welche der genannten Rechnungen das neue System verwendet, je Id mit dem Grund («Gutschrift»,
    /// «Auftragspositionen», «Ist-Zeilen»). Eine solche Rechnung wird nicht entfernt (uebernahme/B4):
    /// Sonst zeigten die Verweise ins Leere, und Ist-Zeilen mit Bezug gälten nicht mehr als offen.
    /// </summary>
    public static async Task<Dictionary<Guid, string>> UsageAsync(
        DbContext context,
        DbContext orderContext,
        Guid tenantId,
        IReadOnlyCollection<Guid> invoiceIds,
        CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0)
        {
            return [];
        }

        var credited = await CreditNoteSourcesQuery(context, tenantId, invoiceIds).Distinct().ToListAsync(cancellationToken);
        var positioned = await PositionReferencesQuery(orderContext, tenantId, invoiceIds).Distinct().ToListAsync(cancellationToken);
        var reported = await ReportRowReferencesQuery(orderContext, tenantId, invoiceIds).Distinct().ToListAsync(cancellationToken);
        return UsageReasons(credited, positioned, reported);
    }

    /// <summary>Je verwendete Rechnung die Gründe in fester Reihenfolge, z. B. «Auftragspositionen und Ist-Zeilen».</summary>
    public static Dictionary<Guid, string> UsageReasons(
        IEnumerable<Guid?> credited,
        IEnumerable<Guid?> positioned,
        IEnumerable<Guid?> reported)
    {
        ArgumentNullException.ThrowIfNull(credited);
        ArgumentNullException.ThrowIfNull(positioned);
        ArgumentNullException.ThrowIfNull(reported);

        var reasons = new Dictionary<Guid, List<string>>();
        void Add(IEnumerable<Guid?> ids, string reason)
        {
            foreach (var id in ids.OfType<Guid>().Distinct())
            {
                if (!reasons.TryGetValue(id, out var list))
                {
                    list = [];
                    reasons[id] = list;
                }

                list.Add(reason);
            }
        }

        Add(credited, "Gutschrift");
        Add(positioned, "Auftragspositionen");
        Add(reported, "Ist-Zeilen");
        return reasons.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Count == 1 ? entry.Value[0] : string.Join(", ", entry.Value.Take(entry.Value.Count - 1)) + " und " + entry.Value[^1]);
    }

    /// <summary>Die höchste Rechnungsnummer des Mandanten im neuen System (auch gelöschter Rechnungen); 0 ohne.</summary>
    public static async Task<long> HighestNumberAsync(DbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        await context.Set<InvoiceDocument>()
            .IgnoreQueryFilters()
            .Where(invoice => invoice.TenantId == tenantId && invoice.Number != null)
            .MaxAsync(invoice => invoice.Number, cancellationToken) ?? 0L;

    /// <summary>
    /// Entfernt übernommene Rechnungen mit allem, was an ihnen hängt, aus der Datenbank (kein
    /// logisches Löschen): Die Übernahme baut sie danach mit derselben Id neu auf oder lässt sie weg,
    /// weil das Altsystem sie gelöscht hat. Nur für Rechnungen, die im neuen System unberührt sind. Das
    /// Journal einer neu aufgebauten Rechnung hat der Ablauf vorher geladen und legt es mit derselben
    /// Transaktion wieder an (uebernahme/B4).
    /// </summary>
    public static async Task RemoveAsync(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0)
        {
            return;
        }

        var wanted = invoiceIds.Select(InvoiceDocumentId.From).ToList();
        await context.Set<InvoiceLinePeriod>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceLine>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceVatTotal>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceAdvanceDeduction>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceJournalEntry>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceLedgerExport>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.InvoiceId)).ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvoiceDocument>().IgnoreQueryFilters().Where(row => row.TenantId == tenantId && wanted.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Speichert einen Block: entfernt zuerst die neu aufzubauenden oder weggefallenen Rechnungen und
    /// speichert dann die neuen, beides in einer Transaktion (scheitert das Speichern, bleibt alles, wie es war).
    /// </summary>
    public static async Task PersistAsync(DbContext context, Guid tenantId, IReadOnlyCollection<Guid> removeIds, CancellationToken cancellationToken)
    {
        if (removeIds.Count == 0)
        {
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await RemoveAsync(context, tenantId, removeIds, cancellationToken);
        }
        catch (DbException exception)
        {
            // Wie ein Fehler beim Speichern: Der Befehl bricht mit einer Meldung ab, der Block bleibt, wie er war.
            throw new DbUpdateException("Das Entfernen neu aufzubauender Rechnungen ist gescheitert: " + exception.Message, exception);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
