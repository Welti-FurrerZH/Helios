using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Kleine Welt für die Tests der Serienfakturierung: ein Dossier mit drei Aufträgen, das Mietkonto
/// als Port (offene Mietperioden je Auftrag), die Stammdaten über die Ports der Rechnung und die
/// Einzelrechnung als <see cref="FakeSeriesActions"/> mit dem echten Rechenkern der Rechnung.
/// Alle Namen sind erfunden.
/// </summary>
internal sealed class SeriesTestWorld
{
    public static readonly DateOnly Today = new(2026, 11, 26);
    public static readonly DateOnly PeriodEnd = new(2026, 12, 31);

    public Guid DossierId { get; } = Guid.NewGuid();
    public Guid DepartmentId { get; } = Guid.NewGuid();
    public Guid VatCodeId { get; } = Guid.NewGuid();
    public Guid InternalVatCodeId { get; } = Guid.NewGuid();
    public Guid UserId { get; } = Guid.NewGuid();
    public Guid BankId { get; } = Guid.NewGuid();
    public Guid BaseCurrencyId { get; } = Guid.NewGuid();
    public Guid LedgerAccountId { get; } = Guid.NewGuid();

    public IInvoiceRentSource Rent { get; } = Substitute.For<IInvoiceRentSource>();
    public IInvoiceOrderGateway Orders { get; } = Substitute.For<IInvoiceOrderGateway>();
    public ISeriesOrderPositionSource OrderPositions { get; } = Substitute.For<ISeriesOrderPositionSource>();
    public IInvoiceDossierDirectory Dossiers { get; } = Substitute.For<IInvoiceDossierDirectory>();
    public IInvoiceCustomerDirectory Customers { get; } = Substitute.For<IInvoiceCustomerDirectory>();
    public IInvoiceAddressBook Addresses { get; } = Substitute.For<IInvoiceAddressBook>();
    public IInvoiceItemCatalog Items { get; } = Substitute.For<IInvoiceItemCatalog>();
    public IInvoiceFinance Finance { get; } = Substitute.For<IInvoiceFinance>();
    public IInvoiceOrganisation Organisation { get; } = Substitute.For<IInvoiceOrganisation>();
    public IInvoiceReadStore ReadStore { get; } = Substitute.For<IInvoiceReadStore>();
    public IInvoiceRepository Documents { get; } = Substitute.For<IInvoiceRepository>();
    public IInvoiceSeriesRunRepository Runs { get; } = Substitute.For<IInvoiceSeriesRunRepository>();
    public ISeriesRunCheckpoint Checkpoint { get; } = Substitute.For<ISeriesRunCheckpoint>();
    public ICurrentUser User { get; } = Substitute.For<ICurrentUser>();
    public IDateTimeProvider Clock { get; } = Substitute.For<IDateTimeProvider>();
    public FakeSeriesActions Actions { get; } = new();
    public InvoiceSettings Settings { get; set; } = InvoiceSettings.Default;

    public List<InvoicingOrderHeader> OrderHeaders { get; } = [];
    public List<InvoiceCustomer> CustomerList { get; } = [];
    public List<InvoiceAddress> AddressList { get; } = [];
    public List<InvoiceItem> ItemList { get; } = [];
    public List<RentPeriodLine> OpenPeriods { get; } = [];
    public List<InvoiceDossier> DossierList { get; } = [];
    public List<BillablePosition> Positions { get; } = [];

    /// <summary>Der Lauf, den das Repository kennt (nach dem ersten Speichern).</summary>
    public InvoiceSeriesRun? StoredRun { get; set; }

    public SeriesTestWorld()
    {
        User.HasPermission(InvoicePermissions.SeriesEdit).Returns(true);
        User.HasPermission(InvoicePermissions.SeriesView).Returns(true);
        User.HasPermission(InvoicePermissions.Edit).Returns(true);
        User.HasPermission(InvoicePermissions.View).Returns(true);
        Clock.Today.Returns(Today);
        Clock.UtcNow.Returns(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero));
        Checkpoint.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok());

        Rent.IsAvailable.Returns(true);
        Rent.ListOpenPeriodsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<RentPeriodLine>)[.. OpenPeriods.Where(period => call.ArgAt<IReadOnlyCollection<Guid>?>(1) is not { } only || only.Contains(period.OrderId))]);

        DossierList.Add(new InvoiceDossier(DossierId, 1_500_001, "Lagerkunde Nord", DepartmentId, null, null, new BusinessResponsibles(null, null, null), false, null, false));
        Dossiers.IsAvailable.Returns(true);
        Dossiers.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => DossierList.FirstOrDefault(dossier => dossier.Id == call.Arg<Guid>()));
        Dossiers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceDossier>)[.. DossierList.Where(dossier => call.Arg<IReadOnlyCollection<Guid>>().Contains(dossier.Id))]);

        Orders.IsAvailable.Returns(true);
        Orders.GetOrderHeadersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoicingOrderHeader>)[.. OrderHeaders.Where(order => call.Arg<IReadOnlyCollection<Guid>>().Contains(order.OrderId))]);
        // Wie der Auftrag (R-11): fakturierbar sind nur Positionen bis Status 34.
        Orders.GetBillablePositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<BillablePosition>>(
                [.. Positions.Where(position => position.Status <= 34 && call.Arg<IReadOnlyCollection<Guid>>().Contains(position.TaskId))]));

        // Die Positionen der Aufträge in jedem Status (Befund serie/B1, B2).
        OrderPositions.IsAvailable.Returns(true);
        OrderPositions.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var orderIds = call.Arg<IReadOnlyCollection<Guid>>();
                var positions = Positions.Where(position => orderIds.Contains(position.OrderId)).ToList();
                return Result.Ok(new SeriesOrderPositions(
                    [.. positions.DistinctBy(position => position.TaskId).Select(position => new SeriesOrderTask(position.TaskId, position.OrderId, position.TaskNumber))],
                    [.. positions.Select(position => new SeriesOrderPosition(position.PositionId, position.OrderId, position.TaskId, position.ItemId, position.Kind,
                        position.Quantity, position.UnitPrice, position.UnitPriceForeign, position.DiscountPercent))]));
            });

        Customers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceCustomer>)[.. CustomerList.Where(customer => call.Arg<IReadOnlyCollection<Guid>>().Contains(customer.Id))]);
        Addresses.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceAddress>)[.. AddressList.Where(address => call.Arg<IReadOnlyCollection<Guid>>().Contains(address.Id))]);
        Items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceItem>)[.. ItemList.Where(item => call.Arg<IReadOnlyCollection<Guid>>().Contains(item.Id))]);
        Items.FindPriceAsync(Arg.Any<InvoicePriceRequest>(), Arg.Any<CancellationToken>()).Returns(100m);

        Finance.GetBaseCurrencyAsync(Arg.Any<CancellationToken>()).Returns(new InvoiceCurrency(BaseCurrencyId, "CHF", true));
        Finance.GetDefaultBankAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(BankId);

        Organisation.GetCurrentUserAsync(Arg.Any<CancellationToken>()).Returns(new InvoiceUser(UserId, DepartmentId, false, false));
        Organisation.GetCompanyProfileAsync(Arg.Any<CancellationToken>()).Returns((InvoiceCompanyProfile?)null);
        Organisation.GetDepartmentsAsync(Arg.Any<CancellationToken>())
            .Returns([new InvoiceDepartment(DepartmentId, 150, "Lager", false, [], new Dictionary<string, string>())]);
        Organisation.GetTypeTextsAsync(SeriesRules.DeliveryTypeGroupKey, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, string> { [1] = "Post", [2] = "Mail" });
        Organisation.GetUserContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);

        ReadStore.ListByOrderAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        Documents.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>()).Returns([]);

        Runs.FindOpenAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => StoredRun is { State: InvoiceSeriesRunState.Open } run && run.DossierId == call.ArgAt<Guid>(0) && run.PeriodEndDate == call.ArgAt<DateOnly>(1) ? run : null);
        Runs.GetByIdAsync(Arg.Any<InvoiceSeriesRunId>(), Arg.Any<CancellationToken>())
            .Returns(call => StoredRun is { } run && run.Id == call.Arg<InvoiceSeriesRunId>() ? run : null);
        Runs.AddAsync(Arg.Do<InvoiceSeriesRun>(run => StoredRun = run), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    // ---- Stammdaten ---------------------------------------------------------------------------

    public InvoiceCustomer AddCustomer(int number, string name, int accountProposal = 0, bool isBlocked = false, decimal discount = 0m)
    {
        var address = new InvoiceAddress(Guid.NewGuid(), number, name, [name], "Musterweg 1", "8000", "Zürich", "CH", "de", string.Empty, true, false,
            [new InvoiceAddressContact(Guid.NewGuid(), 1, string.Empty, $"Kontakt {number}", string.Empty)]);
        AddressList.Add(address);
        var customer = new InvoiceCustomer(Guid.NewGuid(), number, name, address.Id, null, null, 30, discount, accountProposal, null, true, isBlocked, false);
        CustomerList.Add(customer);
        return customer;
    }

    public InvoicingOrderHeader AddOrder(int number, InvoiceCustomer? customer, int deliveryType = 1, decimal discount = 0m, Guid? sourceOrderId = null)
    {
        var order = new InvoicingOrderHeader(Guid.NewGuid(), number, DossierId, null, sourceOrderId, customer?.Id, $"Ref {number}", 0, deliveryType, null, null, 1m,
            discount, 0m, 0m, 0m, false, 0m, 0m, false);
        OrderHeaders.Add(order);
        return order;
    }

    public InvoiceItem AddItem(string number, bool isDiscountAllowed = true, bool isFlatPrice = false, bool isOverwritable = false, PriceLineKind kind = PriceLineKind.Rent, decimal minQuantity = 0m)
    {
        var item = new InvoiceItem(Guid.NewGuid(), number, $"Artikel {number}", 1, kind, LedgerAccountId, isDiscountAllowed, isFlatPrice, isOverwritable, false, true, minQuantity);
        ItemList.Add(item);
        return item;
    }

    public RentPeriodLine AddPeriod(InvoicingOrderHeader order, InvoiceItem item, decimal quantity = 2m, decimal period = 3m, int month = 10, Guid? taskId = null)
    {
        var line = new RentPeriodLine(order.OrderId, taskId, Guid.NewGuid(), item.Id, quantity, period, new DateOnly(2026, month, 1), new DateOnly(2026, 12, 31), false, false);
        OpenPeriods.Add(line);
        return line;
    }

    /// <summary>Eine Auftragsposition derselben Etappe und desselben Artikels wie eine Mietperiode (Preis und Rabatt, R-23, R-24).</summary>
    /// <param name="status">Status der Auftragsposition: 30 fakturierbar, 35/45 an einer Rechnung, 99 geschlossen.</param>
    public BillablePosition AddPosition(InvoicingOrderHeader order, Guid taskId, InvoiceItem item, decimal price, decimal priceForeign, decimal discount, int status = 30, decimal quantity = 2m, int taskNumber = 7)
    {
        var position = new BillablePosition(Guid.NewGuid(), order.OrderId, order.Number, taskId, taskNumber, new DateOnly(2026, 10, 1), item.Id, item.Number, 1, item.Kind,
            item.IsDiscountAllowed, item.IsFlatPrice, quantity, quantity, 3m, price, priceForeign, discount, status, status > 34 ? Guid.NewGuid() : null);
        Positions.Add(position);
        return position;
    }

    public SeriesRequest Request => new(DossierId, PeriodEnd, VatCodeId, null);

    public SeriesProposalBuilder Builder() =>
        new(Rent, Orders, OrderPositions, Dossiers, Customers, Addresses, Items, Finance, Organisation, ReadStore, Documents, Actions, Settings, Clock);

    public SeriesRunReader Reader() => new(Builder(), Actions, Rent, Orders, Dossiers, Addresses, Finance, Organisation);

    public static SeriesInvoiceInput Selected(Guid orderId) => new(orderId, null, null, true, null, null, null, null, null, (int)PaymentSlipKind.Qr, 0m, null);
}

/// <summary>
/// Die Einzelrechnung, wie die Serie sie sieht: speichert Entwürfe im Speicher, schliesst sie ab und
/// rechnet mit dem echten Rechenkern der Rechnung (<see cref="InvoiceAmounts"/>), Satz 8.1 %.
/// </summary>
internal sealed class FakeSeriesActions : ISeriesInvoiceActions
{
    public const decimal VatRate = 8.1m;

    private long _nextNumber = 1_256_000;

    /// <summary>Gespeicherte Rechnungen nach Id.</summary>
    public Dictionary<Guid, InvoiceDto> Stored { get; } = [];

    /// <summary>Jeder Aufruf von <see cref="SaveDraftAsync"/>, auch ein gescheiterter.</summary>
    public List<SeriesDraft> SaveCalls { get; } = [];

    public List<Guid> FinalizeCalls { get; } = [];
    public List<InvoiceCalculationInput> CalculateCalls { get; } = [];
    public List<(IReadOnlyList<Guid> Ids, bool AsCopy)> PdfCalls { get; } = [];
    public List<(Guid Id, bool AsCopy)> PrintedCalls { get; } = [];
    public List<Guid> MailCalls { get; } = [];
    public HashSet<Guid> Mailed { get; } = [];

    /// <summary>Aufträge, deren Rechnung sich nicht speichern lässt (Meldung).</summary>
    public Dictionary<Guid, string> SaveFailures { get; } = [];

    /// <summary>Nach dem Speichern dieses Auftrags bricht der Lauf ab (die Rechnung ist gespeichert, der Vermerk fehlt).</summary>
    public Guid? AbortAfterSavingOrder { get; set; }

    /// <summary>Rechnungen, die sich nicht abschliessen lassen (Meldung).</summary>
    public Dictionary<Guid, string> FinalizeFailures { get; } = [];

    /// <summary>E-Mail-Adresse je Rechnung; ohne Eintrag hat der Empfänger keine.</summary>
    public Dictionary<Guid, string> MailAddresses { get; } = [];

    public HashSet<Guid> MailCrashes { get; } = [];

    /// <summary>Wird nach jedem gelungenen Speichern aufgerufen (etwa: ein gleichzeitiger Lauf speichert dazwischen).</summary>
    public Action<SeriesDraft>? AfterSave { get; set; }

    public Task<InvoiceDto?> LoadAsync(Guid invoiceId, CancellationToken ct) => Task.FromResult(Stored.GetValueOrDefault(invoiceId));

    public Task<bool> WasMailedAsync(Guid invoiceId, CancellationToken ct) => Task.FromResult(Mailed.Contains(invoiceId));

    public Task<Result<InvoiceCalculationDto>> CalculateAsync(InvoiceCalculationInput input, CancellationToken ct)
    {
        CalculateCalls.Add(input);
        return Task.FromResult(Result.Ok(Calculate(input.Header, input.Lines)));
    }

    public Task<Result<InvoiceSavedDto>> SaveDraftAsync(SeriesDraft draft, CancellationToken ct)
    {
        SaveCalls.Add(draft);
        var orderId = draft.Lines.Select(line => line.OrderId).FirstOrDefault(id => id is not null) ?? Guid.Empty;
        if (SaveFailures.TryGetValue(orderId, out var message))
        {
            return Task.FromResult(Result.Fail<InvoiceSavedDto>(message));
        }

        var calculated = Calculate(draft.Header, draft.Lines);
        Stored[draft.InvoiceId] = new InvoiceDto
        {
            Id = draft.InvoiceId,
            Version = 1,
            Status = InvoiceStatus.Draft,
            Header = draft.Header,
            InvoiceDate = SeriesTestWorld.Today,
            IsSeries = true,
            SeriesRunId = draft.SeriesRunId,
            Lines = calculated.Lines,
            Totals = calculated.Totals,
            Names = new InvoiceNamesDto { CustomerName = $"Kunde der Rechnung {Stored.Count + 1}", CurrencyIsoCode = "CHF" },
        };
        if (AbortAfterSavingOrder == orderId)
        {
            AbortAfterSavingOrder = null;
            throw new OperationCanceledException("Abbruch nach dem Speichern der Rechnung.");
        }

        AfterSave?.Invoke(draft);
        return Task.FromResult(Result.Ok(new InvoiceSavedDto(draft.InvoiceId, 1)));
    }

    public Task<Result<InvoiceFinalizedDto>> FinalizeAsync(Guid invoiceId, CancellationToken ct)
    {
        FinalizeCalls.Add(invoiceId);
        if (FinalizeFailures.TryGetValue(invoiceId, out var message))
        {
            return Task.FromResult(Result.Fail<InvoiceFinalizedDto>(message));
        }

        var number = _nextNumber++;
        Stored[invoiceId] = Stored[invoiceId] with { Status = InvoiceStatus.Final, Number = number, Version = 2 };
        return Task.FromResult(Result.Ok(new InvoiceFinalizedDto(invoiceId, number, 2, [])));
    }

    /// <summary>Wie der Sammeldruck von R4: höchstens <see cref="InvoicePrintLimits.MaxBatch"/> Rechnungen je PDF.</summary>
    public Task<Result<InvoicePdf>> BuildPdfAsync(IReadOnlyList<Guid> invoiceIds, bool asCopy, CancellationToken ct)
    {
        PdfCalls.Add((invoiceIds, asCopy));
        if (invoiceIds.Count > InvoicePrintLimits.MaxBatch)
        {
            return Task.FromResult(Result.Fail<InvoicePdf>(InvoicePrintErrors.BatchTooLarge(invoiceIds.Count)));
        }

        return Task.FromResult(Result.Ok(new InvoicePdf([0x25, 0x50, 0x44, 0x46], "Serienrechnungen.pdf", invoiceIds.Count * 2, [])));
    }

    /// <summary>Wie der Befehl von R4: Eintrag nur bei einer definitiven Rechnung.</summary>
    public Task<Result<bool>> RecordPrintedAsync(Guid invoiceId, bool asCopy, CancellationToken ct)
    {
        PrintedCalls.Add((invoiceId, asCopy));
        return Task.FromResult(Result.Ok(Stored.GetValueOrDefault(invoiceId) is { Status: InvoiceStatus.Final }));
    }

    public Task<Result<SeriesMailDelivery>> MailAsync(Guid invoiceId, CancellationToken ct)
    {
        MailCalls.Add(invoiceId);
        if (MailCrashes.Contains(invoiceId))
        {
            throw new InvalidOperationException("Mailserver nicht erreichbar.");
        }

        if (!MailAddresses.TryGetValue(invoiceId, out var address))
        {
            return Task.FromResult(Result.Ok(SeriesMailDelivery.NoAddress));
        }

        Mailed.Add(invoiceId);
        return Task.FromResult(Result.Ok(new SeriesMailDelivery([address])));
    }

    /// <summary>Legt eine definitive Rechnung in den Speicher (für Druck und Mail).</summary>
    public Guid AddFinal(long number, string customerName)
    {
        var id = Guid.NewGuid();
        Stored[id] = new InvoiceDto
        {
            Id = id,
            Version = 2,
            Status = InvoiceStatus.Final,
            Number = number,
            InvoiceDate = SeriesTestWorld.Today,
            IsSeries = true,
            Names = new InvoiceNamesDto { CustomerName = customerName, CurrencyIsoCode = "CHF" },
        };
        return id;
    }

    private static InvoiceCalculationDto Calculate(InvoiceHeaderInput header, IReadOnlyList<InvoiceLineInput> lines)
    {
        var keyed = lines.Select(line => (Line: line, Key: line.Id ?? Guid.NewGuid())).ToList();
        var result = InvoiceAmounts.Calculate(
            new InvoiceAmountsInput(
                header.DiscountPercent,
                header.Discount2Percent,
                header.Discount3Percent,
                header.Discount4Percent,
                1m,
                true,
                header.AdvanceAmount,
                header.AdvanceAmount,
                [.. keyed.Select(entry => new InvoiceAmountsLine(
                    entry.Key,
                    entry.Line.Kind ?? PriceLineKind.Other,
                    entry.Line.Quantity,
                    entry.Line.Factor,
                    entry.Line.UnitPrice,
                    entry.Line.UnitPriceForeign,
                    entry.Line.DiscountPercent,
                    entry.Line.IsDiscountAllowed,
                    entry.Line.IsFlatPrice,
                    entry.Line.VatCodeId,
                    entry.Line.VatCodeId is null ? null : VatRate))]),
            new PricingOptions());
        var amounts = result.Lines.ToDictionary(line => line.Key);
        var dtos = keyed.Select(entry =>
        {
            var line = amounts[entry.Key];
            return new InvoiceLineDto
            {
                Id = entry.Line.Id,
                Origin = entry.Line.Origin,
                OrderId = entry.Line.OrderId,
                OrderNumber = entry.Line.OrderNumber,
                OrderReference = entry.Line.OrderReference,
                ItemId = entry.Line.ItemId,
                ItemNumber = entry.Line.ItemNumber,
                ItemName = entry.Line.ItemName,
                Kind = entry.Line.Kind,
                IsDiscountAllowed = entry.Line.IsDiscountAllowed,
                IsFlatPrice = entry.Line.IsFlatPrice,
                Quantity = entry.Line.Quantity,
                Factor = entry.Line.Factor,
                UnitPrice = entry.Line.UnitPrice,
                UnitPriceForeign = entry.Line.UnitPriceForeign,
                DiscountPercent = entry.Line.DiscountPercent,
                VatCodeId = entry.Line.VatCodeId,
                VatRatePercent = entry.Line.VatCodeId is null ? null : VatRate,
                LedgerAccountNumber = "3400",
                LedgerAccountName = "Mietertrag",
                NetAmount = line.Home.Net,
                DiscountAmount = line.Home.Discount,
                VatAmount = line.VatAmount,
                GrossAmount = line.GrossAmount,
                NetAmountForeign = line.Foreign.Net,
                DiscountAmountForeign = line.Foreign.Discount,
                VatAmountForeign = line.VatAmountForeign,
                GrossAmountForeign = line.GrossAmountForeign,
            };
        }).ToList();
        var totals = new InvoiceTotalsDto(
            result.NetAmount,
            result.DiscountAmount,
            result.VatAmount,
            result.GrossAmount,
            result.RoundingDifference,
            header.AdvanceAmount,
            result.PayableAmount,
            result.NetAmountForeign,
            result.DiscountAmountForeign,
            result.VatAmountForeign,
            result.GrossAmountForeign,
            header.AdvanceAmount,
            result.PayableAmountForeign);
        IReadOnlyList<string> warnings = result.LinesWithoutVatCode > 0 ? ["Eine Position hat keinen MwSt.-Code."] : [];
        return new InvoiceCalculationDto(dtos, [], totals, 1m, false, "CHF", "de", header.VatCodeId, false, warnings);
    }
}
