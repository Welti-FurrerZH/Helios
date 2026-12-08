using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Printing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit.Abstractions;

namespace Helios.Api.Tests.Integration.Order.PaperLists;

/// <summary>
/// Nachprüfung W4, Paket PL (Laufzeit): der Sammeldruck mit der Höchstzahl von 100 Etappen durch die
/// echte Kette – Befehl, <see cref="OrderPaperBuilder"/> mit <see cref="OrderPaperSourceLoader"/>,
/// <see cref="OrderPaperFactory"/>, Drucklayout, PDF-Bibliothek und Aneinanderhängen
/// (<c>AddHeliosPrinting</c>). Ersetzt sind nur die Zugriffe auf Daten (Repositories und Ports); sie
/// antworten sofort. Der Test zählt die Lesezugriffe je Papier und misst den Rechenanteil; die Zeit der
/// Datenbank kommt im Betrieb dazu. Alle Daten sind erfunden.
/// </summary>
/// <remarks>
/// <para>
/// Die Oberfläche bricht nach 60 s ab (<c>web/src/features/order/papers/pdfFetch.ts</c>); dauert das
/// Erzeugen der Papiere länger als 45 s, endet der Befehl vorher mit einer Meldung
/// (<c>PaperBatchPrinter.BuildBudget</c>). Die gemessene Zeit steht in der Ausgabe des Tests; geprüft
/// wird sie nicht, weil sie von der Last der Maschine abhängt (im Lauf des ganzen Projekts bis zum
/// Zehnfachen).
/// </para>
/// <para>
/// Gemessen am 08.12.2026 auf dem Entwicklungsrechner, 100 Etappen, Lauf allein: ohne Logo 0,6 bis 0,7 s;
/// mit einem Logo von 1'200 × 400 Punkten 4,4 s (Lieferscheine) bzw. 6,6 s (Auftragsscheine); 13 bzw. 15
/// Lesezugriffe je Papier. Die Zeit je Papier wächst mit der Zahl der Bildpunkte des Logos, rund 0,1 s
/// je Million: 3 Mio. Bildpunkte ergeben rund 30 s, 8 Mio. rund 75 s für 100 Etappen. Das Drucklayout
/// nimmt Logos bis 16 Mio. Bildpunkte und 1 MB an; ein Logo von knapp 1 MB, das sich nicht komprimieren
/// lässt, sprengt bei 100 Papieren zudem die Grenze des Aneinanderhängens von 50 MB (Meldung «… zusammen
/// grösser als 50 MB. Bitte weniger auswählen.»).
/// </para>
/// <para>
/// Zum Nachmessen mit einem Logo: Umgebungsvariable <c>HELIOS_PRINT_LOAD_LOGO</c> auf Breite und Höhe in
/// Punkten setzen, z. B. <c>3000x1000</c>, und nur diese Klasse laufen lassen.
/// </para>
/// </remarks>
public sealed class PaperBatchPrintLoadTests : IDisposable
{
    private const string LogoVariable = "HELIOS_PRINT_LOAD_LOGO";

    /// <summary>Höchstens so viele Lesezugriffe (Repository oder Port) je Papier; mehr braucht einen Sammelzugriff.</summary>
    private const int MaxReadsPerPaper = 16;

    private static readonly Guid DepartmentId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000d1");
    private static readonly Guid CustomerId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000c1");
    private static readonly Guid AddressId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a1");
    private static readonly Guid CountryId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a2");
    private static readonly Guid ClerkId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000b1");
    private static readonly Guid DossierId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000e1");
    private static readonly Guid PrinterId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000b2");
    private static readonly DateOnly Day = new(2026, 12, 1);

    private readonly ITestOutputHelper _output;
    private readonly ServiceProvider _provider;
    private readonly List<object> _dataAccess = [];
    private readonly List<OrderEntry> _orders = [];
    private readonly List<OrderTask> _tasks = [];
    private readonly Dictionary<OrderTaskId, List<OrderPosition>> _positions = [];
    private readonly Dictionary<OrderTaskId, List<OrderTaskAddress>> _addresses = [];
    private readonly Dictionary<OrderTaskId, List<OrderTaskAssignment>> _assignments = [];
    private readonly Dictionary<OrderEntryId, List<OrderCarrier>> _carriers = [];

    public PaperBatchPrintLoadTests(ITestOutputHelper output)
    {
        _output = output;
        var services = new ServiceCollection();
        services.AddHeliosPrinting();
        _provider = services.BuildServiceProvider();
        Seed(PaperListLimits.MaxPrintTasks);
    }

    public void Dispose() => _provider.Dispose();

    /// <summary>
    /// «Drucken» mit 100 Etappen: ein PDF mit mindestens einer Seite je Etappe, der Vermerk an jeder
    /// Etappe und höchstens <see cref="MaxReadsPerPaper"/> Lesezugriffe je Papier.
    /// </summary>
    [Theory]
    [InlineData(OrderPaperKind.DeliveryNote)]
    [InlineData(OrderPaperKind.OrderSlip)]
    public async Task Hundert_Etappen_ergeben_ein_PDF_mit_Vermerk_und_wenigen_Lesezugriffen(OrderPaperKind kind)
    {
        var logo = LogoFromEnvironment();
        var taskIds = _tasks.Select(task => task.Id.Value).ToList();
        taskIds.Should().HaveCount(PaperListLimits.MaxPrintTasks);

        // Die Schrift lädt die Bibliothek beim ersten Dokument des Prozesses; das zählt nicht zum Druck.
        (await PrintAsync(kind, [taskIds[0]], logo)).IsSuccess.Should().BeTrue();
        var readsOfOne = Reads();

        var watch = Stopwatch.StartNew();
        var result = await PrintAsync(kind, taskIds, logo, markPrinted: true);
        watch.Stop();

        result.IsSuccess.Should().BeTrue(string.Join(" ", result.Errors.Select(error => error.Message)));
        var pdf = result.Value;
        Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");
        pdf.PageCount.Should().BeGreaterThanOrEqualTo(taskIds.Count);
        pdf.FileName.Should().Be(kind == OrderPaperKind.OrderSlip ? "Auftragsscheine-01.12.2026.pdf" : "Lieferscheine-01.12.2026.pdf");
        pdf.Content.LongLength.Should().BeLessThan(PdfMergeLimits.MaxTotalBytes);
        if (kind == OrderPaperKind.OrderSlip)
        {
            _tasks.Should().OnlyContain(task => task.Status == OrderStatusRules.PaperPrinted, "V-01: disponierte Etappen steigen auf 26");
        }
        else
        {
            // V-01, V-02: Die vier Materialzeilen je Etappe steigen auf 22; die Etappe ist disponiert (25) und sinkt nicht.
            _tasks.Should().OnlyContain(task => task.Status == OrderStatusRules.Dispatched);
            _positions.Values.Should().OnlyContain(lines => lines.Count(line => line.Status == 22) == 4 && lines.Count(line => line.Status < 22) == 2);
        }

        var reads = Reads();
        var perPaper = (reads - 2) / (double)taskIds.Count;
        _output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{kind}, Logo {(logo is null ? "nein" : Environment.GetEnvironmentVariable(LogoVariable))}: {taskIds.Count} Etappen, {pdf.PageCount} Seiten, {pdf.Content.Length / 1024} KB, {watch.Elapsed.TotalSeconds:0.00} s; Lesezugriffe {reads} (2 für alle Etappen und Aufträge, {perPaper:0.0} je Papier; ein einzelnes Papier {readsOfOne})."));

        perPaper.Should().BeLessThanOrEqualTo(MaxReadsPerPaper, "jeder Zugriff je Papier zählt hundertfach");
    }

    /// <summary>Das Logo zum Nachmessen: «BreitexHöhe» in Punkten, je Seite höchstens 5'000; sonst keines.</summary>
    private static PrintImage? LogoFromEnvironment()
    {
        var parts = Environment.GetEnvironmentVariable(LogoVariable)?.Split('x');
        return parts is { Length: 2 }
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height)
            && width is > 0 and <= 5000
            && height is > 0 and <= 5000
            ? FlatLogoPng(width, height)
            : null;
    }

    // ---- Aufbau ---------------------------------------------------------------------------------

    private Task<Result<OrderPaperPdf>> PrintAsync(OrderPaperKind kind, IReadOnlyList<Guid> taskIds, PrintImage? logo, bool markPrinted = false)
    {
        _dataAccess.Clear();
        var store = Track(Substitute.For<IOrderPaperTaskStore>());
        store.ListForUpdateAsync(Arg.Any<IReadOnlyCollection<OrderTaskId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_tasks.Where(task => call.Arg<IReadOnlyCollection<OrderTaskId>>().Contains(task.Id))));
        var orders = Track(Substitute.For<IOrderEntryRepository>());
        orders.ListByIdsAsync(Arg.Any<IReadOnlyCollection<OrderEntryId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_orders.Where(order => call.Arg<IReadOnlyCollection<OrderEntryId>>().Contains(order.Id))));
        var tasks = Track(Substitute.For<IOrderTaskRepository>());
        var positions = Track(Substitute.For<IOrderPositionRepository>());
        positions.ListByTaskAsync(Arg.Any<OrderTaskId>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_positions[call.Arg<OrderTaskId>()]));
        var addresses = Track(Substitute.For<IOrderTaskAddressRepository>());
        addresses.ListByTaskAsync(Arg.Any<OrderTaskId>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_addresses[call.Arg<OrderTaskId>()]));
        var assignments = Track(Substitute.For<IOrderTaskAssignmentRepository>());
        assignments.ListByTaskAsync(Arg.Any<OrderTaskId>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_assignments[call.Arg<OrderTaskId>()]));
        var carriers = Track(Substitute.For<IOrderCarrierRepository>());
        carriers.ListByOrderAsync(Arg.Any<OrderEntryId>(), Arg.Any<CancellationToken>())
            .Returns(call => Listed(_carriers[call.Arg<OrderEntryId>()]));

        var directory = Track(Substitute.For<IOrderPaperDirectory>());
        directory.IsAvailable.Returns(true);
        directory.GetAddressesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OrderPaperAddress>>(
                [new(AddressId, "Frau", "Muster", "Erika", "", "", "Seestrasse 5", "", "8001", "Zürich", CountryId, "044 111 22 33", "", "", [])]));
        directory.GetCountriesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OrderPaperCountry>>([new(CountryId, "CH", "Schweiz")]));
        directory.GetUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OrderPaperPerson>>([new(ClerkId, "Anna Beispiel", "044 555 66 77", "anna@example.ch")]));
        directory.GetTypeTextsAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string> { [1] = "Möbelwagen", [2] = "Transportversicherung" }));
        directory.GetResourcesAsync(Arg.Any<IReadOnlyCollection<OrderPaperResourceKey>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperResource>>(
                call.Arg<IReadOnlyCollection<OrderPaperResourceKey>>().Select(key => new OrderPaperResource(key.Kind, key.Id, "Träger Hans")).ToList())));
        directory.GetFunctionNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, string>>(
                call.Arg<IReadOnlyCollection<Guid>>().ToDictionary(id => id, _ => "Chauffeur"))));

        var dossiers = Track(Substitute.For<IDossierDirectory>());
        dossiers.IsAvailable.Returns(true);
        dossiers.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new DossierReference(DossierId, 2_261_104_003, CustomerId, DepartmentId, null, new BusinessResponsibles(ClerkId, null, null), Day, null, true, true, null, false));
        var customers = Track(Substitute.For<ICustomerDirectory>());
        customers.IsAvailable.Returns(true);
        customers.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new CustomerReference(CustomerId, 10_017, "Muster AG", AddressId, null, null, 30, false, true));
        var currencies = Track(Substitute.For<ICurrencyRates>());
        currencies.IsAvailable.Returns(true);
        currencies.GetBaseCurrencyAsync(Arg.Any<CancellationToken>()).Returns(new BaseCurrency(Guid.NewGuid(), "CHF"));
        var vatRates = Track(Substitute.For<IOrderVatRates>());
        var departments = Track(Substitute.For<IDepartmentDirectory>());
        departments.IsAvailable.Returns(true);
        departments.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new DepartmentReference(DepartmentId, 305, "BE", true));
        var layouts = Track(Substitute.For<IOrderPrintLayoutSource>());
        layouts.IsAvailable.Returns(true);
        layouts.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<OrderPrintLayout?>(new OrderPrintLayout("Muster", PrintPageSetup.A4Portrait, new PrintLetterhead
            {
                Logo = logo,
                SenderLine = "Muster Umzüge AG · Bahnhofstrasse 1 · 8001 Zürich",
                HeaderRichText = "<p><strong>Muster Umzüge AG</strong><br>Bahnhofstrasse 1<br>8001 Zürich</p>",
                FooterRichText = "<p>Muster Umzüge AG · www.example.ch</p>",
                ShowPageNumbers = true,
            })));
        var users = Track(Substitute.For<IPaperListUsers>());
        users.IsAvailable.Returns(true);

        var clock = Substitute.For<IDateTimeProvider>();
        clock.Today.Returns(Day);
        var settings = MaterialSlipSettings.Original;
        var loader = new OrderPaperSourceLoader(
            orders, tasks, positions, addresses, assignments, carriers, directory, dossiers, customers, currencies, vatRates,
            new PricingOptions(), clock, departments, settings);
        var builder = new OrderPaperBuilder(loader, layouts, _provider.GetRequiredService<IPdfRenderer>(), settings, clock);
        var merger = _provider.GetRequiredService<IPdfMerger>();
        var user = Substitute.For<ICurrentUser>();
        user.Id.Returns(new UserId(PrinterId));
        user.HasPermission(Arg.Any<string>()).Returns(true);

        return kind == OrderPaperKind.OrderSlip
            ? new PrintOrderSlipsHandler(store, orders, tasks, positions, builder, merger, users, user)
                .Handle(new PrintOrderSlips(taskIds, markPrinted), CancellationToken.None)
            : new PrintDeliveryNotesHandler(store, orders, tasks, positions, builder, merger, user)
                .Handle(new PrintDeliveryNotes(taskIds, markPrinted), CancellationToken.None);
    }

    private static Task<IReadOnlyList<T>> Listed<T>(IEnumerable<T> items) => Task.FromResult<IReadOnlyList<T>>(items.ToList());

    private T Track<T>(T substitute)
        where T : class
    {
        _dataAccess.Add(substitute);
        return substitute;
    }

    /// <summary>Anzahl Lesezugriffe: jeder Aufruf einer Methode eines Repositorys oder Ports, die Daten liefert.</summary>
    private int Reads() => _dataAccess.Sum(substitute => substitute.ReceivedCalls().Count(call => call.GetMethodInfo().Name.EndsWith("Async", StringComparison.Ordinal)));

    /// <summary>50 Aufträge mit je zwei Etappen: Material, Leistungen, zwei Adressen, zwei Zuteilungen, ein Verkehrsträger.</summary>
    private void Seed(int taskCount)
    {
        for (var index = 0; _tasks.Count < taskCount; index++)
        {
            var order = OrderEntry.Create(
                OrderEntryId.New(),
                OrderNumbering.Compose(305, 100 + index),
                new OrderOrigin { DepartmentId = DepartmentId, DossierId = DossierId, ExchangeRate = 1m },
                new OrderHeaderData
                {
                    OrderDate = Day,
                    Title = "Umzug Familie Muster",
                    CustomerId = CustomerId,
                    CustomerAddressId = AddressId,
                    ResponsibleUserId = ClerkId,
                    CustomerReference = "PO-77",
                    Phone1 = "044 111 22 33",
                });
            _orders.Add(order);
            _carriers[order.Id] =
            [
                OrderCarrier.Create(OrderCarrierId.New(), order.Id, new OrderCarrierData { SortOrder = 1, CarrierTypeNumber = 1, VolumeM3 = 45m, WeightKg = 4200m }),
            ];
            for (var number = 1; number <= 2 && _tasks.Count < taskCount; number++)
            {
                var task = OrderTask.Create(
                    OrderTaskId.New(),
                    order.Id,
                    number,
                    new OrderTaskData
                    {
                        Name = "Umzug Zürich – Basel",
                        DateFrom = Day,
                        DepotTimeFrom = new TimeOnly(6, 30),
                        DepotTimeTo = new TimeOnly(18, 0),
                        CustomerTimeFrom = new TimeOnly(8, 0),
                        CustomerTimeTo = new TimeOnly(16, 0),
                        Description = "<p>Klavier im 3. OG, Lift vorhanden.</p>",
                        Freight = "<p>Hausrat einer 4½-Zimmer-Wohnung</p>",
                        Volume = "45 m³",
                        Instructions = "Parkbewilligung liegt bei.",
                        ShowInScheduling = true,
                        SchedulingDepartmentId = DepartmentId,
                        InsuranceNumber = 2,
                    },
                    new OrderTaskState(OrderStatusRules.Dispatched));
                _tasks.Add(task);
                _positions[task.Id] =
                [
                    Position(order, task, 2, "Möbelpacker", 3m, 1),
                    Position(order, task, 2, "Möbelwagen 40 m³", 1m, 2),
                    Position(order, task, 1, "Umzugskarton", 40m, 3),
                    Position(order, task, 1, "Seidenpapier", 2m, 4),
                    Position(order, task, 3, "Kleiderbox", 6m, 5),
                    Position(order, task, 3, "Möbeldecke", 20m, 6),
                ];
                _addresses[task.Id] =
                [
                    OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData
                    {
                        Kind = OrderTaskAddressKinds.Loading, Name = "Muster", FirstName = "Erika", Street = "Seestrasse 5", Zip = "8001", City = "Zürich",
                        Floor = "3. OG", Elevator = "ja", Distance = "20 m", Phone1 = "079 000 00 00", Remarks = "Schlüssel beim Hauswart",
                        PrintOnMaterialSlip = true, CountryId = CountryId,
                    }),
                    OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 2, new OrderTaskAddressData
                    {
                        Kind = OrderTaskAddressKinds.Unloading, Name = "Muster", FirstName = "Erika", Street = "Rheinweg 10", Zip = "4058", City = "Basel", Floor = "EG",
                    }),
                ];
                _assignments[task.Id] =
                [
                    Assignment(task, OrderResourceKinds.Employee, leader: true),
                    Assignment(task, OrderResourceKinds.Employee, leader: false),
                ];
            }
        }
    }

    private static OrderPosition Position(OrderEntry order, OrderTask task, int groupType, string name, decimal quantity, int sequence)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence.ToString(CultureInfo.InvariantCulture), name, 1, groupType, false, true, false, null),
            new OrderPositionData { Quantity = quantity, Factor = 1m, UnitPrice = 3m, UnitPriceForeign = 3m, Room = "Wohnzimmer" });
        position.SetDeliveredQuantity(quantity);
        return position;
    }

    private static OrderTaskAssignment Assignment(OrderTask task, int resourceKind, bool leader) =>
        OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = resourceKind,
            ResourceId = Guid.NewGuid(),
            FunctionId = Guid.NewGuid(),
            DateFrom = task.DateFrom,
            DateTo = task.DateFrom,
            IsLeader = leader,
            DepotTimeFrom = new TimeOnly(6, 30),
            DepotTimeTo = new TimeOnly(18, 0),
        });

    // ---- Erfundene Logos ------------------------------------------------------------------------

    /// <summary>Ein Logo aus Flächen, wie ein Schriftzug: komprimiert sich gut (wenige KB).</summary>
    private static PrintImage FlatLogoPng(int width, int height) =>
        Png(width, height, (x, y) => (x / 150) % 2 == 0 && y > height / 4 && y < 3 * height / 4 ? (byte)0x7A : (byte)0xFF, (x, _) => (x / 150) % 2 == 0 ? (byte)0x1F : (byte)0xFF);

    /// <summary>PNG mit 8 Bit je Farbe ohne Transparenz; Rot und Grün nach den Funktionen, Blau = Grün.</summary>
    private static PrintImage Png(int width, int height, Func<int, int, byte> red, Func<int, int, byte> green)
    {
        var raw = new byte[height * (1 + (width * 3))];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            raw[offset++] = 0;
            for (var x = 0; x < width; x++)
            {
                var other = green(x, y);
                raw[offset++] = red(x, y);
                raw[offset++] = other;
                raw[offset++] = other;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8;
        header[9] = 2;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return new PrintImage(png.ToArray(), "image/png");
    }

    private static void Chunk(MemoryStream png, string type, byte[] data)
    {
        var name = Encoding.ASCII.GetBytes(type);
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        png.Write(length);
        png.Write(name);
        png.Write(data);
        var crc = 0xFFFFFFFFu;
        foreach (var value in name.Concat(data))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        var check = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(check, crc ^ 0xFFFFFFFFu);
        png.Write(check);
    }
}
