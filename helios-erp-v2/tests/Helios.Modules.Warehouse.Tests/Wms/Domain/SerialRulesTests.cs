using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Domain.Exceptions;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Domain;

/// <summary>Zustandsübergänge, Zustandstexte, Form der Seriennummer und Etikettennummern (WR-20, WR-21, WR-25; 4.11).</summary>
public sealed class SerialRulesTests
{
    private const SerialState S0 = SerialState.Captured;
    private const SerialState S1 = SerialState.InStock;
    private const SerialState S2 = SerialState.InStockReturned;
    private const SerialState S3 = SerialState.Issued;
    private const SerialState S4 = SerialState.Disposed;
    private const SerialState S7 = SerialState.InTransit;

    /// <summary>Die erlaubten Übergänge nach WR-21; jedes andere Paar wird abgelehnt.</summary>
    private static readonly Dictionary<(SerialState, WmsBookingKind), (SerialState Next, bool Warn)> Allowed = new()
    {
        [(S0, WmsBookingKind.Register)] = (S0, false),
        [(S0, WmsBookingKind.Store)] = (S1, false),
        [(S3, WmsBookingKind.Store)] = (S1, false),
        [(S4, WmsBookingKind.Store)] = (S1, true),
        [(S7, WmsBookingKind.Store)] = (S1, false),
        [(S0, WmsBookingKind.Dispose)] = (S4, false),
        [(S1, WmsBookingKind.Dispose)] = (S4, false),
        [(S2, WmsBookingKind.Dispose)] = (S4, false),
        [(S1, WmsBookingKind.RelocateOut)] = (S7, false),
        [(S2, WmsBookingKind.RelocateOut)] = (S7, false),
        [(S7, WmsBookingKind.RelocateIn)] = (S1, false),
        [(S1, WmsBookingKind.Relocate)] = (S1, false),
        [(S2, WmsBookingKind.Relocate)] = (S1, false),
        [(S1, WmsBookingKind.IssueForOrder)] = (S3, false),
        [(S2, WmsBookingKind.IssueForOrder)] = (S3, false),
        [(S0, WmsBookingKind.ReceiveForOrder)] = (S2, false),
        [(S3, WmsBookingKind.ReceiveForOrder)] = (S2, false),
        [(S4, WmsBookingKind.ReceiveForOrder)] = (S2, true),

        // WR-97, C-097: Angleichung an den Bestand – neu erfasst an Lager, überzählige ausgebucht.
        [(S0, WmsBookingKind.AlignStock)] = (S1, false),
        [(S1, WmsBookingKind.AlignStock)] = (S4, false),
        [(S2, WmsBookingKind.AlignStock)] = (S4, false),
    };

    private static (SerialState? Next, string? Rule, bool Warn) Expect(SerialState? next, string? rule, bool warn) => (next, rule, warn);

    public static TheoryData<SerialState, WmsBookingKind> AllPairs()
    {
        var data = new TheoryData<SerialState, WmsBookingKind>();
        foreach (var state in Enum.GetValues<SerialState>())
        {
            foreach (var kind in Enum.GetValues<WmsBookingKind>())
            {
                data.Add(state, kind);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Next_folgt_WR21_fuer_jedes_Paar_aus_Zustand_und_Buchungsart(SerialState current, WmsBookingKind kind)
    {
        var (next, rule, warn) = SerialStateRules.Next(current, kind);

        if (Allowed.TryGetValue((current, kind), out var expected))
        {
            next.Should().Be(expected.Next);
            warn.Should().Be(expected.Warn);
            rule.Should().Be(expected.Warn ? WmsRuleNames.SerialWasDisposed : null);
        }
        else
        {
            next.Should().BeNull();
            warn.Should().BeFalse();
            rule.Should().Be(
                kind == WmsBookingKind.Register ? WmsRuleNames.SerialExists : WmsRuleNames.SerialState);
        }
    }

    [Fact]
    public void Entsorgte_Stuecke_kommen_mit_Warnung_zurueck_F_WK_30()
    {
        SerialStateRules.Next(S4, WmsBookingKind.Store).Should().Be(Expect(S1, WmsRuleNames.SerialWasDisposed, true));
        SerialStateRules.Next(S4, WmsBookingKind.ReceiveForOrder).Should().Be(Expect(S2, WmsRuleNames.SerialWasDisposed, true));
    }

    [Fact]
    public void Freie_Einlagerung_aus_Umlagerung_schliesst_ab_ohne_Warnung()
    {
        SerialStateRules.Next(S7, WmsBookingKind.Store).Should().Be(Expect(S1, null, false));
        SerialStateRules.Next(S7, WmsBookingKind.RelocateIn).Should().Be(Expect(S1, null, false));
    }

    [Theory]
    [MemberData(nameof(AllStates))]
    public void Angleichung_an_Bestand_kennt_nur_0_nach_1_und_1_2_nach_4_WR97_C097(SerialState state)
    {
        var expected = state switch
        {
            S0 => Expect(S1, null, false),
            S1 or S2 => Expect(S4, null, false),
            _ => Expect(null, WmsRuleNames.SerialState, false),
        };

        SerialStateRules.Next(state, WmsBookingKind.AlignStock).Should().Be(expected);
    }

    [Fact]
    public void Angleichung_schreibt_Eingang_beim_Anlegen_und_Ausgang_beim_Ausbuchen_WR97()
    {
        var bin = Helios.Modules.Warehouse.Domain.Locations.StorageLocationId.New();
        var serial = SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, "00000007-00000001", Guid.NewGuid(), WmsClientId.From(Guid.NewGuid()));
        var at = new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

        var inbound = serial.Apply(Align(SerialState.InStock, bin), at, "Admin");
        serial.State.Should().Be(SerialState.InStock);
        serial.LocationId.Should().Be(bin);
        var outbound = serial.Apply(Align(SerialState.Disposed, bin), at.AddMinutes(1), "Admin");

        inbound.Move.Should().Be(SerialMove.Inbound);
        outbound.Move.Should().Be(SerialMove.Outbound);
        outbound.LocationId.Should().Be(bin, "das Journal nennt das Fach, aus dem ausgebucht wurde");
        outbound.Remarks.Should().Be("Angleichung an Bestand");
        serial.State.Should().Be(SerialState.Disposed);
        serial.LocationId.Should().BeNull();
        var again = () => serial.Apply(Align(SerialState.InStock, bin), at.AddMinutes(2), "Admin");
        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WmsRuleNames.SerialState);
    }

    private static SerialTransition Align(SerialState next, Helios.Modules.Warehouse.Domain.Locations.StorageLocationId bin) =>
        new(WmsBookingKind.AlignStock, next, bin, 1m, Guid.NewGuid(), null, null, null, null, string.Empty, "Angleichung an Bestand");

    public static TheoryData<SerialState> AllStates()
    {
        var data = new TheoryData<SerialState>();
        foreach (var state in Enum.GetValues<SerialState>())
        {
            data.Add(state);
        }

        return data;
    }

    [Fact]
    public void Texte_aller_acht_Zustaende_auf_Deutsch()
    {
        Enum.GetValues<SerialState>().Select(state => SerialStateRules.Text(state, "de")).Should().Equal(
            "erfasst", "eingelagert", "eingelagert", "bei Kunde", "entsorgt", "wieder eingelagert", "verkauft", "Umlagerung");
    }

    [Fact]
    public void Texte_in_den_anderen_Sprachen_und_Rueckfall_Deutsch()
    {
        SerialStateRules.Text(S3, "fr").Should().Be("chez le client");
        SerialStateRules.Text(S3, "it").Should().Be("presso il cliente");
        SerialStateRules.Text(S3, "EN").Should().Be("at customer");
        SerialStateRules.Text(S3, "rm").Should().Be("bei Kunde");
        SerialStateRules.Text(S7, string.Empty).Should().Be("Umlagerung");
    }

    [Fact]
    public void Seriennummer_ohne_Leerzeichen_am_Rand_innen_abgelehnt()
    {
        SerialNumberText.Normalize("  AB-123\t").Should().Be(("AB-123", (string?)null));
        SerialNumberText.Normalize("AB 123").Should().Be(((string?)null, WmsRuleNames.SerialNumberSpace));
        SerialNumberText.Normalize("   ").Should().Be(((string?)null, WmsRuleNames.SerialNumberRequired));
        SerialNumberText.Normalize(null).Should().Be(((string?)null, WmsRuleNames.SerialNumberRequired));
    }

    [Fact]
    public void Seriennummer_hoechstens_200_Zeichen()
    {
        var max = new string('S', 200);
        SerialNumberText.Normalize(max).Should().Be((max, (string?)null));
        SerialNumberText.Normalize(max + "S").Should().Be(((string?)null, WmsRuleNames.SerialNumberTooLong));
        SerialNumberText.Message(WmsRuleNames.SerialNumberTooLong).Should().Contain("200");
    }

    [Fact]
    public void Etikettennummer_hat_acht_Stellen_je_Teil()
    {
        SerialLabelNumber.Format(4711, 1).Should().Be("00004711-00000001");
        SerialLabelNumber.Format(99_999_999, 99_999_999).Should().Be("99999999-99999999");
    }

    [Theory]
    [InlineData(100_000_000, 1L)]
    [InlineData(1, 100_000_000L)]
    [InlineData(0, 1L)]
    [InlineData(1, 0L)]
    public void Etikettennummer_Ueberlauf_wird_abgelehnt(int client, long counter)
    {
        var act = () => SerialLabelNumber.Format(client, counter);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WmsRuleNames.SerialLabelOverflow);
    }

    [Fact]
    public void Zaehlerschluessel_je_Lagerkunde()
    {
        WmsCounterKeys.SerialLabel(4711).Should().Be("wms-serial-label:4711");
        var act = () => WmsCounterKeys.SerialLabel(0);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
