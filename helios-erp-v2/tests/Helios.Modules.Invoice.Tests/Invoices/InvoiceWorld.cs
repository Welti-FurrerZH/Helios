using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>
/// Kleine Welt für die Tests der Einzelrechnung: alle Ports als Attrappen im Speicher, erfundene
/// Stammdaten (ein Dossier, ein Kunde, eine Bank, zwei Währungen, ein MwSt.-Code mit 8.1 %).
/// </summary>
internal sealed class InvoiceWorld
{
    public static readonly DateOnly Today = new(2026, 11, 26);

    /// <summary>Erfundene IBAN (Institut 00000, gibt es nicht) mit gültigen Prüfziffern.</summary>
    public const string BankIban = "CH0900000000000000001";

    /// <summary>Erfundene QR-IBAN (Institut 30000) mit gültigen Prüfziffern.</summary>
    public const string BankQrIban = "CH0430000000000000002";

    /// <summary>Erfundene QR-IBAN der Firma mit gültigen Prüfziffern.</summary>
    public const string CompanyQrIban = "CH0930000000000000009";

    /// <summary>Erfundene IBAN mit falschen Prüfziffern.</summary>
    public const string BrokenIban = "CH0000000000000000001";

    public Guid UserId { get; } = Guid.NewGuid();
    public Guid DepartmentId { get; } = Guid.NewGuid();
    public Guid OtherDepartmentId { get; } = Guid.NewGuid();
    public Guid BranchId { get; } = Guid.NewGuid();
    public Guid DossierId { get; } = Guid.NewGuid();
    public Guid CustomerId { get; } = Guid.NewGuid();
    public Guid AddressId { get; } = Guid.NewGuid();
    public Guid ChfId { get; } = Guid.NewGuid();
    public Guid EurId { get; } = Guid.NewGuid();
    public Guid VatId { get; } = Guid.NewGuid();
    public Guid BankId { get; } = Guid.NewGuid();
    public Guid AccountId { get; } = Guid.NewGuid();
    public Guid AdvanceAccountId { get; } = Guid.NewGuid();
    public Guid ServiceItemId { get; } = Guid.NewGuid();
    public Guid SalesItemId { get; } = Guid.NewGuid();
    public Guid OrderId { get; } = Guid.NewGuid();
    public Guid TaskId { get; } = Guid.NewGuid();

    public FakeUser User { get; }
    public FakeClock Clock { get; } = new();
    public FakeRepository Repository { get; } = new();
    public FakeNumbers Numbers { get; } = new();
    public FakeTransaction Transaction { get; }
    public FakeOrders Orders { get; } = new();
    public FakeDossiers Dossiers { get; } = new();
    public FakeCustomers Customers { get; } = new();
    public FakeAddresses Addresses { get; } = new();
    public FakeItems Items { get; } = new();
    public FakeFinance Finance { get; } = new();
    public FakeOrganisation Organisation { get; }
    public FakeFeedback Feedback { get; } = new();
    public FakeRent Rent { get; } = new();
    public FakeReadStore ReadStore { get; } = new();
    public FakePdfArchive PdfArchive { get; } = new();
    public InvoiceSettings Settings { get; set; } = InvoiceSettings.Default;

    public InvoiceWorld()
    {
        User = new FakeUser(UserId, InvoicePermissions.View, InvoicePermissions.Edit, InvoicePermissions.Delete);
        Transaction = new FakeTransaction(Numbers);
        Organisation = new FakeOrganisation { CurrentUser = new InvoiceUser(UserId, DepartmentId, false, false) };

        Dossiers.Items.Add(new InvoiceDossier(DossierId, 2601234, "Umzug Muster", DepartmentId, BranchId, CustomerId, new BusinessResponsibles(UserId, null, null), false, null, false));
        Customers.Items.Add(Customer());
        Addresses.Items.Add(new InvoiceAddress(AddressId, 4711, "Muster AG", ["Muster AG", "Beispielweg 1", "9999 Musterhausen"], "Beispielweg 1", "9999", "Musterhausen", "CH", "de", "rechnung@example.test", true, false, []));
        Finance.BaseCurrency = new InvoiceCurrency(ChfId, "CHF", true);
        Finance.Rates[ChfId] = new InvoiceRate(ChfId, "CHF", true, 1m, true);
        Finance.Rates[EurId] = new InvoiceRate(EurId, "EUR", false, 0.9345m, true);
        Finance.VatRates.Add(new InvoiceVatRate(VatId, "MwSt. normal", "81", 8.1m));
        Finance.Accounts.Add(new InvoiceLedgerAccount(AccountId, "3400", "Dienstleistungsertrag", 1));
        Finance.Accounts.Add(new InvoiceLedgerAccount(AdvanceAccountId, "2030", "Akonto", 1));
        Finance.Banks[BankId] = new InvoiceBankProfile(BankId, "Musterbank", BankIban, BankQrIban, "000123", 123456, null, null, "CHF", false);
        Finance.DefaultBankId = BankId;
        Organisation.Departments.Add(new InvoiceDepartment(DepartmentId, 150, "Umzug", false, [new InvoiceBranch(BranchId, 3, "Privat")], new Dictionary<string, string>()));
        Organisation.Departments.Add(new InvoiceDepartment(OtherDepartmentId, 200, "Lager", false, [], new Dictionary<string, string>()));
        Organisation.Company = new InvoiceCompanyProfile("Muster Transporte AG", "Hauptstrasse", "1", "9999", "Musterhausen", "CHE-000.000.000 MWST", string.Empty, null, string.Empty, false, string.Empty, false);
        Organisation.Users.Add(new InvoiceUserContact(UserId, "Sachbearbeiterin Muster", "Disposition", "000 000 00 00", "sb@example.test", false, 77));
        Organisation.TypeTexts[1273] = new Dictionary<int, string> { [3] = "30 Tage netto", [8] = "Zahlbar sofort" };
        Items.Items.Add(new InvoiceItem(ServiceItemId, "1000", "Zügelmann", 1, PriceLineKind.Service, AccountId, true, false, false, false, true));
        Items.Items.Add(new InvoiceItem(SalesItemId, "2000", "Karton", 2, PriceLineKind.Sales, AccountId, true, false, false, false, true));
        Orders.Headers.Add(OrderHeader());
    }

    public InvoiceCustomer Customer(int accountProposal = 10, bool isBlocked = false, bool isActive = true) =>
        new(CustomerId, 20000001, "Muster AG", AddressId, null, null, 3, 0m, accountProposal, null, isActive, isBlocked, false);

    public InvoicingOrderHeader OrderHeader(Guid? currencyId = null, decimal rate = 1m, decimal discount = 0m, bool isFlatRate = false, int number = 30000001, Guid? orderId = null) =>
        new(orderId ?? OrderId, number, DossierId, null, null, CustomerId, "Ref. 4711", 3, 0, null, currencyId, rate, discount, 0m, 0m, 0m, isFlatRate, isFlatRate ? 1500m : 0m, 0m, false);

    public InvoiceComposer Composer => new(Customers, Addresses, Items, Finance, Orders, ReadStore, Repository, Settings, Clock);

    public InvoiceAccessGuard Guard => new(User, Dossiers, Customers);

    public InvoiceDraftWriter Writer => new(Repository, Transaction, Dossiers, Finance, Organisation, Orders, Composer, User, Clock, Feedback);

    public InvoiceFinalizer Finalizer => new(
        Repository,
        Transaction,
        Numbers,
        Guard,
        Dossiers,
        Addresses,
        Finance,
        Organisation,
        Orders,
        Rent,
        Composer,
        Settings,
        User,
        Clock,
        NullLogger<InvoiceFinalizer>.Instance,
        PdfArchive,
        Feedback,
        ReadStore);

    public InvoiceDtoFactory Factory => new(Guard, Customers, Dossiers, Organisation, Finance, Orders, ReadStore, User);

    public InvoiceHeaderProposer Proposer => new(Customers, Addresses, Finance, Organisation, Settings, User, Clock);

    public InvoiceHeaderInput Header() => new()
    {
        Kind = InvoiceKind.Invoice,
        DossierId = DossierId,
        DepartmentId = DepartmentId,
        BranchId = BranchId,
        ResponsibleUserId = UserId,
        CustomerId = CustomerId,
        InvoiceAddressId = AddressId,
        PeriodEndDate = Today,
        PaymentTermNumber = 3,
        CurrencyId = ChfId,
        VatCodeId = VatId,
        BankId = BankId,
        PaymentSlipKind = PaymentSlipKind.Qr,
    };

    public InvoiceLineInput ManualLine(Guid itemId, decimal quantity, decimal price, decimal factor = 0m, decimal discount = 0m) => new()
    {
        Origin = InvoiceLineOrigin.Manual,
        ItemId = itemId,
        Quantity = quantity,
        Factor = factor,
        UnitPrice = price,
        DiscountPercent = discount,
        VatCodeId = VatId,
    };

    public InvoiceLineInput OrderLine(Guid positionId, Guid itemId, decimal quantity, decimal price, PriceLineKind kind = PriceLineKind.Sales) => new()
    {
        Origin = InvoiceLineOrigin.OrderPosition,
        OrderId = OrderId,
        OrderNumber = 30000001,
        OrderTaskId = TaskId,
        DocumentNumber = 1,
        OrderPositionId = positionId,
        ItemId = itemId,
        Kind = kind,
        Quantity = quantity,
        UnitPrice = price,
        VatCodeId = VatId,
        ServiceDate = Today,
    };

    public BillablePosition Position(
        Guid itemId,
        PriceLineKind kind,
        int status = 30,
        decimal quantity = 1m,
        decimal delivered = 0m,
        decimal factor = 0m,
        decimal price = 10m,
        Guid? taskId = null,
        int taskNumber = 1,
        Guid? orderId = null,
        int orderNumber = 30000001,
        Guid? invoiceId = null,
        string itemNumber = "9000") =>
        new(Guid.NewGuid(), orderId ?? OrderId, orderNumber, taskId ?? TaskId, taskNumber, Today.AddDays(-3), itemId, itemNumber, 1, kind, true, false, quantity, delivered, factor, price, price, 0m, status, invoiceId);

    public async Task<InvoiceSavedDto> SaveAsync(InvoiceHeaderInput? header = null, params InvoiceLineInput[] lines)
    {
        var saved = await Writer.SaveAsync(new InvoiceDraftRequest(null, null, header ?? Header(), lines, []), CancellationToken.None);
        saved.IsSuccess.Should().BeTrue(string.Join("; ", saved.Errors.Select(error => error.Message)));
        return saved.Value;
    }

    public async Task<InvoiceDocument> SaveAndFinalizeAsync(InvoiceHeaderInput? header = null, params InvoiceLineInput[] lines)
    {
        var saved = await SaveAsync(header, lines);
        var finalized = await Finalizer.FinalizeAsync(saved.Id, 0, CancellationToken.None);
        finalized.IsSuccess.Should().BeTrue(string.Join("; ", finalized.Errors.Select(error => error.Message)));
        return Repository.Stored[InvoiceDocumentId.From(saved.Id)];
    }
}

internal sealed class FakeUser(Guid id, params string[] permissions) : ICurrentUser
{
    public HashSet<string> Granted { get; } = [.. permissions];

    public UserId? Id { get; } = new UserId(id);

    public string? UserName => "test";

    public TenantId? TenantId { get; } = Helios.Shared.Domain.Primitives.TenantId.New();

    public bool IsAuthenticated { get; set; } = true;

    public IReadOnlyCollection<string> Permissions => Granted;

    public bool HasPermission(string permission) => Granted.Contains(permission);
}

internal sealed class FakeClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today { get; set; } = InvoiceWorld.Today;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Rechnungen im Speicher; zählt, was hinzugefügt und gelöscht wurde.</summary>
internal sealed class FakeRepository : IInvoiceRepository
{
    public Dictionary<InvoiceDocumentId, InvoiceDocument> Stored { get; } = [];

    public List<InvoiceDocumentId> Added { get; } = [];

    public List<InvoiceDocumentId> Removed { get; } = [];

    public Task<InvoiceDocument?> GetByIdAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Stored.GetValueOrDefault(id));

    public Task AddAsync(InvoiceDocument entity, CancellationToken cancellationToken = default)
    {
        Stored[entity.Id] = entity;
        Added.Add(entity.Id);
        return Task.CompletedTask;
    }

    public void Update(InvoiceDocument entity) => Stored[entity.Id] = entity;

    public void Remove(InvoiceDocument entity)
    {
        // Wie die Persistenz: Das Aggregat lehnt Status 40 und 45 ab.
        entity.MarkDeleted();
        Stored.Remove(entity.Id);
        Removed.Add(entity.Id);
    }

    public Task<bool> ExistsAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Stored.ContainsKey(id));

    public Task<InvoiceDocument?> GetWithLinesAsync(InvoiceDocumentId id, CancellationToken ct = default) =>
        Task.FromResult(Stored.GetValueOrDefault(id));

    public Task<IReadOnlyList<InvoiceDocument>> ListDraftsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InvoiceDocument>>([.. Stored.Values.Where(invoice => invoice.IsDraft)]);

    public Task<IReadOnlyList<InvoiceDocument>> ListFinalizedSinceAsync(DateTimeOffset since, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InvoiceDocument>>([.. Stored.Values.Where(invoice => invoice.IsFinal && invoice.FinalizedAt >= since)]);

    public Task<IReadOnlyList<InvoiceDocument>> ListWithLinesAsync(IReadOnlyCollection<InvoiceDocumentId> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InvoiceDocument>>([.. Stored.Values.Where(invoice => ids.Contains(invoice.Id))]);

    public Task<IReadOnlyList<InvoiceJournalEntry>> ListJournalAsync(InvoiceDocumentId id, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InvoiceJournalEntry>>([.. Stored.GetValueOrDefault(id)?.Journal ?? []]);

    public Task<InvoiceDocument?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default) =>
        Task.FromResult(Stored.Values.FirstOrDefault(invoice => invoice.LegacyId == legacyId));
}

/// <summary>Zähler wie in der Datenbank: Eine Nummer gilt erst mit dem Abschluss der Transaktion als vergeben.</summary>
internal sealed class FakeNumbers : IInvoiceNumberAllocator
{
    public long Committed { get; set; } = 1256964;

    public long? Pending { get; private set; }

    public Task<long> NextAsync(CancellationToken ct = default)
    {
        Pending = (Pending ?? Committed) + 1;
        return Task.FromResult(Pending.Value);
    }

    public void Commit()
    {
        Committed = Pending ?? Committed;
        Pending = null;
    }

    public void Rollback() => Pending = null;
}

internal sealed class FakeTransaction(FakeNumbers numbers) : IInvoiceFinalizeTransaction
{
    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public async Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct)
    {
        var result = await work(ct);
        if (result.IsFailed)
        {
            Rollbacks++;
            numbers.Rollback();
        }
        else
        {
            Commits++;
            numbers.Commit();
        }

        return result;
    }
}

internal sealed record SyncCall(Guid InvoiceId, IReadOnlyCollection<Guid> Reserve, IReadOnlyCollection<Guid> Release, int Status);

internal sealed record MarkCall(Guid InvoiceId, IReadOnlyCollection<Guid> PositionIds, int Status);

/// <summary>Attrappe des Auftrags: liefert Etappen und Positionen und zeichnet jeden Schreibaufruf auf.</summary>
internal sealed class FakeOrders : IInvoiceOrderGateway
{
    public bool IsAvailable { get; set; } = true;

    public List<BillableTask> Tasks { get; } = [];

    public List<BillablePosition> Positions { get; } = [];

    public List<InvoicingOrderHeader> Headers { get; } = [];

    public List<Guid> DraftReferences { get; } = [];

    public List<Guid> DossierIdsForCriteria { get; } = [];

    public List<SyncCall> SyncCalls { get; } = [];

    public List<MarkCall> MarkCalls { get; } = [];

    public List<Guid> ReleaseCalls { get; } = [];

    public List<(Guid InvoiceId, IReadOnlyCollection<Guid> TaskIds)> CloseCalls { get; } = [];

    public List<InvoiceOrderCriteria> CriteriaCalls { get; } = [];

    public Result SyncResult { get; set; } = Result.Ok();

    public Result MarkResult { get; set; } = Result.Ok();

    public Result ReleaseResult { get; set; } = Result.Ok();

    /// <summary>Stand des Auftrags: Bezug und Status je Position, wie die Schreibaufrufe ihn hinterlassen.</summary>
    public Dictionary<Guid, (Guid InvoiceId, int Status)> Links { get; } = [];

    /// <summary>Freigaben durch eine Storno-Gutschrift (Reg. C-065): stornierte Rechnung und Positionen.</summary>
    public List<(Guid SourceInvoiceId, IReadOnlyCollection<Guid> PositionIds)> CreditReleaseCalls { get; } = [];

    /// <summary>Etappen und Positionen, die nicht zum Dossier gehören (Prüfung beim Speichern).</summary>
    public HashSet<Guid> ForeignIds { get; } = [];

    /// <summary>Bezüge, deren Position innerhalb der Schonfrist geändert wurde.</summary>
    public HashSet<Guid> FreshDraftReferences { get; } = [];

    /// <summary>Letzte Änderung je Position, wie der Auftrag sie meldet; ohne Eintrag nie geändert.</summary>
    public Dictionary<Guid, DateTimeOffset> PositionModifiedAt { get; } = [];

    /// <summary>Die Schonfristen der Abfragen nach Bezügen auf Entwürfe.</summary>
    public List<DateTimeOffset> DraftReferenceCutoffs { get; } = [];

    /// <summary>Ausnahme, die die Nachmeldung wirft (z. B. ein Versionskonflikt im Auftrag); leer = keine.</summary>
    public Exception? MarkException { get; set; }

    public int WriteCalls => SyncCalls.Count + MarkCalls.Count + ReleaseCalls.Count + CloseCalls.Count;

    public Task<Result<IReadOnlyList<BillableTask>>> ListBillableTasksAsync(Guid dossierId, Guid? orderId, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<BillableTask>>([.. Tasks.Where(task => orderId is null || task.OrderId == orderId)]));

    public Task<Result<IReadOnlyList<BillablePosition>>> GetBillablePositionsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<BillablePosition>>([.. Positions.Where(position => taskIds.Contains(position.TaskId))]));

    public Task<IReadOnlyList<InvoicingOrderHeader>> GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoicingOrderHeader>>([.. Headers.Where(header => orderIds.Contains(header.OrderId))]);

    public Task<Result> SyncAsync(Guid invoiceId, IReadOnlyCollection<Guid> reserve, IReadOnlyCollection<Guid> release, int status, CancellationToken cancellationToken)
    {
        SyncCalls.Add(new SyncCall(invoiceId, reserve, release, status));
        if (SyncResult.IsSuccess)
        {
            foreach (var id in reserve)
            {
                Links[id] = (invoiceId, Links.TryGetValue(id, out var link) && link.InvoiceId == invoiceId ? Math.Max(link.Status, status) : status);
            }

            foreach (var id in release.Where(id => Links.TryGetValue(id, out var link) && link.InvoiceId == invoiceId && link.Status == InvoiceStatus.Draft))
            {
                Links.Remove(id);
            }
        }

        return Task.FromResult(SyncResult);
    }

    public Task<Result> MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status, CancellationToken cancellationToken)
    {
        MarkCalls.Add(new MarkCall(invoiceId, positionIds, status));
        if (MarkException is not null)
        {
            throw MarkException;
        }

        if (MarkResult.IsSuccess)
        {
            foreach (var id in positionIds)
            {
                Links[id] = (invoiceId, status);
            }
        }

        return Task.FromResult(MarkResult);
    }

    public Task<Result> ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        ReleaseCalls.Add(invoiceId);
        if (ReleaseResult.IsSuccess)
        {
            foreach (var id in Links.Where(entry => entry.Value.InvoiceId == invoiceId && entry.Value.Status == InvoiceStatus.Draft).Select(entry => entry.Key).ToList())
            {
                Links.Remove(id);
            }
        }

        return Task.FromResult(ReleaseResult);
    }

    /// <remarks>
    /// Im Auftrag ist die Storno-Freigabe ein Abgleich ohne Besetzung (<c>SyncInvoicePositions</c> mit
    /// «auch abgeschlossene freigeben»); die Attrappe führt sie deshalb auch unter <see cref="SyncCalls"/>.
    /// </remarks>
    public Task<Result> ReleaseCreditedAsync(Guid sourceInvoiceId, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        CreditReleaseCalls.Add((sourceInvoiceId, positionIds));
        SyncCalls.Add(new SyncCall(sourceInvoiceId, [], positionIds, InvoiceStatus.Draft));
        if (SyncResult.IsSuccess)
        {
            foreach (var id in positionIds.Where(id => Links.TryGetValue(id, out var link) && link.InvoiceId == sourceInvoiceId))
            {
                Links.Remove(id);
            }
        }

        return Task.FromResult(SyncResult);
    }

    public Task<Result<IReadOnlyList<InvoicePositionLink>>> ListInvoicePositionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<InvoicePositionLink>>(
        [
            .. Links
                .Where(entry => entry.Value.InvoiceId == invoiceId)
                .Select(entry => new InvoicePositionLink(entry.Key, entry.Value.Status, PositionModifiedAt.TryGetValue(entry.Key, out var modifiedAt) ? modifiedAt : null)),
        ]));

    public Task<Result<InvoiceOrderScope>> CheckScopeAsync(Guid dossierId, IReadOnlyCollection<Guid> taskIds, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(new InvoiceOrderScope([.. taskIds.Where(ForeignIds.Contains)], [.. positionIds.Where(ForeignIds.Contains)])));

    public Task<Result> MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId, CancellationToken cancellationToken)
    {
        CloseCalls.Add((invoiceId, taskIds));
        return Task.FromResult(Result.Ok());
    }

    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(DraftReferences);

    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken)
    {
        DraftReferenceCutoffs.Add(modifiedBefore);
        return Task.FromResult<IReadOnlyList<Guid>>([.. DraftReferences.Where(id => !FreshDraftReferences.Contains(id))]);
    }

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit, CancellationToken cancellationToken)
    {
        CriteriaCalls.Add(criteria);
        return Task.FromResult<IReadOnlyList<Guid>>(DossierIdsForCriteria);
    }
}

internal sealed class FakeDossiers : IInvoiceDossierDirectory
{
    public bool IsAvailable { get; set; } = true;

    public List<InvoiceDossier> Items { get; } = [];

    public Task<InvoiceDossier?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(dossier => dossier.Id == dossierId));

    public Task<IReadOnlyList<InvoiceDossier>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceDossier>>([.. Items.Where(dossier => ids.Contains(dossier.Id))]);
}

internal sealed class FakeCustomers : IInvoiceCustomerDirectory
{
    public bool IsAvailable { get; set; } = true;

    public List<InvoiceCustomer> Items { get; } = [];

    public Task<InvoiceCustomer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(customer => customer.Id == id));

    public Task<IReadOnlyList<InvoiceCustomer>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceCustomer>>([.. Items.Where(customer => ids.Contains(customer.Id))]);
}

internal sealed class FakeAddresses : IInvoiceAddressBook
{
    public bool IsAvailable { get; set; } = true;

    public List<InvoiceAddress> Items { get; } = [];

    public Task<IReadOnlyList<InvoiceAddress>> GetManyAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceAddress>>([.. Items.Where(address => addressIds.Contains(address.Id))]);
}

internal sealed class FakeItems : IInvoiceItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public List<InvoiceItem> Items { get; } = [];

    public Dictionary<Guid, decimal> ListPrices { get; } = [];

    public List<InvoicePriceRequest> PriceRequests { get; } = [];

    public Task<IReadOnlyList<InvoiceItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceItem>>([.. Items.Where(item => itemIds.Contains(item.Id))]);

    public Task<decimal?> FindPriceAsync(InvoicePriceRequest request, CancellationToken cancellationToken)
    {
        PriceRequests.Add(request);
        return Task.FromResult(ListPrices.TryGetValue(request.ItemId, out var price) ? price : (decimal?)null);
    }

    public Task<IReadOnlyList<InvoiceItem>> FindByNumbersAsync(IReadOnlyCollection<string> itemNumbers, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceItem>>([.. Items.Where(item => itemNumbers.Contains(item.Number))]);
}

internal sealed class FakeFinance : IInvoiceFinance
{
    public bool IsAvailable { get; set; } = true;

    public InvoiceCurrency? BaseCurrency { get; set; }

    public Dictionary<Guid, InvoiceRate> Rates { get; } = [];

    public List<InvoiceVatRate> VatRates { get; } = [];

    /// <summary>Sätze, die nur an bestimmten Stichtagen gelten (Code, Datum) → Satz.</summary>
    public Dictionary<(Guid VatCodeId, DateOnly Date), decimal?> RatesOnDate { get; } = [];

    public List<InvoiceLedgerAccount> Accounts { get; } = [];

    public Dictionary<Guid, InvoiceBankProfile> Banks { get; } = [];

    public Guid? DefaultBankId { get; set; }

    public List<Guid?> DefaultBankRequests { get; } = [];

    public Task<InvoiceCurrency?> GetBaseCurrencyAsync(CancellationToken cancellationToken) => Task.FromResult(BaseCurrency);

    public Task<InvoiceRate?> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Rates.GetValueOrDefault(currencyId));

    public Task<IReadOnlyList<InvoiceVatRate>> ListVatRatesAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceVatRate>>(
        [
            .. VatRates.Select(vat => RatesOnDate.TryGetValue((vat.VatCodeId, date), out var rate) ? vat with { RatePercent = rate } : vat),
        ]);

    public Task<IReadOnlyList<InvoiceLedgerAccount>> GetLedgerAccountsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceLedgerAccount>>([.. Accounts.Where(account => ids.Contains(account.Id))]);

    public Task<Guid?> GetDefaultBankAsync(Guid? currencyId, CancellationToken cancellationToken)
    {
        DefaultBankRequests.Add(currencyId);
        return Task.FromResult(DefaultBankId);
    }

    public Task<InvoiceBankProfile?> GetBankPaymentProfileAsync(Guid bankId, CancellationToken cancellationToken) =>
        Task.FromResult(Banks.GetValueOrDefault(bankId));
}

internal sealed class FakeOrganisation : IInvoiceOrganisation
{
    public bool IsAvailable { get; set; } = true;

    public InvoiceCompanyProfile? Company { get; set; }

    public List<InvoiceDepartment> Departments { get; } = [];

    public List<InvoiceUserContact> Users { get; } = [];

    public InvoiceUser CurrentUser { get; set; } = new(Guid.Empty, null, false, false);

    public Dictionary<int, Dictionary<int, string>> TypeTexts { get; } = [];

    public Task<InvoiceCompanyProfile?> GetCompanyProfileAsync(CancellationToken cancellationToken) => Task.FromResult(Company);

    public Task<IReadOnlyList<InvoiceDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceDepartment>>(Departments);

    public Task<IReadOnlyList<InvoiceUserContact>> GetUserContactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceUserContact>>([.. Users.Where(user => ids.Contains(user.Id))]);

    public Task<InvoiceUser> GetCurrentUserAsync(CancellationToken cancellationToken) => Task.FromResult(CurrentUser);

    public Task<IReadOnlyDictionary<int, string>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, string>>(TypeTexts.GetValueOrDefault(groupKey) ?? new Dictionary<int, string>());
}

internal sealed class FakeFeedback : IInvoiceFeedbackSource
{
    public bool IsAvailable { get; set; } = true;

    public List<FeedbackLine> Lines { get; } = [];

    /// <summary>Funktion und Artikel je Etappe (Schlüssel für «verrechnet»); ohne Eintrag hat eine Zeile keine Funktion.</summary>
    public List<FeedbackFunctionItem> FunctionItems { get; } = [];

    public int Calls { get; private set; }

    /// <summary>Stand der Rückmeldung: an welcher Rechnung die Ist-Zeilen einer Funktion hängen.</summary>
    public Dictionary<FeedbackFunction, (Guid InvoiceId, int Status)> Invoiced { get; } = [];

    public List<(Guid InvoiceId, IReadOnlyCollection<FeedbackFunction> Functions, int Status)> MarkCalls { get; } = [];

    public List<(Guid InvoiceId, IReadOnlyCollection<FeedbackFunction>? Functions)> ReleaseCalls { get; } = [];

    public Result MarkResult { get; set; } = Result.Ok();

    /// <summary>
    /// Wie der Auftrag: Zeilen der Etappen, deren Ist-Zeilen frei sind oder an <paramref name="forInvoiceId"/> hängen.
    /// </summary>
    public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<FeedbackLine>>(
        [
            .. Lines.Where(line => taskIds.Contains(line.TaskId)
                && FunctionItems
                    .Where(item => item.TaskId == line.TaskId && item.ItemId == line.ItemId)
                    .All(item => IsOpenFor(new FeedbackFunction(item.TaskId, item.FunctionId), forInvoiceId))),
        ]);
    }

    public Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackFunctionItem>>(
        [
            .. FunctionItems.Where(item => taskIds.Contains(item.TaskId) && IsOpenFor(new FeedbackFunction(item.TaskId, item.FunctionId), forInvoiceId)),
        ]);

    public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        GetServiceLinesAsync(taskIds, null, cancellationToken);

    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<FeedbackFunction>>([.. Invoiced.Where(entry => entry.Value.InvoiceId == invoiceId).Select(entry => entry.Key)]));

    /// <summary>Letzte Änderung der Ist-Zeilen je Funktion, wie die Rückmeldung sie meldet; ohne Eintrag nie geändert.</summary>
    public Dictionary<FeedbackFunction, DateTimeOffset> ModifiedAt { get; } = [];

    /// <summary>Die Schonfristen der Abfragen nach verrechneten Funktionen.</summary>
    public List<DateTimeOffset> InvoicedCutoffs { get; } = [];

    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken)
    {
        InvoicedCutoffs.Add(modifiedBefore);
        return Task.FromResult(Result.Ok<IReadOnlyList<FeedbackFunction>>(
        [
            .. Invoiced
                .Where(entry => entry.Value.InvoiceId == invoiceId && !(ModifiedAt.TryGetValue(entry.Key, out var modifiedAt) && modifiedAt >= modifiedBefore))
                .Select(entry => entry.Key),
        ]));
    }

    /// <summary>Wie die Rückmeldung: Funktion und Artikel der Ist-Zeilen, die an einer anderen Rechnung hängen.</summary>
    public Task<IReadOnlyList<FeedbackFunctionItem>> ListTakenFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackFunctionItem>>(
        [
            .. FunctionItems.Where(item => taskIds.Contains(item.TaskId)
                && Invoiced.TryGetValue(new FeedbackFunction(item.TaskId, item.FunctionId), out var at)
                && at.InvoiceId != exceptInvoiceId),
        ]);

    public Task<Result> MarkInvoicedAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction> functions, int status, CancellationToken cancellationToken)
    {
        MarkCalls.Add((invoiceId, functions, status));
        if (MarkResult.IsSuccess)
        {
            foreach (var function in functions.Where(function => !Invoiced.TryGetValue(function, out var at) || at.InvoiceId == invoiceId))
            {
                Invoiced[function] = (invoiceId, status);
            }
        }

        return Task.FromResult(MarkResult);
    }

    /// <summary>Die Ist-Zeilen sind frei oder hängen an dieser Rechnung.</summary>
    private bool IsOpenFor(FeedbackFunction function, Guid? invoiceId) =>
        !Invoiced.TryGetValue(function, out var at) || at.InvoiceId == invoiceId;

    public Task<Result> ReleaseAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction>? functions, CancellationToken cancellationToken)
    {
        ReleaseCalls.Add((invoiceId, functions));
        foreach (var function in Invoiced.Where(entry => entry.Value.InvoiceId == invoiceId && (functions is null || functions.Contains(entry.Key))).Select(entry => entry.Key).ToList())
        {
            Invoiced.Remove(function);
        }

        return Task.FromResult(Result.Ok());
    }
}

internal sealed class FakeRent : IInvoiceRentSource
{
    public bool IsAvailable { get; set; }

    public List<RentPeriodLine> Periods { get; } = [];

    public List<(Guid InvoiceId, IReadOnlyCollection<InvoicedRentPeriod> Periods)> Confirmations { get; } = [];

    public Result ConfirmResult { get; set; } = Result.Ok();

    public Task<IReadOnlyList<RentPeriodLine>> ListOpenPeriodsAsync(Guid dossierId, IReadOnlyCollection<Guid>? orderIds, DateOnly periodEnd, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentPeriodLine>>(Periods);

    public Task<Result> ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods, CancellationToken cancellationToken)
    {
        Confirmations.Add((invoiceId, periods));
        return Task.FromResult(ConfirmResult);
    }

    public Task<bool?> HasOpenRentItemsAsync(Guid dossierId, CancellationToken cancellationToken) => Task.FromResult<bool?>(null);

    /// <summary>Freigaben von Storno-Gutschriften (Reg. C-092, Paket ST): stornierte Rechnung und Perioden.</summary>
    public List<(Guid InvoiceId, IReadOnlyCollection<ReleasedRentPeriod> Periods)> Releases { get; } = [];

    public Result<RentReleaseOutcome> ReleaseResult { get; set; } = Result.Ok(RentReleaseOutcome.None);

    public Task<Result<RentReleaseOutcome>> ReleaseCreditedAsync(Guid invoiceId, IReadOnlyCollection<ReleasedRentPeriod> periods, CancellationToken cancellationToken)
    {
        Releases.Add((invoiceId, periods));
        return Task.FromResult(ReleaseResult);
    }
}

/// <summary>Lesesicht im Speicher: liefert, was der Test hineinlegt, und merkt sich den letzten Filter.</summary>
internal sealed class FakeReadStore : IInvoiceReadStore
{
    public List<InvoiceListRow> ListRows { get; } = [];

    public List<InvoiceSummaryRow> Summaries { get; } = [];

    public List<AdvanceInvoiceRow> Advances { get; } = [];

    public InvoiceSearchFilter? LastFilter { get; private set; }

    public int SearchCalls { get; private set; }

    public HashSet<(InvoiceReferenceKind Kind, Guid Id)> References { get; } = [];

    public Task<PagedResult<InvoiceListRow>> SearchAsync(InvoiceSearchFilter filter, int page, int pageSize, CancellationToken ct)
    {
        LastFilter = filter;
        SearchCalls++;
        return Task.FromResult(PagedResult<InvoiceListRow>.Create(ListRows, page, pageSize, ListRows.Count));
    }

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListByDossierAsync(Guid dossierId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceSummaryRow>>([.. Summaries.Where(row => row.DossierId == dossierId)]);

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListByOrderAsync(Guid orderId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceSummaryRow>>(Summaries);

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceSummaryRow>>([.. Summaries.Where(row => ids.Contains(row.Id))]);

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListBySeriesRunAsync(Guid seriesRunId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceSummaryRow>>([.. Summaries.Where(row => row.SeriesRunId == seriesRunId)]);

    public Task<DossierInvoiceFactsRow> GetDossierFactsAsync(Guid dossierId, CancellationToken ct) =>
        Task.FromResult(new DossierInvoiceFactsRow(
            Summaries.Count(row => row.DossierId == dossierId),
            Summaries.Count(row => row.DossierId == dossierId && row.Status == InvoiceStatus.Draft),
            Summaries.Where(row => row.DossierId == dossierId).Select(row => (DateOnly?)row.InvoiceDate).Max()));

    public Task<IReadOnlyList<Guid>> FindDossierIdsByNumberAsync(long? from, long? to, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(
        [
            .. Summaries.Where(row => row.Number >= (from ?? long.MinValue) && row.Number <= (to ?? long.MaxValue)).Select(row => row.DossierId).Distinct().Take(limit),
        ]);

    public Task<IReadOnlyList<AdvanceInvoiceRow>> ListAdvanceInvoicesAsync(Guid dossierId, Guid customerId, Guid? exceptInvoiceId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AdvanceInvoiceRow>>(Advances);

    public Task<bool> IsReferencedAsync(InvoiceReferenceKind kind, Guid id, CancellationToken ct) =>
        Task.FromResult(References.Contains((kind, id)));

    public Task<PagedResult<LedgerExportRow>> ListLedgerExportsAsync(LedgerExportState? state, int page, int pageSize, CancellationToken ct) =>
        Task.FromResult(PagedResult<LedgerExportRow>.Empty(page, pageSize));

    public static InvoiceSummaryRow Summary(Guid id, Guid dossierId, int status, long? number = null, DateOnly? date = null) =>
        new(id, number, InvoiceKind.Invoice, status, date ?? InvoiceWorld.Today, date ?? InvoiceWorld.Today, dossierId, null, Guid.NewGuid(), null, null, Guid.NewGuid(), Guid.NewGuid(), 100m, 100m, 0m, false, null, false, LedgerExportState.NotRequired, 1);
}

/// <summary>Attrappe der Ablage des PDF (Paket R4): zeichnet auf, welche Rechnung abgelegt werden sollte.</summary>
internal sealed class FakePdfArchive : IInvoicePdfArchive
{
    public List<Guid> Archived { get; } = [];

    /// <summary>Ergebnis der Ablage; ohne Angabe gelingt sie ohne Hinweis.</summary>
    public Result<InvoicePdf>? ArchiveResult { get; set; }

    public Task<Result<InvoicePdf>> GetAsync(Guid id, Guid? templateId, bool asCopy, CancellationToken ct) =>
        Task.FromResult(Result.Ok(new InvoicePdf([1, 2, 3], "Rechnung.pdf", 1, [])));

    public Task<Result<InvoicePdf>> EnsureArchivedAsync(Guid id, CancellationToken ct)
    {
        Archived.Add(id);
        return Task.FromResult(ArchiveResult ?? Result.Ok(new InvoicePdf([1, 2, 3], "Rechnung.pdf", 2, [])));
    }
}
