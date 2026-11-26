using System.Globalization;
using System.Text.Json;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrder</c> mit ihren Texten, wie sie <c>exports/orders.tblOrder.sql</c> liefert.</summary>
public sealed class LegacyOrderRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intOrderNo</c>: die Auftragsnummer.</summary>
    public int Number { get; init; }
    public int ProjectId { get; init; }
    public int ReferenceOrderId { get; init; }
    public int ParentId { get; init; }
    public int QuotationId { get; init; }
    public int OrderType { get; init; }
    public int? Status { get; init; }
    public int CustomerId { get; init; }
    public int AddressId { get; init; }
    public int ContactId { get; init; }
    public int AccountAddressId { get; init; }
    public int AccountContactId { get; init; }
    public int AgentAddressId { get; init; }
    public int AgentContactId { get; init; }
    public int OriginAgentAddressId { get; init; }
    public int OriginAgentContactId { get; init; }
    public int DestinationAgentAddressId { get; init; }
    public int DestinationAgentContactId { get; init; }
    public int? Version { get; init; }
    public string? Title { get; init; }
    public DateTime? OrderDate { get; init; }
    public DateTime? FirstContactDate { get; init; }
    public DateTime? SurveyDate { get; init; }
    public string? CustomerReference { get; init; }
    public int ResponsibleUserId { get; init; }
    public int ExternalUserId { get; init; }
    public int AccountManagerUserId { get; init; }
    public string? ResponsiblePerson { get; init; }
    public bool IsCashInvoice { get; init; }
    public int CurrencyId { get; init; }
    public bool IsFlatRate { get; init; }

    /// <summary><c>decNetFlatRate</c>: Nettosumme (ohne Pauschal-Modus) bzw. 0.</summary>
    public decimal NetTotal { get; init; }

    /// <summary><c>decDiscAmount</c>: Rabattbetrag der Stufe 1.</summary>
    public decimal DiscountTotal { get; init; }

    /// <summary><c>decGrossFlatRate</c>: Gesamtbetrag bzw. Pauschalbetrag.</summary>
    public decimal GrossTotal { get; init; }

    public decimal NetTotalForeign { get; init; }
    public decimal DiscountTotalForeign { get; init; }
    public decimal GrossTotalForeign { get; init; }
    public decimal Discount { get; init; }
    public decimal Discount2 { get; init; }
    public decimal Discount3 { get; init; }
    public decimal Discount4 { get; init; }
    public string? Contact1 { get; init; }
    public string? Contact2 { get; init; }
    public string? Phone1 { get; init; }
    public string? Phone2 { get; init; }
    public string? Mobile { get; init; }

    /// <summary><c>strContactFax</c>: in der Maske «Mobile/Int. KST».</summary>
    public string? Fax { get; init; }
    public string? Email { get; init; }
    public DateTime? ContactTime1 { get; init; }
    public DateTime? ContactTime2 { get; init; }
    public bool IsVisitRequired { get; init; }
    public int ContactType { get; init; }
    public int DeliveryType { get; init; }

    /// <summary>Texte zu <c>intText1_tx_key</c> … <c>intText7_tx_key</c>: deutsch, sonst der erste nicht leere.</summary>
    public string? Text1 { get; init; }
    public string? Text2 { get; init; }
    public string? Text3 { get; init; }
    public string? Text4 { get; init; }
    public string? Text5 { get; init; }
    public string? Text6 { get; init; }
    public string? Text7 { get; init; }

    /// <summary>Anzahl Texte, die nicht deutsch sind (kein deutscher Text vorhanden).</summary>
    public int TextsNotGerman { get; init; }
    public string? Notes { get; init; }
    public int PriceListId { get; init; }
    public int CleaningStatus { get; init; }
    public int CleaningAddressId { get; init; }
    public string? Volume { get; init; }
    public int PaymentType { get; init; }

    /// <summary><c>strValue</c>: in der Maske «Objekt».</summary>
    public string? Value { get; init; }
    public int DepartmentId { get; init; }
    public int BranchId { get; init; }

    public static LegacyOrderRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Number = OrderJson.Key(row, "intOrderNo"),
        ProjectId = OrderJson.Key(row, "intProjectID"),
        ReferenceOrderId = OrderJson.Key(row, "intReferenceOrderID"),
        ParentId = OrderJson.Key(row, "intParentID"),
        QuotationId = OrderJson.Key(row, "intQuotationID"),
        OrderType = OrderJson.Int(row, "intOrderTyp"),
        Status = OrderJson.NullableInt(row, "intOrderStatus"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        AddressId = OrderJson.Key(row, "intAddrID"),
        ContactId = OrderJson.Key(row, "intAddrDID"),
        AccountAddressId = OrderJson.Key(row, "intAcountAddrID"),
        AccountContactId = OrderJson.Key(row, "intAcountAddrDID"),
        AgentAddressId = OrderJson.Key(row, "intAgentAddrID"),
        AgentContactId = OrderJson.Key(row, "intAgentAddrDID"),
        OriginAgentAddressId = OrderJson.Key(row, "intOriginAgentAddrID"),
        OriginAgentContactId = OrderJson.Key(row, "intOriginAgentAddrDID"),
        DestinationAgentAddressId = OrderJson.Key(row, "intDestinationAgentAddrID"),
        DestinationAgentContactId = OrderJson.Key(row, "intDestinationAgentAddrDID"),
        Version = OrderJson.NullableInt(row, "intVersion"),
        Title = OrderJson.Text(row, "strOrderTitle"),
        OrderDate = OrderJson.Moment(row, "dtmOrderDate"),
        FirstContactDate = OrderJson.Moment(row, "dtmFirstContactDate"),
        SurveyDate = OrderJson.Moment(row, "dtmSurveyDate"),
        CustomerReference = OrderJson.Text(row, "strCustomerOrderNo1"),
        ResponsibleUserId = OrderJson.Key(row, "intOrderUserID"),
        ExternalUserId = OrderJson.Key(row, "intExternalUserID"),
        AccountManagerUserId = OrderJson.Key(row, "intAccountManagerUserID"),
        ResponsiblePerson = OrderJson.Text(row, "strResponsiblePerson"),
        IsCashInvoice = OrderJson.Flag(row, "IsCashInvoice"),
        CurrencyId = OrderJson.Key(row, "intCurrencyID"),
        IsFlatRate = OrderJson.Flag(row, "IsFlatRate"),
        NetTotal = OrderJson.Decimal(row, "decNetFlatRate"),
        DiscountTotal = OrderJson.Decimal(row, "decDiscAmount"),
        GrossTotal = OrderJson.Decimal(row, "decGrossFlatRate"),
        NetTotalForeign = OrderJson.Decimal(row, "decNetFlatRateFC"),
        DiscountTotalForeign = OrderJson.Decimal(row, "decDiscAmountFC"),
        GrossTotalForeign = OrderJson.Decimal(row, "decGrossFlatRateFC"),
        Discount = OrderJson.Decimal(row, "decDiscount"),
        Discount2 = OrderJson.Decimal(row, "decDiscount2"),
        Discount3 = OrderJson.Decimal(row, "decDiscount3"),
        Discount4 = OrderJson.Decimal(row, "decDiscount4"),
        Contact1 = OrderJson.Text(row, "strContacPerson1"),
        Contact2 = OrderJson.Text(row, "strContacPerson2"),
        Phone1 = OrderJson.Text(row, "strContacTel1"),
        Phone2 = OrderJson.Text(row, "strContacTel2"),
        Mobile = OrderJson.Text(row, "strContactMobile"),
        Fax = OrderJson.Text(row, "strContactFax"),
        Email = OrderJson.Text(row, "strContactEMail"),
        ContactTime1 = OrderJson.Moment(row, "dtmContactTime1"),
        ContactTime2 = OrderJson.Moment(row, "dtmContactTime2"),
        IsVisitRequired = OrderJson.Flag(row, "IsVisitRequired"),
        ContactType = OrderJson.Int(row, "intContactType"),
        DeliveryType = OrderJson.Int(row, "intDeliveryType"),
        Text1 = OrderJson.Text(row, "strText1"),
        Text2 = OrderJson.Text(row, "strText2"),
        Text3 = OrderJson.Text(row, "strText3"),
        Text4 = OrderJson.Text(row, "strText4"),
        Text5 = OrderJson.Text(row, "strText5"),
        Text6 = OrderJson.Text(row, "strText6"),
        Text7 = OrderJson.Text(row, "strText7"),
        TextsNotGerman = OrderJson.Int(row, "intTextsNotGerman"),
        Notes = OrderJson.Text(row, "strNotes"),
        PriceListId = OrderJson.Key(row, "intPriceID"),
        CleaningStatus = OrderJson.Int(row, "intCleaningOfferStatus"),
        CleaningAddressId = OrderJson.Key(row, "intCleaningOfferAddrID"),
        Volume = OrderJson.Text(row, "strVolume"),
        PaymentType = OrderJson.Int(row, "intPaymentType"),
        Value = OrderJson.Text(row, "strValue"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        BranchId = OrderJson.Key(row, "intCompDepBraID"),
    };
}

/// <summary>
/// Übernimmt die Köpfe der Aufträge aus <c>tblOrder</c> samt ihrer Texte und Summen (Befehl
/// <c>orders</c>; Entwurf Auftrag, Abschnitt 7).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Liest <c>&lt;Export-Ordner&gt;/tblOrder.json</c> in Blöcken; nie eine Datenbank des Altsystems.</item>
/// <item>
/// Wiederholbar über <c>intOrderID</c>: Bereits übernommene, seither unberührte Aufträge werden
/// nachgeführt (Kopf, Kurs, Status, Dossier und Summen); geänderte bleiben und stehen im Bericht.
/// Im Altsystem gelöschte Aufträge werden nicht übernommen.
/// </item>
/// <item>
/// Vorher übernommen sein müssen Bereiche, Benutzer, Adressen, Kunden, Preislisten und Währungen.
/// Dossiers und Offerten (Welle 4: «dossiers», «offers») werden zugeordnet, wenn es sie gibt; sonst
/// trägt sie der Befehl «order-links» nach.
/// </item>
/// <item>
/// Hauptauftrag (<c>intParentID</c>) und Referenzauftrag (<c>intReferenceOrderID</c>) werden im
/// selben Lauf zugeordnet; Verweise auf spätere Aufträge löst ein zweiter Durchgang.
/// </item>
/// <item>
/// Auftragsnummer: Trägt ein anderer nicht gelöschter Auftrag dieselbe Nummer, erhält der Auftrag die
/// nächste freie Nummer seines Blocks (über alle Nummern des Exports); der Bericht nennt alt und neu.
/// </item>
/// <item>
/// Kurs: <c>decGrossFlatRate / decGrossFlatRateFC</c>, sonst der Kurs am Auftragsdatum, sonst 1; der
/// Bericht nennt die Aufträge mit Ersatzwert. Summen werden unverändert übernommen: ohne
/// Pauschal-Modus aus dem Kopf, im Pauschal-Modus bildet sie «order-positions» aus den Positionen.
/// </item>
/// <item>
/// Ohne Haken «Besichtigung» leert die Domäne das Besichtigungsdatum; der Bericht nennt die
/// betroffenen Aufträge. Texte: RTF wird formatierter Text (<see cref="Helios.Shared.Domain.Text.LegacyRtf"/>),
/// interne Notizen reiner Text.
/// </item>
/// </list>
/// </remarks>
public static class OrderImport
{
    public const string Command = "orders";

    public const string SourceFileName = "tblOrder.json";

    /// <summary>Aufträge je Block (mit bis zu sieben formatierten Texten je Auftrag).</summary>
    public const int BlockSize = 1000;

    /// <summary>So viele umnummerierte Aufträge nennt der Bericht einzeln.</summary>
    private const int MaxRenumberedLines = 500;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, SourceFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, linked) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrder mit Texten aus tblTextDetail",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        if (!linked)
        {
            report.Issues.Add($"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wird Firma {legacyCompanyId}.");
        }

        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var address = services.GetRequiredService<AddressDbContext>();
        var targets = new OrderHeaderTargets(
            await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken),
            await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            await OrderImportLookups.AddressesAsync(address, tenantId, cancellationToken),
            await OrderImportLookups.ContactsAsync(address, tenantId, cancellationToken),
            await LegacyPriceLists.LoadAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            await OrderCurrencies.LoadAsync(services.GetRequiredService<FinanceDbContext>(), tenantId, cancellationToken),
            await OrderImportLookups.DossiersAsync(services.GetRequiredService<ProjectDbContext>(), tenantId, cancellationToken),
            await OrderImportLookups.OffersAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken));

        if (targets.Departments.Departments.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Bereiche. Zuerst den Befehl «departments» ausführen.");
        }

        var known = (await OrderImportLookups.OrdersAsync(context, tenantId, cancellationToken))
            .ToDictionary(entry => entry.Key, entry => entry.Value.Id);
        var numbers = await OrderNumberBook.LoadAsync(context, tenantId, cancellationToken);
        var headers = new OrderHeaderImporter(run, context, targets, numbers, known);

        var table = new OrderTableImport<LegacyOrderRow, OrderEntry>
        {
            Run = run,
            Context = context,
            IdColumn = OrderHeaderImporter.Column,
            FilePath = path,
            Parse = LegacyOrderRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderEntry>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(order => order.TenantId == tenantId && order.LegacyId != null && wanted.Contains(order.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = order => order.LegacyId!.Value,
            IdOf = order => order.Id.Value,
            SameTableReferences = row => [row.ParentId, row.ReferenceOrderId],
            Inspect = headers.Inspect,
            BeforeBlock = headers.LoadTotalsAsync,
            Create = headers.Create,
            Update = headers.Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        headers.Finish(MaxRenumberedLines);
        run.Finish();
        return report;
    }
}

/// <summary>Datensätze anderer Module, auf die ein Auftrag verweist, nach ihrem alten Schlüssel.</summary>
internal sealed record OrderHeaderTargets(
    OrderDepartmentTargets Departments,
    IReadOnlyDictionary<int, Guid> Users,
    IReadOnlyDictionary<int, Guid> Customers,
    IReadOnlyDictionary<int, Guid> Addresses,
    IReadOnlyDictionary<int, Guid> Contacts,
    IReadOnlyDictionary<int, Guid> PriceLists,
    OrderCurrencies Currencies,
    IReadOnlyDictionary<int, Guid> Dossiers,
    IReadOnlyDictionary<int, Guid> Offers);

/// <summary>Kopf eines Auftrags, gebildet aus einer Zeile des Altsystems.</summary>
internal sealed record OrderHeaderBuild(
    OrderHeaderData Data,
    decimal Rate,
    OrderRateSource RateSource,
    Guid? DossierId,
    Guid? QuotationId);

/// <summary>
/// Vergebene Auftragsnummern: nicht gelöschte Nummern (eindeutig unter nicht gelöschten Aufträgen) und
/// je Block die höchste Nummer aus Datenbank und Export.
/// </summary>
internal sealed class OrderNumberBook
{
    private readonly HashSet<int> _active;
    private readonly Dictionary<int, int> _highestByBlock = new();

    private OrderNumberBook(HashSet<int> active) => _active = active;

    public static async Task<OrderNumberBook> LoadAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var orders = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId)
            .Select(order => new { order.Number, order.IsDeleted })
            .ToListAsync(cancellationToken);

        var book = new OrderNumberBook([.. orders.Where(order => !order.IsDeleted).Select(order => order.Number)]);
        foreach (var order in orders)
        {
            book.Raise(order.Number);
        }

        return book;
    }

    public bool IsTaken(int number) => _active.Contains(number);

    /// <summary>Merkt eine Nummer des Exports vor: Neue Nummern bei Doppelten liegen über allen.</summary>
    public void NoteExport(int number) => Raise(number);

    /// <summary>Nächste freie Nummer im Block der Nummer (<see cref="OrderNumbering.Next"/>; F-11: lehnt bei vollem Block ab).</summary>
    public int Next(int number)
    {
        var block = number / OrderNumbering.BlockSize;
        return OrderNumbering.Next(block, 0, _highestByBlock.GetValueOrDefault(block));
    }

    public void Use(int number)
    {
        _active.Add(number);
        Raise(number);
    }

    private void Raise(int number)
    {
        if (number <= 0)
        {
            return;
        }

        var block = number / OrderNumbering.BlockSize;
        _highestByBlock[block] = Math.Max(_highestByBlock.GetValueOrDefault(block), number);
    }
}

/// <summary>Anlegen und Nachführen der Köpfe; hält die Summen des laufenden Blocks.</summary>
internal sealed class OrderHeaderImporter(
    OrderImportRun run,
    OrderDbContext context,
    OrderHeaderTargets targets,
    OrderNumberBook numbers,
    IReadOnlyDictionary<int, Guid> known)
{
    public const string Column = "intOrderID";

    private const string VisitDateCleared =
        "Besichtigungsdatum ohne Haken «Besichtigung» (dtmSurveyDate gesetzt, IsVisitRequired = 0); das Datum entfällt nach der Regel der Maske (X:1187-1189)";

    private readonly OrderTextConverter _texts = new(run, Column);
    private readonly Dictionary<OrderEntryId, OrderTotals> _totals = new();
    private readonly List<(int Id, int OldNumber, int NewNumber)> _renumbered = [];

    /// <summary>Erster Durchgang: Nummern des Exports vormerken.</summary>
    public void Inspect(LegacyOrderRow row)
    {
        if (!row.IsDeleted)
        {
            numbers.NoteExport(row.Number);
        }
    }

    /// <summary>Vor jedem Block: die Summen bereits übernommener Aufträge laden (verfolgt).</summary>
    public async Task LoadTotalsAsync(IReadOnlyList<LegacyOrderRow> rows, CancellationToken cancellationToken)
    {
        _totals.Clear();
        var ids = rows
            .Select(row => known.TryGetValue(row.Id, out var id) ? OrderEntryId.From(id) : (OrderEntryId?)null)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var totals = await context.Set<OrderTotals>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(entry => ids.Contains(entry.Id))
            .ToListAsync(cancellationToken);
        foreach (var entry in totals)
        {
            _totals[entry.Id] = entry;
        }
    }

    public OrderCreateResult<OrderEntry> Create(LegacyOrderRow row, Func<int, Guid?> sameTable)
    {
        if (row.Number <= 0)
        {
            run.Findings.Add("ohne Auftragsnummer (intOrderNo leer oder 0); nicht übernommen", Column, row.Id);
            return OrderCreate.Failed<OrderEntry>();
        }

        if (row.DepartmentId <= 0)
        {
            run.Findings.Add("ohne Bereich (intCompDepID leer oder 0); nicht übernommen", Column, row.Id);
            return OrderCreate.Failed<OrderEntry>();
        }

        var departmentId = run.Reference(
            targets.Departments.Departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record: true, OrderImportRun.NotTaken);
        if (departmentId is null)
        {
            return OrderCreate.Failed<OrderEntry>();
        }

        var number = row.Number;
        int? renumberedFrom = null;
        if (numbers.IsTaken(number))
        {
            renumberedFrom = number;
            number = numbers.Next(number);
        }

        var header = Build(row, record: true);
        var origin = new OrderOrigin
        {
            DepartmentId = departmentId.Value,
            BranchId = run.Reference(targets.Departments.Branches, row.BranchId, "intCompDepBraID", "Sparte", Column, row.Id, record: true),
            DossierId = header.DossierId,
            QuotationId = header.QuotationId,
            QuotationVersion = row.Version is > 0 ? row.Version.Value : 1,
            ParentOrderId = SameTable(row, row.ParentId, "intParentID", "Hauptauftrag", sameTable),
            SourceOrderId = SameTable(row, row.ReferenceOrderId, "intReferenceOrderID", "Referenzauftrag", sameTable),
            Language = OrderLanguages.Default,
            ExchangeRate = header.Rate,
            Status = Status(row, record: true),
        };

        var order = OrderEntry.Create(OrderEntryId.New(), number, origin, header.Data, row.Id);
        var totals = OrderTotals.Create(order.Id);
        if (!row.IsFlatRate)
        {
            totals.Apply(LegacyTotals(row), CalculatedAt(row));
        }

        // Ab hier kann nichts mehr scheitern: Summen dazulegen und Nummer belegen.
        run.Stamp(totals, row.Stamp);
        context.Add(totals);
        numbers.Use(number);
        if (renumberedFrom is { } oldNumber)
        {
            _renumbered.Add((row.Id, oldNumber, number));
        }

        NoteCreated(row, header, order);
        return OrderCreate.Done(order);
    }

    public bool Update(OrderEntry order, LegacyOrderRow row)
    {
        var header = Build(row, record: false);
        order.Update(header.Data);
        if (order.HasForeignCurrency)
        {
            order.SetExchangeRate(header.Rate);
        }

        var status = Status(row, record: false);
        if (status > order.Status)
        {
            order.RaiseStatus(status);
        }
        else if (status < order.Status)
        {
            if (status is OrderEntry.CapturedStatus or OrderEntry.ReportedStatus)
            {
                order.ResetStatus(status);
            }
            else
            {
                run.Findings.Add("Status im Altsystem tiefer als im neuen System; nicht zurückgesetzt", Column, row.Id);
            }
        }

        if (order.DossierId is null && header.DossierId is { } dossierId)
        {
            order.MoveToDossier(dossierId);
        }

        if (!row.IsFlatRate
            && _totals.TryGetValue(order.Id, out var totals)
            && OrderImportRun.IsUntouchedSinceImport(totals, row.Stamp))
        {
            totals.Apply(LegacyTotals(row), CalculatedAt(row));
        }

        return true;
    }

    /// <summary>Nennt die umnummerierten Aufträge und die Zähler des Kopfs.</summary>
    public void Finish(int maxLines)
    {
        if (_renumbered.Count > 0)
        {
            run.Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_renumbered.Count} Aufträge tragen eine Auftragsnummer, die bereits ein anderer nicht gelöschter Auftrag trägt (doppelte Nummer); " +
                $"sie erhielten die nächste freie Nummer ihres Blocks."));
        }

        foreach (var (id, oldNumber, newNumber) in _renumbered.Take(maxLines))
        {
            run.Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Auftrag {id}: Nummer {oldNumber} ({OrderNumbering.Format(oldNumber)}) doppelt; übernommen mit {newNumber} ({OrderNumbering.Format(newNumber)})."));
        }

        if (_renumbered.Count > maxLines)
        {
            run.Report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"… und {_renumbered.Count - maxLines} weitere umnummerierte Aufträge."));
        }
    }

    private OrderHeaderBuild Build(LegacyOrderRow row, bool record)
    {
        Guid? Address(int legacyId, string column) =>
            run.Reference(targets.Addresses, legacyId, column, "Adresse", Column, row.Id, record);
        Guid? Contact(int legacyId, string column) =>
            run.Reference(targets.Contacts, legacyId, column, "Kontaktperson", Column, row.Id, record);
        Guid? User(int legacyId, string column) =>
            run.Reference(targets.Users, legacyId, column, "Benutzer", Column, row.Id, record);
        string Line(string? value, int maxLength, string field) => _texts.Line(value, maxLength, field, row.Id, record);
        string Plain(string? value, int maxLength, string field) => _texts.Plain(value, maxLength, field, row.Id, record);
        string Rich(string? value, string field) => _texts.Rich(value, field, row.Id, record);
        int Number(int value, string field) => run.NotNegative(value, field, Column, row.Id, record);
        decimal Percent(decimal value, string field) => run.Percent(value, field, Column, row.Id, record);

        var orderDate = OrderLegacyValues.Date(row.OrderDate);
        if (orderDate is null)
        {
            orderDate = OrderLegacyValues.Date(row.Stamp.CreatedAt) ?? DateOnly.FromDateTime(run.Now.UtcDateTime);
            if (record)
            {
                run.Findings.Add("ohne Auftragsdatum (dtmOrderDate leer oder 01.01.1900); das Erstelldatum ist eingesetzt", Column, row.Id);
            }
        }

        var currencyId = run.Reference(targets.Currencies.ByLegacyId, row.CurrencyId, "intCurrencyID", "Währung", Column, row.Id, record);
        var rateOnDate = currencyId is { } withRate ? targets.Currencies.RateOn(withRate, orderDate.Value) : null;
        var (rate, rateSource) = OrderLegacyValues.ExchangeRate(
            currencyId is not null,
            currencyId is { } currency && targets.Currencies.IsBaseCurrency(currency),
            row.GrossTotal,
            row.GrossTotalForeign,
            rateOnDate);

        var surveyDate = OrderLegacyValues.Date(row.SurveyDate);
        if (record && !row.IsVisitRequired && surveyDate is not null)
        {
            run.Findings.Add(VisitDateCleared, Column, row.Id);
        }

        var data = new OrderHeaderData
        {
            OrderTypeNumber = Number(row.OrderType, "Auftragsart (intOrderTyp)"),
            CustomerId = run.Reference(targets.Customers, row.CustomerId, "intCustomerID", "Kunde", Column, row.Id, record),
            CustomerAddressId = Address(row.AddressId, "intAddrID"),
            CustomerContactId = Contact(row.ContactId, "intAddrDID"),
            AccountAddressId = Address(row.AccountAddressId, "intAcountAddrID"),
            AccountContactId = Contact(row.AccountContactId, "intAcountAddrDID"),
            BookingAgentAddressId = Address(row.AgentAddressId, "intAgentAddrID"),
            BookingAgentContactId = Contact(row.AgentContactId, "intAgentAddrDID"),
            OriginAgentAddressId = Address(row.OriginAgentAddressId, "intOriginAgentAddrID"),
            OriginAgentContactId = Contact(row.OriginAgentContactId, "intOriginAgentAddrDID"),
            DestinationAgentAddressId = Address(row.DestinationAgentAddressId, "intDestinationAgentAddrID"),
            DestinationAgentContactId = Contact(row.DestinationAgentContactId, "intDestinationAgentAddrDID"),
            Title = Line(row.Title, OrderEntry.TitleMaxLength, "Titel (strOrderTitle)"),
            OrderDate = orderDate.Value,
            FirstContactDate = OrderLegacyValues.Date(row.FirstContactDate),
            SurveyDate = surveyDate,
            IsVisitRequired = row.IsVisitRequired,
            CustomerReference = Line(row.CustomerReference, OrderEntry.CustomerReferenceMaxLength, "Referenz (strCustomerOrderNo1)"),
            ResponsibleUserId = User(row.ResponsibleUserId, "intOrderUserID"),
            ExternalUserId = User(row.ExternalUserId, "intExternalUserID"),
            AccountManagerUserId = User(row.AccountManagerUserId, "intAccountManagerUserID"),
            ResponsiblePerson = Line(row.ResponsiblePerson, OrderEntry.ResponsiblePersonMaxLength, "verantwortliche Person (strResponsiblePerson)"),
            Contact1 = Line(row.Contact1, OrderEntry.ContactMaxLength, "Kontaktperson 1 (strContacPerson1)"),
            Contact2 = Line(row.Contact2, OrderEntry.ContactMaxLength, "Kontaktperson 2 (strContacPerson2)"),
            Phone1 = Line(row.Phone1, OrderEntry.PhoneMaxLength, "Telefon 1 (strContacTel1)"),
            Phone2 = Line(row.Phone2, OrderEntry.PhoneMaxLength, "Telefon 2 (strContacTel2)"),
            Mobile = Line(row.Mobile, OrderEntry.PhoneMaxLength, "Mobile (strContactMobile)"),
            InternalCostCenter = Line(row.Fax, OrderEntry.PhoneMaxLength, "Mobile/Int. KST (strContactFax)"),
            Email = Line(row.Email, OrderEntry.EmailMaxLength, "E-Mail (strContactEMail)"),
            ReachableFrom = OrderLegacyValues.Time(row.ContactTime1),
            ReachableTo = OrderLegacyValues.Time(row.ContactTime2),
            ContactTypeNumber = Number(row.ContactType, "Kontaktart (intContactType)"),
            DeliveryTypeNumber = Number(row.DeliveryType, "Lieferart (intDeliveryType)"),
            PaymentTermNumber = Number(row.PaymentType, "Zahlungskondition (intPaymentType)"),
            PriceListId = run.Reference(targets.PriceLists, row.PriceListId, "intPriceID", "Preisliste", Column, row.Id, record),
            CurrencyId = currencyId,
            IsFlatRate = row.IsFlatRate,
            FlatTotal = row.IsFlatRate ? row.GrossTotal : 0m,
            FlatTotalForeign = row.IsFlatRate ? row.GrossTotalForeign : 0m,
            DiscountPercent = Percent(row.Discount, "Gesamtrabatt (decDiscount)"),
            Discount2Percent = Percent(row.Discount2, "Rabattstufe 2 (decDiscount2)"),
            Discount3Percent = Percent(row.Discount3, "Rabattstufe 3 (decDiscount3)"),
            Discount4Percent = Percent(row.Discount4, "Rabattstufe 4 (decDiscount4)"),
            IsCashInvoice = row.IsCashInvoice,
            TextIntroduction = Rich(row.Text5, "Einleitung (Text 5)"),
            TextOurServices = Rich(row.Text1, "Unsere Leistungen (Text 1)"),
            TextYourServices = Rich(row.Text2, "Ihre Leistungen (Text 2)"),
            TextSpecial = Rich(row.Text3, "Spezielles (Text 3)"),
            TextRemarks = Rich(row.Text4, "Bemerkungen (Text 4)"),
            TextClosing = Rich(row.Text6, "Schluss (Text 6)"),
            TextFreight = Rich(row.Text7, "Transportgut (Text 7)"),
            InternalNotes = Plain(row.Notes, OrderValues.NotesMaxLength, "interne Notizen (strNotes)"),
            ObjectDescription = Plain(row.Value, OrderEntry.ObjectDescriptionMaxLength, "Objekt (strValue)"),
            Volume = Plain(row.Volume, OrderEntry.VolumeMaxLength, "Volumen (strVolume)"),
            CleaningCompanyAddressId = Address(row.CleaningAddressId, "intCleaningOfferAddrID"),
            CleaningStatusNumber = Number(row.CleaningStatus, "Status der Reinigung (intCleaningOfferStatus)"),
        };

        // Dossier und Offerte kommen in Welle 4 vor den Aufträgen; fehlen sie, trägt «order-links» sie nach.
        var dossierId = row.ProjectId > 0 && targets.Dossiers.TryGetValue(row.ProjectId, out var dossier) ? dossier : (Guid?)null;
        var quotationId = row.QuotationId > 0 && targets.Offers.TryGetValue(row.QuotationId, out var offer) ? offer : (Guid?)null;
        return new OrderHeaderBuild(data, rate, rateSource, dossierId, quotationId);
    }

    private OrderEntryId? SameTable(LegacyOrderRow row, int legacyId, string column, string label, Func<int, Guid?> sameTable)
    {
        if (legacyId <= 0)
        {
            return null;
        }

        if (legacyId == row.Id)
        {
            run.Findings.Add($"{column} verweist auf den Auftrag selbst; übernommen ohne {label}", Column, row.Id);
            return null;
        }

        if (sameTable(legacyId) is { } id)
        {
            return OrderEntryId.From(id);
        }

        run.Findings.Missing(column, label, OrderImportRun.TakenWithout, legacyId, Column, row.Id);
        return null;
    }

    private int Status(LegacyOrderRow row, bool record)
    {
        if (row.Status is { } status && status >= 0)
        {
            return status;
        }

        if (record)
        {
            run.Findings.Add("ohne Status (intOrderStatus leer oder negativ); übernommen mit 15 «Auftrag erfasst»", Column, row.Id);
        }

        return OrderEntry.CapturedStatus;
    }

    private void NoteCreated(LegacyOrderRow row, OrderHeaderBuild header, OrderEntry order)
    {
        switch (header.RateSource)
        {
            case OrderRateSource.OrderDate:
                run.Findings.Add("Kurs ersetzt durch den Kurs der Währung am Auftragsdatum (Summen ohne Fremdwährungsbetrag)", Column, row.Id);
                break;
            case OrderRateSource.Fallback:
                run.Findings.Add("Kurs ersetzt durch 1 (weder Summen noch ein Kurs am Auftragsdatum)", Column, row.Id);
                break;
            default:
                var source = header.RateSource switch
                {
                    OrderRateSource.NoCurrency => "ohne Fremdwährung (1)",
                    OrderRateSource.BaseCurrency => "Hauswährung (1)",
                    _ => "aus den Summen des Altsystems",
                };
                run.Report.Count("Kurs: " + source);
                break;
        }

        if (order.CustomerId is null)
        {
            run.Findings.Add("ohne Kunde übernommen (Altdaten ohne Kunde bleiben so)", Column, row.Id);
        }

        if (row.ProjectId <= 0)
        {
            run.Findings.Add("ohne Dossier im Altsystem (intProjectID leer oder 0)", Column, row.Id);
        }
        else if (header.DossierId is null)
        {
            run.Findings.Add("Dossier (intProjectID) noch nicht übernommen; der Befehl «order-links» trägt es nach", Column, row.Id);
        }

        if (row.QuotationId > 0 && header.QuotationId is null)
        {
            run.Findings.Add("Offerte (intQuotationID) noch nicht übernommen; der Befehl «order-links» trägt sie nach", Column, row.Id);
        }

        if (row.TextsNotGerman > 0)
        {
            run.Findings.Add("mit Texten ohne deutsche Fassung; übernommen ist die erste nicht leere Sprache", Column, row.Id);
        }

        if (row.IsFlatRate)
        {
            run.Report.Count("Pauschal-Modus: Summen der Positionen bildet «order-positions»");
        }

        if (row.Discount2 != 0m || row.Discount3 != 0m || row.Discount4 != 0m)
        {
            run.Report.Count("mit Rabattstufe 2, 3 oder 4 (ohne Oberfläche, aufbewahrt)");
        }
    }

    /// <summary>Summen des Altsystems ohne Pauschal-Modus; das Altsystem führt nur den Rabatt der Stufe 1 (F-04).</summary>
    private static PriceTotals LegacyTotals(LegacyOrderRow row) => new(
        new PriceAmounts(row.NetTotal, row.DiscountTotal, 0m, 0m, 0m, row.GrossTotal),
        new PriceAmounts(row.NetTotalForeign, row.DiscountTotalForeign, 0m, 0m, 0m, row.GrossTotalForeign),
        row.GrossTotal);

    private DateTimeOffset CalculatedAt(LegacyOrderRow row) =>
        row.Stamp.UpdatedAt is { } updated ? OrderImportRun.ToOffset(updated)
        : row.Stamp.CreatedAt is { } created ? OrderImportRun.ToOffset(created)
        : run.Now;
}
