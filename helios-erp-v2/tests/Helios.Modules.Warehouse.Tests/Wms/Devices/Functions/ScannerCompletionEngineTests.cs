using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;

/// <summary>
/// Abschluss der freien Funktionen mit dem echten Buchungsdienst von Teil 1 (<see cref="WmsBookingFixture"/> mit dem
/// Buchungsweg von LB) durch den Befehl von S1 (Entwurf «Scanner-App» WR-S27: alles oder nichts). Erfundene Werte.
/// </summary>
/// <remarks>
/// Die Speicher von Teil 1 liegen hier im Speicher und kennen kein «ungespeichert»: Was der erste Vorgang geändert hat,
/// bleibt in den Listen sichtbar. In der Datenbank verwirft <c>IStockBookingSession.DiscardUnsavedChanges</c> alle
/// Änderungen des Kontexts, und die eine Speicherung danach (UnitOfWorkBehavior) findet nichts mehr. Die Tests
/// prüfen daher, dass der erste Vorgang wirklich gebucht hat und der Befehl danach genau einmal verwirft.
/// </remarks>
public sealed class ScannerCompletionEngineTests
{
    private static readonly Guid DeviceUserId = Guid.Parse("5f420000-0000-4000-8000-000000000001");

    private readonly WmsBookingFixture fixture = new();
    private readonly MemoryScanDrafts drafts = new();

    private static ScannerTestUser User() =>
        new(DeviceUserId, WmsScannerPermissions.View, WmsScannerPermissions.Edit, WmsScannerPermissions.Delete);

    private ScanDraft Stored(ScanFunction function)
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), DeviceUserId, function);
        drafts.Add(draft);
        return draft;
    }

    private static void Line(ScanDraft draft, string code, Guid itemId, Guid? serialId = null) =>
        draft.AddLine(Guid.NewGuid(), code, serialId, itemId, true, 1m, false, false, DateTimeOffset.UnixEpoch, 2000);

    private Task<Result<ScanCompletionDto>> Complete(ScanDraft draft, IScanFunctionPolicy policy, IWmsBookingEngine engine) =>
        new CompleteScanDraftHandler(drafts, [policy], engine, fixture.Bookings, Substitute.For<IWmsTaskDirectory>(), fixture.Lb.Session, User())
            .Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);

    [Fact]
    public async Task Two_clients_in_one_save_second_refused_discards_the_first_operation_too_WR_S27()
    {
        var bin = fixture.Bin();
        var own = fixture.Item("Vitrine", serials: true);
        var foreign = fixture.Item("Bild", serials: true, client: WmsBookingFixture.OtherClientId);
        var inStock = fixture.Serial("S-1", own, SerialState.InStock, bin);
        fixture.Put(bin, own, 1m);
        var atCustomer = fixture.Serial("B-1", foreign, SerialState.Issued, client: WmsBookingFixture.OtherClientId);
        var engine = fixture.Engine();
        var draft = Stored(ScanFunction.Dispose);
        Line(draft, "S-1", own, inStock.Id.Value);
        Line(draft, "B-1", foreign, atCustomer.Id.Value);

        var completed = await Complete(draft, new DisposePolicy(Substitute.For<IWmsScanLookup>(), engine, fixture.Items), engine);

        completed.IsSuccess.Should().BeTrue(string.Join("; ", completed.Errors.Select(error => error.Message)));
        completed.Value.Booked.Should().BeFalse();
        completed.Value.AlreadyBooked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle()
            .Which.Should().Match<ScanIssueDto>(issue => issue.LineNumber == 2 && issue.Code == "B-1" && issue.Rule == WmsRuleNames.SerialState);

        // Der erste Vorgang (Lagerkunde der ersten Zeile) hat in derselben Speicherung gebucht …
        fixture.Bookings.All.Should().ContainSingle().Which.ClientId.Should().Be(WmsClientId.From(WmsBookingFixture.ClientId));
        inStock.State.Should().Be(SerialState.Disposed);
        fixture.Stock.Movements.Should().ContainSingle();

        // … der Befehl verwirft alles Ungespeicherte genau einmal, die Liste bleibt.
        fixture.Lb.Session.Discards.Should().Be(1);
        drafts.Removed.Should().BeEmpty();
        drafts.Drafts.Should().ContainSingle().Which.Lines.Should().HaveCount(2);
    }

    [Fact]
    public async Task Add_serials_with_a_number_registered_meanwhile_elsewhere_books_nothing_WR_S27()
    {
        var item = fixture.Item("Bildschirm", serials: true);
        var foreign = fixture.Item("Sockel", serials: true, client: WmsBookingFixture.OtherClientId);
        fixture.Serial("SN-2", foreign, client: WmsBookingFixture.OtherClientId);
        var engine = fixture.Engine();
        var draft = Stored(ScanFunction.AddSerials);
        draft.SelectItem(WmsBookingFixture.ClientId, item);
        Line(draft, "SN-1", item);
        Line(draft, "SN-2", item);
        Line(draft, "SN-3", item);

        var completed = await Complete(draft, new AddSerialsPolicy(engine), engine);

        completed.IsSuccess.Should().BeTrue(string.Join("; ", completed.Errors.Select(error => error.Message)));
        completed.Value.Booked.Should().BeFalse("Teil 1 erfasst zeilenweise und meldet SN-2 nur als Warnung; am Gerät gilt alles oder nichts");
        completed.Value.Created.Should().Be(0);
        completed.Value.Issues.Should().ContainSingle()
            .Which.Should().Be(new ScanIssueDto(2, "SN-2", string.Empty, WmsRuleNames.SerialExists, "«SN-2» bereits erfasst."));

        // Teil 1 hat SN-1 und SN-3 erfasst (ungespeichert); der Befehl verwirft sie, die Liste bleibt ganz.
        fixture.Serials.Added.Select(serial => serial.Number).Should().Equal("SN-1", "SN-3");
        fixture.Lb.Session.Discards.Should().Be(1);
        drafts.Removed.Should().BeEmpty();
        draft.Lines.Select(line => line.Code).Should().Equal("SN-1", "SN-2", "SN-3");
    }
}
