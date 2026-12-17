using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;

/// <summary>Aufbau der Tests der freien Funktionen am Scanner mit Ersatz der Verträge von Teil 1 (erfundene Werte).</summary>
internal sealed class ScannerFunctionTestKit
{
    public static readonly Guid UserId = Guid.Parse("5f400000-0000-4000-8000-000000000001");
    public static readonly Guid ClientId = Guid.Parse("5f400000-0000-4000-8000-0000000000c1");
    public static readonly Guid OtherClientId = Guid.Parse("5f400000-0000-4000-8000-0000000000c2");
    public static readonly Guid SerialItemId = Guid.Parse("5f400000-0000-4000-8000-0000000000a1");
    public static readonly Guid OtherSerialItemId = Guid.Parse("5f400000-0000-4000-8000-0000000000a2");
    public static readonly Guid QuantityItemId = Guid.Parse("5f400000-0000-4000-8000-0000000000a3");
    public static readonly Guid ForeignItemId = Guid.Parse("5f400000-0000-4000-8000-0000000000a4");
    public static readonly Guid BinId = Guid.Parse("5f400000-0000-4000-8000-0000000000b1");
    public static readonly Guid OtherBinId = Guid.Parse("5f400000-0000-4000-8000-0000000000b2");

    public ScannerFunctionTestKit()
    {
        // Zustandsregel wie Teil 1 (WmsScanRules), ohne Etappe.
        Lookup.CheckForPurposeAsync(default, default!, default, default)
            .ReturnsForAnyArgs(call => WmsScanRules.Check(call.ArgAt<WmsBookingKind>(0), call.ArgAt<WmsCodeInfo>(1)));
        Lookup.GetItemLocationsAsync(default, default).ReturnsForAnyArgs([]);
        Items.GetManyAsync(default!, default!, default).ReturnsForAnyArgs(call =>
            (IReadOnlyList<WmsItemSummary>)Summaries.Where(item => call.ArgAt<IReadOnlyCollection<Guid>>(0).Contains(item.ItemId)).ToList());
        // Ohne Zeilen (auch beim Umstellen im Test, das den Aufruf mit leeren Argumenten wiederholt): nichts gebucht.
        Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
            call.ArgAt<WmsBookingInput?>(1) is { } input
                ? Result.Ok(Applied(input))
                : Result.Fail<WmsBookingResult>("Keine Buchung."));
        Engine.FindAsync(default, default).ReturnsForAnyArgs((WmsBookingResult?)null);
    }

    public IWmsScanLookup Lookup { get; } = Substitute.For<IWmsScanLookup>();

    public IWmsBookingEngine Engine { get; } = Substitute.For<IWmsBookingEngine>();

    public IWmsItemReader Items { get; } = Substitute.For<IWmsItemReader>();

    public List<WmsItemSummary> Summaries { get; } =
    [
        new(SerialItemId, ClientId, "A-100", "Vitrine", true),
        new(OtherSerialItemId, ClientId, "A-110", "Sockel", true),
        new(QuantityItemId, ClientId, "A-200", "Schrauben", false),
        new(ForeignItemId, OtherClientId, "B-100", "Bild", true),
    ];

    public AddSerialsPolicy AddSerials => new(Engine);

    public StoreInPolicy StoreIn => new(Lookup, Engine, Items);

    public DisposePolicy Dispose => new(Lookup, Engine, Items);

    public TransferOutPolicy TransferOut => new(Lookup, Engine, Items);

    public TransferInPolicy TransferIn => new(Lookup, Engine, Items);

    /// <summary>Alle Regeln von S4.</summary>
    public IScanFunctionPolicy[] Policies => [AddSerials, StoreIn, Dispose, TransferOut, TransferIn];

    /// <summary>Gerätebenutzer mit Rechten (Vorgabe: ansehen, bearbeiten, löschen).</summary>
    public static ScannerTestUser User(params string[] permissions) =>
        new(UserId, permissions.Length == 0 ? [WmsScannerPermissions.View, WmsScannerPermissions.Edit, WmsScannerPermissions.Delete] : permissions);

    /// <summary>Freie Liste.</summary>
    public static ScanDraft Draft(ScanFunction function, Guid? userId = null) => ScanDraft.OpenFree(ScanDraftId.New(), userId ?? UserId, function);

    /// <summary>Eine Zeile wie nach einem Scan.</summary>
    public static ScanDraftLine Scanned(ScanDraft draft, string code, Guid itemId, bool isSerial = true, decimal quantity = 1m) =>
        draft.AddLine(Guid.NewGuid(), code, isSerial ? Guid.NewGuid() : null, itemId, isSerial, quantity, false, false, DateTimeOffset.UnixEpoch, 2000);

    /// <summary>Seriennummer im Zustand (Vorgabe: an Lager im Fach «L1-1-A-01»).</summary>
    public static WmsCodeInfo Serial(string code, SerialState state = SerialState.InStock, Guid? itemId = null, bool withBin = true) =>
        new(
            Guid.NewGuid(),
            code,
            itemId ?? SerialItemId,
            "A-100",
            "Vitrine",
            ClientId,
            true,
            state,
            withBin ? BinId : null,
            withBin ? "L1-1-A-01" : string.Empty,
            null);

    /// <summary>Artikelcode eines Mengenartikels.</summary>
    public static WmsCodeInfo QuantityCode(string code) =>
        new(Guid.NewGuid(), code, QuantityItemId, "A-200", "Schrauben", ClientId, false, SerialState.Captured, null, string.Empty, null);

    /// <summary>Ein erkannter Code.</summary>
    public static ScanClass Known(WmsCodeInfo code, ScanSymbology symbology = ScanSymbology.QrCode) =>
        new(ScanClassKind.KnownCode, code.Code, symbology, null, code, null, []);

    /// <summary>Ein unbekannter Code.</summary>
    public static ScanClass Unknown(string code) => new(ScanClassKind.UnknownCode, code, ScanSymbology.QrCode, null, null, null, []);

    /// <summary>Ein Lagerplatz; ohne Fach mit Regel und Meldung von Teil 1.</summary>
    public static ScanClass Location(string code, Guid? binId) =>
        new(
            ScanClassKind.Location,
            code,
            ScanSymbology.Code128,
            binId is { } id
                ? new WmsBinRefDto(code, id, "Lager 1 / 1 / A / 01", null, string.Empty)
                : new WmsBinRefDto(code, null, string.Empty, WmsRuleNames.LocationCodeInvalid, $"«{code}» ist kein Platzcode «Lager-Geschoss-Regal-Fach»."),
            null,
            null,
            []);

    /// <summary>Eine Artikelnummer mit den Treffern beim Lagerkunden.</summary>
    public static ScanClass ItemNumber(string number, params WmsItemOption[] items) =>
        new(ScanClassKind.ItemNumber, number, ScanSymbology.QrCode, null, null, number, items);

    /// <summary>Ein Scan ohne Menge und Rückfrage.</summary>
    public static ScanRequest Request(decimal? quantity = null) => new(Guid.NewGuid(), "x", null, quantity, ScanConfirmation.None);

    /// <summary>Gelungene Buchung: je Zeile eine Bewegung.</summary>
    public static WmsBookingResult Applied(WmsBookingInput input) =>
        new(input.BookingId, true, false, input.Lines.Count, input.Lines.Count, [], [.. input.Lines.Select(_ => Guid.NewGuid())]);

    /// <summary>Ort mit Bestand eines Kundenartikels.</summary>
    public static WmsItemLocationDto StockAt(Guid binId, string code, decimal quantity) =>
        new(binId, code, quantity, DateTimeOffset.UnixEpoch);
}
