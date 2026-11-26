using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>
/// Durchgehendes Beispiel des Geschäftskern-Vertrags 1.5: «Auftrag hinzufügen» in einem Dossier mit
/// Offerte, auf Ebene der Befehle über <c>ISender</c> mit den echten Handlern der drei Module und den
/// echten Adaptern P-1 bis P-3; Datenzugriff über die Attrappen des <see cref="BusinessFlowHost"/>.
/// Dazu die Fehlerfälle des Vertrags (1.2 S-1, S-2, S-6; gesperrtes Dossier, gelöschte Offerte,
/// fehlendes Recht).
/// </summary>
public sealed class AddOrderToDossierFlowTests
{
    /// <summary>Die Positionen der festen Etappe in der Reihenfolge der Anzeige der Offerte.</summary>
    private static readonly string[] FixedStageInDisplayOrder =
        ["D-100", "D-200", "V-100", "V-200", "V-300", "V-400", "M-100", "L-100", "G-100", "P-600", "P-700", "X-100"];

    [Fact]
    public async Task Der_Host_verbindet_die_Module_ueber_die_Adapter_von_P1_bis_P3()
    {
        using var world = await FlowWorld.CreateAsync();

        world.Host.Resolve<Helios.Modules.Order.Application.Common.Ports.IQuotationHandoverSource>().GetType().Name
            .Should().Be("QuotationHandoverSourceAdapter");
        world.Host.Resolve<Helios.Modules.Order.Application.Common.Ports.IDossierDirectory>().GetType().Name
            .Should().Be("DossierDirectoryAdapter");
        world.Host.Resolve<Helios.Modules.Project.Application.Common.Ports.IDossierOrderGateway>().GetType().Name
            .Should().Be("DossierOrderGatewayAdapter");
    }

    [Fact]
    public async Task Auftrag_hinzufuegen_legt_eine_Abschrift_der_Offerte_an_und_die_Offerte_wechselt_auf_Auftrag_erfasst()
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        result.IsSuccess.Should().BeTrue(Describe(result));

        // Ablauf nach Vertrag 1.5: Schritt 1 liest nur (S-1), Schritte 3 und 4 lesen über P-2 und P-1,
        // Schritt 5 ist die Nachmeldung als letzter Schritt von CreateOrder (S-2) und speichert Auftrag
        // und Offerte, Schritt 6 hat nichts mehr offen, Schritt 7 speichert das Dossier.
        host.Journal.Entries.Should().Equal(
            "→ AddOrderToDossier",
            "→ CreateOrder",
            "→ GetDossierSummaries",
            "← GetDossierSummaries",
            "→ GetOfferSnapshot",
            "← GetOfferSnapshot",
            "→ MarkOfferOrdered (offen: Auftrag)",
            "← MarkOfferOrdered",
            "speichert Auftrag",
            "speichert Offerte",
            "← CreateOrder",
            "← AddOrderToDossier",
            "speichert Dossier");

        // Der Auftrag: Abschrift der Offerte nach Vertrag 2.7.
        var order = host.Orders.Saved.Should().ContainSingle().Subject;
        order.Id.Value.Should().Be(result.Value);
        order.Number.Should().Be((BusinessFlowHost.DepartmentNumber * 100_000) + 1);
        order.DossierId.Should().Be(world.Dossier.Id.Value);
        order.QuotationId.Should().Be(world.Offer.Offer.Id.Value);
        order.QuotationVersion.Should().Be(world.Offer.Offer.EditionNumber);
        order.CustomerId.Should().Be(BusinessSamples.DossierCustomer, "Debitor ist der Kunde des Dossiers");
        order.CustomerAddressId.Should().Be(BusinessSamples.OfferAddress);
        order.AccountAddressId.Should().Be(BusinessSamples.InvoiceAddress);
        (order.DepartmentId, order.BranchId).Should().Be((BusinessSamples.Department, (Guid?)BusinessSamples.Branch));
        (order.ResponsibleUserId, order.ExternalUserId, order.AccountManagerUserId)
            .Should().Be(((Guid?)BusinessSamples.Anna, (Guid?)BusinessSamples.Vera, (Guid?)BusinessSamples.Beat));
        order.Title.Should().Be(world.Offer.Offer.Title);
        order.Language.Should().Be("fr");
        order.OrderDate.Should().Be(BusinessSamples.Today, "Auftragsdatum ist der Tag der Umwandlung");
        order.CurrencyId.Should().Be(BusinessSamples.Euro);
        order.ExchangeRate.Should().Be(BusinessSamples.EuroRate, "der Kurs wird übernommen, nicht neu gelesen");
        order.DiscountPercent.Should().Be(7.5m);
        (order.Discount2Percent, order.Discount3Percent, order.Discount4Percent).Should().Be((0m, 0m, 0m));
        order.CustomerReference.Should().Be("Ref. 2026/17");
        order.InternalCostCenter.Should().Be("KST 4711");

        var tasks = host.OrderTasks.Saved.Where(task => task.OrderId == order.Id).OrderBy(task => task.Number).ToList();
        tasks.Select(task => (task.Number, task.IsOption, task.DateFrom)).Should().Equal(
            (world.Offer.FixedStage.Number, false, new DateOnly(2026, 12, 3)),
            (world.Offer.OptionStage.Number, true, BusinessSamples.Today));
        (tasks[0].CustomerTimeFrom, tasks[0].CustomerTimeTo).Should().Be(((TimeOnly?)new TimeOnly(7, 0), (TimeOnly?)new TimeOnly(17, 30)));
        host.OrderAddresses.Saved.Where(address => address.TaskId == tasks[0].Id).OrderBy(address => address.SortOrder)
            .Select(address => (address.Kind, address.City)).Should().Equal((1, "Zürich"), (2, "Bern"));

        // Positionen: Reihenfolge der Anzeige der Offerte, Beträge unverändert.
        var copied = host.OrderPositions.Saved.Where(position => position.TaskId == tasks[0].Id).OrderBy(position => position.Sequence).ToList();
        copied.Select(position => position.ItemNumber).Should().Equal(FixedStageInDisplayOrder);
        var all = host.OrderPositions.Saved.Where(position => position.OrderId == order.Id).ToList();
        all.Should().HaveCount(world.Offer.Positions.Count);
        foreach (var source in world.Offer.Positions)
        {
            var copy = all.Single(position => position.ItemId == source.ItemId);
            copy.Kind.Should().Be(source.Kind, source.ItemNumber);
            copy.HomeAmounts.Should().Be(new PriceAmounts(source.NetAmount, source.DiscountAmount, 0m, 0m, 0m, source.TotalAmount), source.ItemNumber);
            copy.ForeignAmounts.Should().Be(
                new PriceAmounts(source.NetAmountForeign, source.DiscountAmountForeign, 0m, 0m, 0m, source.TotalAmountForeign),
                source.ItemNumber);
            copy.DeliveredQuantity.Should().Be(0m);
        }

        // Summen über PriceCalculator.Summarize: dieselben wie in der Offerte (T-30 über die Umwandlung).
        var totals = host.OrderTotalsRows.Saved.Should().ContainSingle().Subject;
        totals.HomeAmounts.Should().Be(world.Offer.Result.Prices.LineTotals.Home);
        totals.ForeignAmounts.Should().Be(world.Offer.Result.Prices.LineTotals.Foreign);

        var carrier = host.OrderCarriers.Saved.Should().ContainSingle().Subject;
        carrier.PieceCount.Should().Be(120);
        carrier.ChargeableWeightText.Should().Be("7055");
        carrier.SellAmount.Should().Be(1312.66m);
        carrier.OrderedCalculationLines.Should().ContainSingle();

        // Die Offerte: Status 15 «Auftrag erfasst», Zeitpunkt, Verknüpfung, Journal.
        world.Offer.Offer.StatusNumber.Should().Be(OfferStatus.Ordered);
        world.Offer.Offer.OrderedAt.Should().Be(BusinessSamples.Now);
        host.QuotationStore.SaveSizes.Should().Equal([3], "Offerte, Verknüpfung und Journal in einer Klammer");
        var link = host.OfferOrderLinks.Saved.Should().ContainSingle().Subject;
        (link.OfferId, link.OrderId).Should().Be((world.Offer.Offer.Id, order.Id.Value));
        host.OfferJournal.Saved.Should().ContainSingle(entry => entry.Kind == OfferEventKind.Ordered);

        // Das Dossier: Verknüpfung mit der Auftrags-Checkliste und deren Schritte.
        var dossierOrder = host.DossierOrders.Saved.Should().ContainSingle().Subject;
        (dossierOrder.DossierId, dossierOrder.OrderId, dossierOrder.ChecklistId)
            .Should().Be((world.Dossier.Id, (Guid?)order.Id.Value, (Guid?)world.Checklist.Id.Value));
        StepsOf(host, dossierOrder).Should().Equal(world.Checklist.AllStepsInOrder.Select(point => point.Id));
    }

    [Fact]
    public async Task Ein_zweiter_Auftrag_im_selben_Dossier_ist_wieder_eine_Abschrift_und_eine_weitere_Verknuepfung_der_Offerte()
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;

        var first = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));
        host.Clock.UtcNow = BusinessSamples.Now.AddHours(2);
        var second = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        first.IsSuccess.Should().BeTrue(Describe(first));
        second.IsSuccess.Should().BeTrue(Describe(second));
        host.Orders.Saved.Select(order => (order.QuotationId, order.DossierId)).Should().AllBeEquivalentTo(
            ((Guid?)world.Offer.Offer.Id.Value, (Guid?)world.Dossier.Id.Value));
        host.Orders.Saved.Select(order => order.Number).Should().OnlyHaveUniqueItems();
        host.OrderPositions.Saved.Should().HaveCount(2 * world.Offer.Positions.Count);
        host.OfferOrderLinks.Saved.Select(link => link.OrderId).Should().Equal(first.Value, second.Value);
        world.Offer.Offer.OrderedAt.Should().Be(BusinessSamples.Now, "OrderedAt gilt nur beim ersten Auftrag");
        host.OfferJournal.Saved.Select(entry => entry.Details).Last().Should().StartWith("Weiterer Auftrag erfasst");
        host.DossierOrders.Saved.Should().HaveCount(2);
    }

    // ---- S-1: Prüfungen vor dem Schreibaufruf -----------------------------------------------

    public static TheoryData<string, string> RejectedBeforeTheOrderIsCreated => new()
    {
        { "Checkliste mit «Projekt»", "project.dossier_order.checklist_not_for_order" },
        { "Checkliste einer anderen Sparte", "project.dossier_order.checklist_branch_mismatch" },
        { "Kunde gesperrt", "project.dossier_order.customer_blocked" },
        { "Dossier inaktiv", "project.dossier_order.dossier_locked" },
        { "Dossier abgeschlossen", "project.dossier_order.dossier_locked" },
    };

    [Theory]
    [MemberData(nameof(RejectedBeforeTheOrderIsCreated))]
    public async Task S1_Das_Dossier_prueft_vor_dem_Schreibaufruf_und_ruft_den_Auftrag_nicht_auf(string situation, string rule)
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        var checklist = world.Checklist;
        switch (situation)
        {
            case "Checkliste mit «Projekt»":
                checklist = host.SeedOrderChecklist("Umzug Projekt", isProject: true);
                break;
            case "Checkliste einer anderen Sparte":
                checklist = host.SeedOrderChecklist("Lager Auftrag", branchId: BusinessSamples.OtherBranch);
                break;
            case "Kunde gesperrt":
                host.DossierCustomerInfos[BusinessSamples.DossierCustomer] = host.DossierCustomerInfos[BusinessSamples.DossierCustomer] with { IsBlocked = true };
                break;
            case "Dossier inaktiv":
                world.Dossier.SetActive(false);
                break;
            case "Dossier abgeschlossen":
                world.Dossier.SetClosingDate(BusinessSamples.Today.AddDays(-1));
                break;
        }

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, checklist.Id.Value));

        result.IsFailed.Should().BeTrue();
        Rules(result).Should().Contain(rule);
        host.Journal.Entries.Should().Equal("→ AddOrderToDossier", "← AddOrderToDossier: Fehler");
        NothingSaved(host);
    }

    [Fact]
    public async Task Gesperrtes_Dossier_Auch_der_Auftrag_selbst_lehnt_ueber_P2_ab_bevor_er_die_Offerte_liest()
    {
        // CreateOrder ohne den Weg über das Dossier (z. B. eine veraltete Oberfläche): Der Auftrag
        // prüft die Sperre selbst über GetDossierSummaries (Vertrag 2.9, P-2).
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        world.Dossier.SetClosingDate(BusinessSamples.Today.AddDays(-3));

        var result = await host.SendAsync(new CreateOrder(world.Dossier.Id.Value, world.Offer.Offer.Id.Value));

        result.IsFailed.Should().BeTrue();
        Rules(result).Should().Contain("order.order.dossier_locked");
        host.Journal.Entries.Should().Equal(
            "→ CreateOrder",
            "→ GetDossierSummaries",
            "← GetDossierSummaries",
            "← CreateOrder: Fehler");
        NothingSaved(host);
    }

    [Fact]
    public async Task Geloeschte_Offerte_Nichts_entsteht_und_die_Meldung_der_Offerte_geht_unveraendert_an_den_Benutzer()
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        world.Offer.Offer.MarkDeleted(BusinessSamples.Now, "beat");

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        host.Journal.Entries.Should().Equal(
            "→ AddOrderToDossier",
            "→ CreateOrder",
            "→ GetDossierSummaries",
            "← GetDossierSummaries",
            "→ GetOfferSnapshot",
            "← GetOfferSnapshot: Fehler",
            "← CreateOrder: Fehler",
            "← AddOrderToDossier: Fehler");
        NothingSaved(host);
    }

    [Theory]
    [InlineData(OrderPermissions.Edit, "← CreateOrder: Fehler")]
    [InlineData(OfferPermissions.View, "← GetOfferSnapshot: Fehler")]
    public async Task Kein_Recht_Ohne_Recht_des_Auftrags_oder_Leserecht_der_Offerte_entsteht_nichts(string missing, string failedAt)
    {
        // Vertrag M-9 (Annahme N-1): Wer im Dossier einen Auftrag anlegt, braucht auch das Recht des
        // Auftrags; die Abschrift liest die Offerte mit ihrem Leserecht.
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        host.User.Revoke(missing);

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        host.Journal.Entries.Should().Contain(failedAt).And.EndWith("← AddOrderToDossier: Fehler");
        NothingSaved(host);
    }

    // ---- S-2: Nachmeldung an die Offerte scheitert -------------------------------------------

    [Fact]
    public async Task S2_Konflikt_an_der_Offerte_Der_Auftrag_gilt_trotzdem_und_der_Abgleich_holt_die_Meldung_nach()
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        host.QuotationStore.FailNextSaveWithConflict();

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        // Der Kontext der Offerte verwirft seine Änderungen beim Konflikt (HeliosDbContext); die
        // Klammern von CreateOrder und AddOrderToDossier speichern danach ohne erneuten Konflikt.
        result.IsSuccess.Should().BeTrue(Describe(result));
        host.Journal.Entries.Should().Equal(
            "→ AddOrderToDossier",
            "→ CreateOrder",
            "→ GetDossierSummaries",
            "← GetDossierSummaries",
            "→ GetOfferSnapshot",
            "← GetOfferSnapshot",
            "→ MarkOfferOrdered (offen: Auftrag)",
            "← MarkOfferOrdered",
            "speichert Auftrag",
            "Konflikt Offerte",
            "← CreateOrder",
            "← AddOrderToDossier",
            "speichert Dossier");
        var order = host.Orders.Saved.Should().ContainSingle().Subject;
        host.DossierOrders.Saved.Should().ContainSingle().Which.OrderId.Should().Be(order.Id.Value);
        host.DossierSteps.Saved.Should().HaveCount(world.Checklist.AllStepsInOrder.Count);
        host.OfferOrderLinks.Saved.Should().BeEmpty();
        host.QuotationStore.SaveSizes.Should().BeEmpty("die Offerte bleibt, wie sie war");
        host.Logs.Entries.Should().Contain(entry =>
            entry.Level == LogLevel.Warning && entry.Category.EndsWith(nameof(CreateOrderHandler), StringComparison.Ordinal));

        // S-5: Der Abgleich meldet den Auftrag in einer späteren Anfrage nach.
        host.User.Grant("system.administrator");
        var reconciled = await host.SendAsync(new ReconcileQuotationLinks());

        reconciled.IsSuccess.Should().BeTrue(Describe(reconciled));
        reconciled.Value.Should().Be(new ReconcileQuotationLinksResult(Marked: 1, Released: 0, Failed: 0));
        host.OfferOrderLinks.Saved.Should().ContainSingle().Which.OrderId.Should().Be(order.Id.Value);
        host.QuotationStore.SaveSizes.Should().Equal([3], "Offerte, Verknüpfung und Journal mit der Klammer der Nachmeldung");
        world.Offer.Offer.StatusNumber.Should().Be(OfferStatus.Ordered);
    }

    [Fact]
    public async Task S2_Die_Attrappe_bildet_den_Stand_ohne_Verwerfen_nach_Die_aeussere_Klammer_scheiterte_dann_erneut()
    {
        // Gegenprobe zur Attrappe: So verlief der Ablauf, bevor HeliosDbContext seine Änderungen bei
        // einem Konflikt verwarf (Bericht V3-A). Der Auftrag ist gespeichert, das Dossier nicht.
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        host.QuotationStore.DiscardsOnConflict = false;
        host.QuotationStore.FailNextSaveWithConflict();

        var act = () => host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        await act.Should().ThrowAsync<ConcurrencyConflictException>();
        host.Journal.Entries.Count(entry => entry == "Konflikt Offerte").Should().Be(2);
        host.Orders.Saved.Should().ContainSingle();
        host.DossierOrders.Saved.Should().BeEmpty();
    }

    // ---- S-6: Auftrag entstanden, Verknüpfung gescheitert -------------------------------------

    [Fact]
    public async Task S6_Scheitert_die_Verknuepfung_bleibt_der_Auftrag_erscheint_ohne_Checkliste_und_laesst_sich_nachtragen()
    {
        using var world = await FlowWorld.CreateAsync();
        var host = world.Host;
        var replacement = host.SeedOrderChecklist("Umzug Auftrag (neu)");

        // Die Checkliste wird gelöscht, während der Auftrag entsteht: Die Prüfung (1. Zugriff) besteht,
        // das Anlegen der Schritte (2. Zugriff) scheitert.
        host.OnChecklistLookup = (checklist, lookup) =>
        {
            if (lookup == 2 && checklist == world.Checklist)
            {
                checklist.MarkDeleted(BusinessSamples.Now, "beat");
            }
        };

        var result = await host.SendAsync(new AddOrderToDossier(world.Dossier.Id.Value, world.Checklist.Id.Value));

        result.IsFailed.Should().BeTrue();
        Rules(result).Should().Contain("project.dossier_order.checklist_not_linked");
        host.Journal.Entries.Should().EndWith(new[] { "speichert Auftrag", "speichert Offerte", "← CreateOrder", "← AddOrderToDossier: Fehler" });
        var order = host.Orders.Saved.Should().ContainSingle().Subject;
        order.DossierId.Should().Be(world.Dossier.Id.Value);
        host.OfferOrderLinks.Saved.Should().ContainSingle();
        host.ProjectStore.SaveSizes.Should().BeEmpty();
        host.DossierOrders.Items.Should().BeEmpty("die offene Verknüpfung ist mit der Anfrage verworfen");

        // Das Dossier zeigt den Auftrag aus der Wahrheit des Auftrags, «ohne Checkliste» (S-4, S-6).
        host.OnChecklistLookup = null;
        var rows = await host.SendAsync(new ListDossierOrders(world.Dossier.Id.Value));
        rows.IsSuccess.Should().BeTrue(Describe(rows));
        var row = rows.Value.Should().ContainSingle().Subject;
        (row.OrderId, row.DossierOrderId, row.ChecklistId, row.IsOrderMissing).Should().Be(((Guid?)order.Id.Value, (Guid?)null, (Guid?)null, false));

        // «Checkliste nachtragen».
        var ensured = await host.SendAsync(new EnsureDossierOrderLink(world.Dossier.Id.Value, order.Id.Value, replacement.Id.Value));

        ensured.IsSuccess.Should().BeTrue(Describe(ensured));
        var link = host.DossierOrders.Saved.Should().ContainSingle().Subject;
        (link.OrderId, link.ChecklistId).Should().Be(((Guid?)order.Id.Value, (Guid?)replacement.Id.Value));
        StepsOf(host, link).Should().Equal(replacement.AllStepsInOrder.Select(point => point.Id));
        var after = await host.SendAsync(new ListDossierOrders(world.Dossier.Id.Value));
        after.Value.Should().ContainSingle().Which.ChecklistId.Should().Be(replacement.Id.Value);
    }

    // ---- Hilfen ------------------------------------------------------------------------------

    private static IEnumerable<ProjectChecklistStepId> StepsOf(BusinessFlowHost host, DossierOrder link) =>
        host.DossierSteps.Saved
            .Where(step => step.DossierOrderId == link.Id && !step.IsDeleted)
            .Select(step => step.ChecklistStepId);

    private static void NothingSaved(BusinessFlowHost host)
    {
        host.OrderStore.SaveSizes.Should().BeEmpty("kein Auftrag entsteht");
        host.ProjectStore.SaveSizes.Should().BeEmpty("das Dossier bleibt unverändert");
        host.QuotationStore.SaveSizes.Should().BeEmpty("die Offerte bleibt unverändert");
        host.DrawnNumbers.Should().BeEmpty("die Auftragsnummer wird erst nach allen Prüfungen gezogen");
        host.Orders.Items.Should().BeEmpty();
    }

    private static IEnumerable<string> Rules(IResultBase result) =>
        result.Errors
            .SelectMany(error => error.Reasons.OfType<IError>().Prepend(error))
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .OfType<string>();

    private static string Describe(IResultBase result) =>
        string.Join("; ", result.Errors.Select(error => error.Message));

    /// <summary>Host mit einer gerechneten Offerte in Fremdwährung, einem Dossier, das sie führt, und einer Auftrags-Checkliste.</summary>
    private sealed class FlowWorld : IDisposable
    {
        private FlowWorld(BusinessFlowHost host, OfferSample offer, Dossier dossier, ProjectChecklist checklist)
        {
            Host = host;
            Offer = offer;
            Dossier = dossier;
            Checklist = checklist;
        }

        public BusinessFlowHost Host { get; }

        public OfferSample Offer { get; }

        public Dossier Dossier { get; }

        public ProjectChecklist Checklist { get; }

        public static async Task<FlowWorld> CreateAsync()
        {
            var host = new BusinessFlowHost();
            var offer = await OfferSample.CreateAsync(BusinessSamples.Scenarios["Fremdwährung mit Gesamtrabatt 7.5 %"], BusinessSamples.AllKinds());
            host.SeedOffer(offer, Carrier(offer.Offer));
            return new FlowWorld(host, offer, host.SeedDossier(offer.Offer), host.SeedOrderChecklist());
        }

        public void Dispose() => Host.Dispose();

        private static OfferCarrierDto Carrier(Offer offer) =>
            new()
            {
                Id = Guid.NewGuid(),
                OfferId = offer.Id.Value,
                LegacyId = null,
                Version = 5,
                SortOrder = 1,
                CarrierTypeNumber = 3,
                Description = "FCL 20'",
                ShippingAddressId = Guid.NewGuid(),
                ShippingContactId = null,
                Duration = "6 Wochen",
                VolumeM3 = 30.5m,
                VolumeCuft = 1077m,
                WeightCuft = 7001m,
                WeightKg = 3200m,
                WeightLbs = 7055m,
                CollisCount = 120,
                PickupDate = new DateOnly(2026, 12, 1),
                DeliveryDate = new DateOnly(2027, 1, 20),
                PackingDate = new DateOnly(2026, 11, 30),
                Airline = string.Empty,
                ShipName = "MSC Aurora",
                Awb = string.Empty,
                BillOfLadingNo = "BL-1",
                SealNo = "S-1",
                ContainerNo = "MSCU1234567",
                EtsDate = new DateOnly(2026, 12, 5),
                EtsCity = "Basel",
                EtaDate = new DateOnly(2027, 1, 15),
                EtaCity = "New York",
                ChargeableWeightText = "7055",
                MotorVehicleText = "VW Golf",
                LiftvanCount = 2,
                SkyboxCount = 1,
                IsPrint = true,
                IsActive = true,
                IsApproved = true,
                ApprovedByUserId = BusinessSamples.Anna,
                ApprovedAt = BusinessSamples.Now.AddDays(-1),
                CostAmountForeign = 1200m,
                CostAmount = 1141.44m,
                MarginPercent = 15m,
                MarginAmount = 171.22m,
                SalesAmount = 1312.66m,
                ExtrasSalesAmount = 40m,
                VatAmount = 106.33m,
                MarginOverrideKind = MarginOverrideKind.None,
                MarginOverrideValue = 0m,
                IsCalculationLocked = true,
                Lines =
                [
                    new OfferCalculationLineDto
                    {
                        Id = Guid.NewGuid(),
                        Version = 3,
                        LegacyId = null,
                        Kind = CalculationLineKind.Cost,
                        TemplateLineId = Guid.NewGuid(),
                        SortOrder = 1,
                        Description = "Seefracht",
                        AgentCustomerId = Guid.NewGuid(),
                        CurrencyId = Guid.NewGuid(),
                        ExchangeRate = 0.9512m,
                        CalcCode = "SEA",
                        Quantity = 1m,
                        PriceForeign = 1200m,
                        AmountForeign = 1200m,
                        Price = 1141.44m,
                        Amount = 1141.44m,
                        MarginPercent = 15m,
                        MarginAmount = 171.22m,
                        IsMarginPercentManual = true,
                        IsMarginAmountManual = false,
                        SalesPrice = 1312.66m,
                        SalesAmount = 1312.66m,
                        VatCodeId = BusinessSamples.VatA,
                        VatRatePercent = 8.1m,
                        VatAmount = 106.33m,
                        ActualQuantity = 1m,
                        ActualAmount = 1150m,
                        IsIncluded = true,
                        CostSource = CalculationCostSource.Manual,
                        IsPriceLocked = true,
                        StageIds = [],
                    },
                ],
            };
    }
}
