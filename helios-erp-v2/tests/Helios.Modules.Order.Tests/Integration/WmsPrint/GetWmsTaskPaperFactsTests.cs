using FluentAssertions;
using Helios.Modules.Order.Application.Integration.WmsPrint;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Extras;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Xunit;

namespace Helios.Modules.Order.Tests.Integration.WmsPrint;

/// <summary>
/// Angebot des Auftrags an den WMS-Druck (Port P-WD1): nur Anmeldung, liest Auftrag, Etappe, Adressen und Namen wie
/// <c>usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS</c>. Werte erfunden.
/// </summary>
public sealed class GetWmsTaskPaperFactsTests : OrderHandlerTestBase
{
    private static readonly Guid ResponsibleId = Guid.Parse("0a0a0000-0000-4000-8000-00000000b001");
    private static readonly Guid OrderAddressId = Guid.Parse("0a0a0000-0000-4000-8000-00000000b002");

    private readonly TestPaperDirectory _directory = new();

    [Fact]
    public async Task Liefert_Kopf_Etappe_Adressen_Sachbearbeiter_mit_E_Mail_und_Auftraggeber()
    {
        var dossier = Dossiers.Add(null, Zurich, number: 20261201001);
        var order = await SeedAsync(dossier.Id, OrderAddressId, "FR");
        var task = await SeedTaskAsync(order, data: new OrderTaskData
        {
            Name = "Anlieferung",
            DateFrom = new DateOnly(2026, 12, 18),
            DateTo = new DateOnly(2026, 12, 19),
            DateTimeText = " vormittags ",
            DepotTimeFrom = new TimeOnly(6, 30),
            CustomerTimeFrom = new TimeOnly(7, 0),
            ShowInScheduling = false,
            Freight = "<p>Glas, <strong>zerbrechlich</strong></p>",
            Instructions = " Vorsicht ",
            InsuranceNumber = 2,
        });
        await AddressAsync(task, 2, OrderTaskAddressKinds.Unloading, "3000", "Bern", "Bundesgasse 1");
        await AddressAsync(task, 1, OrderTaskAddressKinds.Loading, "8000", "Zürich", "Lagerstrasse 1");
        _directory.Users.Add(new OrderPaperPerson(ResponsibleId, "Beispiel Hans", "044 111 11 11", "hans@example.invalid"));
        _directory.Addresses.Add(Address(OrderAddressId, "Muster", "Anna"));

        var result = await Handler().Handle(new GetWmsTaskPaperFacts(order.Id.Value, task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new
        {
            OrderNumber = 300_001,
            OrderTitle = "Ausstellung",
            DossierNumber = 20261201001L,
            DepartmentId = Zurich,
            CustomerLanguage = "fr",
            OrderingPartyName = "Muster Anna",
            ResponsibleName = "Beispiel Hans",
            ResponsiblePhone = "hans@example.invalid",
            ContactName = "Kontakt Eva",
            ContactPhone = "044 000 00 00",
            TaskNumber = 1,
            TaskName = "Anlieferung",
            DateFrom = new DateOnly(2026, 12, 18),
            DateTo = new DateOnly(2026, 12, 19),
            DepotTimeFrom = new TimeOnly(6, 30),
            CustomerTimeFrom = new TimeOnly(7, 0),
            DateTimeText = "vormittags",
            IsShownInScheduling = false,
            RemarkRichText = "<p>Glas, <strong>zerbrechlich</strong></p>",
            Instruction = "Vorsicht",
        });
        result.Value.Addresses.Should().Equal(
            new WmsPaperAddressDto(OrderTaskAddressKinds.Loading, "8000", "Zürich", "Lagerstrasse 1"),
            new WmsPaperAddressDto(OrderTaskAddressKinds.Unloading, "3000", "Bern", "Bundesgasse 1"));
    }

    [Fact]
    public async Task Ohne_E_Mail_das_Telefon_ohne_Auftragsadresse_der_Name_des_Kunden()
    {
        var customer = Customers.Add();
        var order = await SeedAsync(null, null, "de", customer.Id);
        var task = await SeedTaskAsync(order);
        _directory.Users.Add(new OrderPaperPerson(ResponsibleId, "Beispiel Hans", "044 111 11 11", ""));

        var result = await Handler().Handle(new GetWmsTaskPaperFacts(order.Id.Value, task.Id.Value), CancellationToken.None);

        result.Value.ResponsiblePhone.Should().Be("044 111 11 11");
        result.Value.OrderingPartyName.Should().Be("Muster AG");
        result.Value.DossierNumber.Should().BeNull();
        result.Value.Addresses.Should().BeEmpty();
    }

    [Fact]
    public async Task Nur_angemeldet_Etappe_eines_anderen_Auftrags_und_unbekannter_Auftrag_nicht_gefunden()
    {
        var order = await SeedAsync(null, null, "de");
        var other = await SeedOrderAsync(number: 300_002);
        var foreignTask = await SeedTaskAsync(other);

        var anonymous = await Handler(OrderTestUser.Anonymous()).Handle(new GetWmsTaskPaperFacts(order.Id.Value, foreignTask.Id.Value), CancellationToken.None);
        var foreign = await Handler().Handle(new GetWmsTaskPaperFacts(order.Id.Value, foreignTask.Id.Value), CancellationToken.None);
        var unknown = await Handler().Handle(new GetWmsTaskPaperFacts(Guid.NewGuid(), foreignTask.Id.Value), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Etappe");
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Auftrag");
    }

    private GetWmsTaskPaperFactsHandler Handler(OrderTestUser? user = null) =>
        new(Orders, Tasks, Addresses, _directory, Dossiers, Customers, user ?? OrderTestUser.SignedInOnly());

    private async Task<OrderEntry> SeedAsync(Guid? dossierId, Guid? addressId, string language, Guid? customerId = null)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            300_001,
            new OrderOrigin { DepartmentId = Zurich, DossierId = dossierId, Language = language },
            new OrderHeaderData
            {
                OrderDate = Today,
                Title = " Ausstellung ",
                CustomerId = customerId ?? Guid.Parse("0e0e0000-0000-4000-8000-000000000001"),
                CustomerAddressId = addressId,
                ResponsibleUserId = ResponsibleId,
                Contact1 = "Kontakt Eva",
                Phone1 = "044 000 00 00",
            });
        await Orders.AddAsync(order);
        return order;
    }

    private async Task<OrderTask> SeedTaskAsync(OrderEntry order, OrderTaskData data)
    {
        var task = OrderTask.Create(OrderTaskId.New(), order.Id, 1, data, new OrderTaskState(15));
        await Tasks.AddAsync(task);
        return task;
    }

    private async Task AddressAsync(OrderTask task, int sortOrder, int kind, string zip, string city, string street) =>
        await Addresses.AddAsync(OrderTaskAddress.Create(
            OrderTaskAddressId.New(),
            task.Id,
            sortOrder,
            new OrderTaskAddressData { Kind = kind, Zip = zip, City = city, Street = street, Name = "Empfang" }));

    private static OrderPaperAddress Address(Guid id, string name, string firstName) =>
        new(id, "", name, firstName, "", "", "", "", "", "", null, "", "", "", []);
}
