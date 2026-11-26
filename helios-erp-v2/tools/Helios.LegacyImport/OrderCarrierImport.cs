using System.Text.Json;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderCarrier</c>, wie sie <c>exports/order-carriers.tblOrderCarrier.sql</c> liefert.</summary>
public sealed class LegacyOrderCarrierRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public int ReferenceCarrierId { get; init; }
    public int CarrierType { get; init; }
    public int SortOrder { get; init; }
    public int ShippingAddressId { get; init; }
    public int ShippingContactId { get; init; }
    public int LiftvanCount { get; init; }
    public string? BillOfLadingNo { get; init; }
    public string? SealNo { get; init; }
    public string? ContainerNo { get; init; }
    public DateTime? EtsDate { get; init; }
    public string? EtsCity { get; init; }
    public DateTime? EtaDate { get; init; }
    public string? EtaCity { get; init; }
    public int SkyboxCount { get; init; }
    public string? Awb { get; init; }
    public string? Airline { get; init; }
    public string? ShipName { get; init; }

    /// <summary><c>strPortOfArrival</c>: in der Maske «Motor-Fahrzeug».</summary>
    public string? PortOfArrival { get; init; }

    /// <summary><c>strPortOfDeparture</c>: in der Maske «Chargeable weight(lbs)».</summary>
    public string? PortOfDeparture { get; init; }
    public decimal VolumeM3 { get; init; }
    public decimal VolumeCuft { get; init; }
    public decimal WeightCuft { get; init; }
    public decimal WeightKg { get; init; }
    public decimal WeightLbs { get; init; }
    public DateTime? PickupDate { get; init; }
    public DateTime? DeliveryDate { get; init; }
    public DateTime? PackingDate { get; init; }
    public int PieceCount { get; init; }
    public string? Duration { get; init; }
    public decimal AmountForeign { get; init; }
    public decimal Amount { get; init; }
    public decimal ProfitPercent { get; init; }
    public decimal ProfitAmount { get; init; }
    public decimal SellPrice { get; init; }
    public decimal SellAmount { get; init; }
    public int VatId { get; init; }
    public decimal ActualQuantity { get; init; }
    public decimal ActualAmount { get; init; }
    public int CurrencyId { get; init; }
    public bool IsPrint { get; init; }
    public bool IsActive { get; init; }
    public bool IsApproved { get; init; }
    public string? Description { get; init; }

    public static LegacyOrderCarrierRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderCarrierID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        ReferenceCarrierId = OrderJson.Key(row, "intReferenceOrderCarrierID"),
        CarrierType = OrderJson.Int(row, "intCarrierType"),
        SortOrder = OrderJson.Int(row, "intSort"),
        ShippingAddressId = OrderJson.Key(row, "intShippingAddrID"),
        ShippingContactId = OrderJson.Key(row, "intShippingAddrDID"),
        LiftvanCount = OrderJson.Int(row, "intNoOfLiftvan"),
        BillOfLadingNo = OrderJson.Text(row, "strBLNo"),
        SealNo = OrderJson.Text(row, "strSealNo"),
        ContainerNo = OrderJson.Text(row, "strContainerNo"),
        EtsDate = OrderJson.Moment(row, "dtmETSDate"),
        EtsCity = OrderJson.Text(row, "strETSCity"),
        EtaDate = OrderJson.Moment(row, "dtmETADate"),
        EtaCity = OrderJson.Text(row, "strETACity"),
        SkyboxCount = OrderJson.Int(row, "intNoOfSkybox"),
        Awb = OrderJson.Text(row, "strAWB"),
        Airline = OrderJson.Text(row, "strAirline"),
        ShipName = OrderJson.Text(row, "strShipName"),
        PortOfArrival = OrderJson.Text(row, "strPortOfArrival"),
        PortOfDeparture = OrderJson.Text(row, "strPortOfDeparture"),
        VolumeM3 = OrderJson.Decimal(row, "decVolumeM3"),
        VolumeCuft = OrderJson.Decimal(row, "decVolumeCuft"),
        WeightCuft = OrderJson.Decimal(row, "decWeightCuft"),
        WeightKg = OrderJson.Decimal(row, "decWeightKg"),
        WeightLbs = OrderJson.Decimal(row, "decWeightLbs"),
        PickupDate = OrderJson.Moment(row, "dtmPickupDate"),
        DeliveryDate = OrderJson.Moment(row, "dtmDeliveryDate"),
        PackingDate = OrderJson.Moment(row, "dtmPackingDate"),
        PieceCount = OrderJson.Int(row, "intNoOfCollis"),
        Duration = OrderJson.Text(row, "strDuration"),
        AmountForeign = OrderJson.Decimal(row, "decAmountFC"),
        Amount = OrderJson.Decimal(row, "decAmount"),
        ProfitPercent = OrderJson.Decimal(row, "decProfitPercent"),
        ProfitAmount = OrderJson.Decimal(row, "decProfitAmount"),
        SellPrice = OrderJson.Decimal(row, "decPriceSell"),
        SellAmount = OrderJson.Decimal(row, "decAmountSell"),
        VatId = OrderJson.Key(row, "intVATID"),
        ActualQuantity = OrderJson.Decimal(row, "decQtyActual"),
        ActualAmount = OrderJson.Decimal(row, "decAmountActual"),
        CurrencyId = OrderJson.Key(row, "intCurrencyID"),
        IsPrint = OrderJson.Flag(row, "IsPrint"),
        IsActive = OrderJson.Flag(row, "IsActive"),
        IsApproved = OrderJson.Flag(row, "IsApproved"),
        Description = OrderJson.Text(row, "strDescription"),
    };
}

/// <summary>Eine Zeile aus <c>tblOrderCalculation</c>, wie sie <c>exports/order-carriers.tblOrderCalculation.sql</c> liefert.</summary>
public sealed class LegacyOrderCalculationRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public int CarrierId { get; init; }
    public bool IsCarrierDeleted { get; init; }

    /// <summary><c>intCalculationDID</c>: Zeile des Kalkulationsschemas.</summary>
    public int TemplateLineId { get; init; }
    public string? Description { get; init; }
    public int CustomerId { get; init; }
    public int CurrencyId { get; init; }
    public string? CalcCode { get; init; }
    public decimal Quantity { get; init; }
    public decimal Rate { get; init; }
    public decimal PriceForeign { get; init; }
    public decimal AmountForeign { get; init; }
    public decimal Price { get; init; }
    public decimal Amount { get; init; }
    public decimal ProfitPercent { get; init; }
    public bool IsProfitPercentEdited { get; init; }
    public decimal ProfitAmount { get; init; }
    public bool IsProfitAmountEdited { get; init; }
    public decimal SellPrice { get; init; }
    public decimal SellAmount { get; init; }
    public int VatId { get; init; }
    public decimal VatAmount { get; init; }
    public decimal ActualQuantity { get; init; }
    public decimal ActualAmount { get; init; }
    public int ProfitOrTotal { get; init; }
    public bool IsOption { get; init; }
    public bool IsServiceItem { get; init; }
    public bool IsSellItem { get; init; }
    public int SortOrder { get; init; }

    public static LegacyOrderCalculationRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderCalculationID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        CarrierId = OrderJson.Key(row, "intOrderCarrierID"),
        IsCarrierDeleted = OrderJson.Flag(row, "IsCarrierDeleted"),
        TemplateLineId = OrderJson.Key(row, "intCalculationDID"),
        Description = OrderJson.Text(row, "strDescription"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        CurrencyId = OrderJson.Key(row, "intCurrencyID"),
        CalcCode = OrderJson.Text(row, "strCalc"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        Rate = OrderJson.Decimal(row, "decRate"),
        PriceForeign = OrderJson.Decimal(row, "decPriceFC"),
        AmountForeign = OrderJson.Decimal(row, "decAmountFC"),
        Price = OrderJson.Decimal(row, "decPrice"),
        Amount = OrderJson.Decimal(row, "decAmount"),
        ProfitPercent = OrderJson.Decimal(row, "decProfitPercent"),
        IsProfitPercentEdited = OrderJson.Flag(row, "IsProfitPercentEdited"),
        ProfitAmount = OrderJson.Decimal(row, "decProfitAmount"),
        IsProfitAmountEdited = OrderJson.Flag(row, "IsProfitAmountEdited"),
        SellPrice = OrderJson.Decimal(row, "decPriceSell"),
        SellAmount = OrderJson.Decimal(row, "decAmountSell"),
        VatId = OrderJson.Key(row, "intVATID"),
        VatAmount = OrderJson.Decimal(row, "decVATAmount"),
        ActualQuantity = OrderJson.Decimal(row, "decQtyActual"),
        ActualAmount = OrderJson.Decimal(row, "decAmountActual"),
        ProfitOrTotal = OrderJson.Int(row, "intProfitOrTotal"),
        IsOption = OrderJson.Flag(row, "IsOption"),
        IsServiceItem = OrderJson.Flag(row, "IsServiceItem"),
        IsSellItem = OrderJson.Flag(row, "IsSellItem"),
        SortOrder = OrderJson.Int(row, "intSort"),
    };
}

/// <summary>
/// Übernimmt die Verkehrsträger aus <c>tblOrderCarrier</c> mit ihren Kalkulationszeilen aus
/// <c>tblOrderCalculation</c> (Befehl <c>order-carriers</c>; Entwurf Auftrag 3.6, 7). Vorher «orders».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Die Kalkulationszeilen sind eine nur lesbare Abschrift (W-07) und gehören zum Verkehrsträger. Zeilen
/// ohne Verkehrsträger oder zu einem gelöschten stehen im Bericht. Bei einem unberührten
/// Verkehrsträger werden fehlende Zeilen ergänzt; vorhandene bleiben.
/// </item>
/// <item>
/// Zeile des Kalkulationsschemas (<c>intCalculationDID</c>) über «calculation-templates»; was noch
/// fehlt, trägt «order-links» nach. <c>strSupplier</c> und <c>strCurrency</c> entfallen (Vertrag 2.6).
/// </item>
/// </list>
/// </remarks>
public static class OrderCarrierImport
{
    public const string Command = "order-carriers";

    public const string CarrierFileName = "tblOrderCarrier.json";

    public const string CalculationFileName = "tblOrderCalculation.json";

    public const int BlockSize = 500;

    private const string Column = "intOrderCarrierID";

    private const string LineColumn = "intOrderCalculationID";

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
        var carrierPath = OrderImportRunner.RequireFile(exportDirectory, CarrierFileName);
        var calculationPath = OrderImportRunner.RequireFile(exportDirectory, CalculationFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrderCarrier/tblOrderCalculation",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();

        var orders = await OrderImportLookups.OrdersAsync(context, tenantId, cancellationToken);
        if (orders.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Aufträge. Zuerst den Befehl «orders» ausführen.");
        }

        var address = services.GetRequiredService<AddressDbContext>();
        var addresses = await OrderImportLookups.AddressesAsync(address, tenantId, cancellationToken);
        var contacts = await OrderImportLookups.ContactsAsync(address, tenantId, cancellationToken);
        var finance = services.GetRequiredService<FinanceDbContext>();
        var currencies = await OrderCurrencies.LoadAsync(finance, tenantId, cancellationToken);
        var vatCodes = await OrderImportLookups.VatCodesAsync(finance, tenantId, cancellationToken);
        var customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken);
        var templateLines = await OrderImportLookups.TemplateLinesAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken);
        var texts = new OrderTextConverter(run, Column);
        var lineTexts = new OrderTextConverter(run, LineColumn);

        // Die Kalkulationszeilen sind wenige (rund 100'000); sie werden ganz gelesen und je Verkehrsträger gruppiert.
        var calculationRows = await OrderRowReader.ReadAllAsync(calculationPath, LegacyOrderCalculationRow.Parse, cancellationToken);
        var duplicateLines = calculationRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateLines.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{CalculationFileName}' enthält {LineColumn} mehrfach: {OrderFindings.JoinIds(duplicateLines)}.");
        }

        report.SourceRows += calculationRows.Count;
        var linesByCarrier = new Dictionary<int, List<LegacyOrderCalculationRow>>();
        foreach (var line in calculationRows.OrderBy(row => row.Id))
        {
            if (!run.BelongsToCompany(line))
            {
                report.OtherCompany++;
                continue;
            }

            if (line.IsDeleted || line.IsCarrierDeleted)
            {
                report.Count(line.IsDeleted ? "Kalkulationszeilen im Altsystem gelöscht" : "Kalkulationszeilen gelöschter Verkehrsträger");
                continue;
            }

            if (line.CarrierId <= 0)
            {
                run.Findings.Add("Kalkulationszeile ohne Verkehrsträger (intOrderCarrierID leer oder 0); im neuen System nicht darstellbar", LineColumn, line.Id);
                continue;
            }

            if (!linesByCarrier.TryGetValue(line.CarrierId, out var list))
            {
                list = [];
                linesByCarrier[line.CarrierId] = list;
            }

            list.Add(line);
        }

        var known = (await context.Set<OrderCarrier>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(carrier => carrier.TenantId == tenantId && carrier.LegacyId != null)
                .Select(carrier => new { carrier.Id, LegacyId = carrier.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(carrier => carrier.LegacyId, carrier => carrier.Id.Value);
        var carriersInExport = new HashSet<int>();
        var linesAdded = 0;

        OrderCarrierData Build(LegacyOrderCarrierRow row, bool record)
        {
            string Line(string? value, string field) => texts.Line(value, OrderCarrier.TextMaxLength, field, row.Id, record);
            int Count(int value, string field) => run.NotNegative(value, field, Column, row.Id, record);
            return new OrderCarrierData
            {
                SortOrder = Count(row.SortOrder, "Reihenfolge (intSort)"),
                CarrierTypeNumber = Count(row.CarrierType, "Verkehrsträger (intCarrierType)"),
                ShippingAddressId = run.Reference(addresses, row.ShippingAddressId, "intShippingAddrID", "Adresse", Column, row.Id, record),
                ShippingContactId = run.Reference(contacts, row.ShippingContactId, "intShippingAddrDID", "Kontaktperson", Column, row.Id, record),
                Duration = Line(row.Duration, "Dauer (strDuration)"),
                VolumeM3 = row.VolumeM3,
                VolumeCuft = row.VolumeCuft,
                WeightKg = row.WeightKg,
                WeightLbs = row.WeightLbs,
                WeightCuft = row.WeightCuft,
                PieceCount = Count(row.PieceCount, "Anzahl Colli (intNoOfCollis)"),
                PickupDate = OrderLegacyValues.Date(row.PickupDate),
                DeliveryDate = OrderLegacyValues.Date(row.DeliveryDate),
                PackingDate = OrderLegacyValues.Date(row.PackingDate),
                Airline = Line(row.Airline, "Fluggesellschaft (strAirline)"),
                ShipName = Line(row.ShipName, "Schiff (strShipName)"),
                Awb = Line(row.Awb, "AWB (strAWB)"),
                BillOfLadingNo = Line(row.BillOfLadingNo, "B/L-Nummer (strBLNo)"),
                SealNo = Line(row.SealNo, "Plombe (strSealNo)"),
                ContainerNo = Line(row.ContainerNo, "Container (strContainerNo)"),
                EtsDate = OrderLegacyValues.Date(row.EtsDate),
                EtsCity = Line(row.EtsCity, "Abgangsort (strETSCity)"),
                EtaDate = OrderLegacyValues.Date(row.EtaDate),
                EtaCity = Line(row.EtaCity, "Ankunftsort (strETACity)"),
                ChargeableWeightText = Line(row.PortOfDeparture, "«Chargeable weight(lbs)» (strPortOfDeparture)"),
                MotorVehicleText = Line(row.PortOfArrival, "«Motor-Fahrzeug» (strPortOfArrival)"),
                LiftvanCount = Count(row.LiftvanCount, "Anzahl Liftvans (intNoOfLiftvan)"),
                SkyboxCount = Count(row.SkyboxCount, "Anzahl Skyboxen (intNoOfSkybox)"),
            };
        }

        OrderCarrierCalculationLineData LineData(LegacyOrderCalculationRow line)
        {
            Guid? templateLineId = null;
            if (line.TemplateLineId > 0)
            {
                if (templateLines.TryGetValue(line.TemplateLineId, out var found))
                {
                    templateLineId = found;
                }
                else
                {
                    run.Findings.Add(
                        "Zeile des Kalkulationsschemas (intCalculationDID) im neuen System nicht gefunden; der Befehl «order-links» trägt sie nach",
                        LineColumn,
                        line.Id);
                }
            }

            return new OrderCarrierCalculationLineData
            {
                Kind = run.NotNegative(line.ProfitOrTotal, "Art der Kalkulationszeile (intProfitOrTotal)", LineColumn, line.Id, record: true),
                TemplateLineId = templateLineId,
                SortOrder = run.NotNegative(line.SortOrder, "Reihenfolge der Kalkulationszeile (intSort)", LineColumn, line.Id, record: true),
                Description = lineTexts.Line(line.Description, OrderCarrierCalculationLine.DescriptionMaxLength, "Bezeichnung der Kalkulationszeile (strDescription)", line.Id, record: true),
                AgentCustomerId = run.Reference(customers, line.CustomerId, "intCustomerID", "Kunde", LineColumn, line.Id, record: true),
                CurrencyId = run.Reference(currencies.ByLegacyId, line.CurrencyId, "intCurrencyID", "Währung", LineColumn, line.Id, record: true),
                ExchangeRate = line.Rate,
                CalcCode = lineTexts.Line(line.CalcCode, OrderCarrierCalculationLine.CalcCodeMaxLength, "Kennzeichen «Calc» (strCalc)", line.Id, record: true),
                Quantity = line.Quantity,
                PriceForeign = line.PriceForeign,
                AmountForeign = line.AmountForeign,
                Price = line.Price,
                Amount = line.Amount,
                MarginPercent = line.ProfitPercent,
                MarginAmount = line.ProfitAmount,
                IsMarginPercentManual = line.IsProfitPercentEdited,
                IsMarginAmountManual = line.IsProfitAmountEdited,
                SalesPrice = line.SellPrice,
                SalesAmount = line.SellAmount,
                VatCodeId = run.Reference(vatCodes, line.VatId, "intVATID", "MwSt.-Code", LineColumn, line.Id, record: true),
                VatRatePercent = 0m,
                VatAmount = line.VatAmount,
                ActualQuantity = line.ActualQuantity,
                ActualAmount = line.ActualAmount,
                IsIncluded = line.IsOption,
                CostSource = line.IsServiceItem ? 1 : line.IsSellItem ? 2 : 0,
            };
        }

        // Fügt die fehlenden Kalkulationszeilen hinzu; eine fehlerhafte Zeile verhindert den Verkehrsträger nicht.
        void AddLines(OrderCarrier carrier, LegacyOrderCarrierRow row, bool isNew)
        {
            if (!linesByCarrier.TryGetValue(row.Id, out var lines))
            {
                return;
            }

            var present = carrier.CalculationLines.Select(line => line.LegacyId).OfType<int>().ToHashSet();
            foreach (var line in lines.Where(line => !present.Contains(line.Id)))
            {
                if (line.OrderId > 0 && line.OrderId != row.OrderId)
                {
                    run.Findings.Add("Kalkulationszeile: intOrderID weicht vom Auftrag des Verkehrsträgers ab; massgebend ist der Verkehrsträger", LineColumn, line.Id);
                }

                try
                {
                    var added = carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), LineData(line), line.Id);
                    run.Stamp(added, line.Stamp);
                    if (!isNew)
                    {
                        context.Entry(added).State = EntityState.Added;
                    }

                    linesAdded++;
                }
                catch (DomainException exception)
                {
                    report.Failed++;
                    run.Findings.Add($"Kalkulationszeile nicht übernommen: {exception.Message}", LineColumn, line.Id);
                }
            }
        }

        OrderCreateResult<OrderCarrier> Create(LegacyOrderCarrierRow row, Func<int, Guid?> sameTable)
        {
            if (row.OrderId <= 0)
            {
                run.Findings.Add("ohne Auftrag (intOrderID leer oder 0); im neuen System nicht darstellbar", Column, row.Id);
                return OrderCreate.NotImported<OrderCarrier>();
            }

            if (!orders.TryGetValue(row.OrderId, out var order))
            {
                run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.NotTaken, row.OrderId, Column, row.Id);
                return OrderCreate.Failed<OrderCarrier>();
            }

            if (order.IsDeleted)
            {
                run.Findings.Add("Auftrag im neuen System gelöscht; Verkehrsträger nicht übernommen", Column, row.Id);
                return OrderCreate.NotImported<OrderCarrier>();
            }

            var values = new OrderCarrierQuotationValues
            {
                Description = texts.Plain(row.Description, OrderCarrier.DescriptionMaxLength, "Beschreibung (strDescription)", row.Id, record: true),
                CurrencyId = run.Reference(currencies.ByLegacyId, row.CurrencyId, "intCurrencyID", "Währung", Column, row.Id, record: true),
                AmountForeign = row.AmountForeign,
                Amount = row.Amount,
                ProfitPercent = row.ProfitPercent,
                ProfitAmount = row.ProfitAmount,
                SellPrice = row.SellPrice,
                SellAmount = row.SellAmount,
                VatCodeId = run.Reference(vatCodes, row.VatId, "intVATID", "MwSt.-Code", Column, row.Id, record: true),
                ActualQuantity = row.ActualQuantity,
                ActualAmount = row.ActualAmount,
                IsPrint = row.IsPrint,
                IsActive = row.IsActive,
                IsApproved = row.IsApproved,
            };

            OrderCarrierId? source = null;
            if (row.ReferenceCarrierId > 0)
            {
                if (row.ReferenceCarrierId != row.Id && sameTable(row.ReferenceCarrierId) is { } sourceId)
                {
                    source = OrderCarrierId.From(sourceId);
                }
                else
                {
                    run.Findings.Missing(
                        "intReferenceOrderCarrierID", "Verkehrsträger des Referenzauftrags", OrderImportRun.TakenWithout, row.ReferenceCarrierId, Column, row.Id);
                }
            }

            var carrier = OrderCarrier.Create(OrderCarrierId.New(), OrderEntryId.From(order.Id), Build(row, record: true), values, source, row.Id);
            AddLines(carrier, row, isNew: true);
            return OrderCreate.Done(carrier);
        }

        bool Update(OrderCarrier carrier, LegacyOrderCarrierRow row)
        {
            carrier.Update(Build(row, record: false));
            AddLines(carrier, row, isNew: false);
            return true;
        }

        var table = new OrderTableImport<LegacyOrderCarrierRow, OrderCarrier>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = carrierPath,
            Parse = LegacyOrderCarrierRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderCarrier>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(carrier => carrier.TenantId == tenantId && carrier.LegacyId != null && wanted.Contains(carrier.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = carrier => carrier.LegacyId!.Value,
            IdOf = carrier => carrier.Id.Value,
            SkipReason = row => row.IsOrderDeleted ? "Auftrag im Altsystem gelöscht" : null,
            SameTableReferences = row => [row.ReferenceCarrierId],
            Inspect = row => carriersInExport.Add(row.Id),
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);

        foreach (var entry in linesByCarrier.Where(entry => !carriersInExport.Contains(entry.Key)))
        {
            foreach (var line in entry.Value)
            {
                run.Findings.Missing(
                    "intOrderCarrierID", "Verkehrsträger im Export", "nicht übernommen (Kalkulationszeilen)", entry.Key, LineColumn, line.Id);
            }
        }

        report.Count("Kalkulationszeilen übernommen", linesAdded);
        run.Finish();
        return report;
    }
}
