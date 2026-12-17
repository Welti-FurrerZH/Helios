using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Domain;

/// <summary>Scanliste und Artikelnummer-Regel (Entwurf «Scanner-App» 3.2, 3.3, WR-S20 bis WR-S28, WR-S37, WR-S40).</summary>
public sealed class ScanDraftTests
{
    private static readonly Guid User = Guid.Parse("5ca00000-0000-4000-8000-000000000001");
    private static readonly Guid Client = Guid.Parse("5ca00000-0000-4000-8000-0000000000c1");
    private static readonly Guid Chair = Guid.Parse("5ca00000-0000-4000-8000-0000000000a1");
    private static readonly Guid Screws = Guid.Parse("5ca00000-0000-4000-8000-0000000000a2");
    private static readonly Guid Bin = Guid.Parse("5ca00000-0000-4000-8000-0000000000b1");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    internal static ScanDraft Free(ScanFunction function = ScanFunction.StoreIn)
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), User, function);
        draft.SetTenant(Guid.Parse("5ca00000-0000-4000-8000-0000000000f1"));
        return draft;
    }

    private static string Rule(Action action) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Freie_Liste_nur_fuer_die_Funktionen_1_bis_5()
    {
        Rule(() => ScanDraft.OpenFree(ScanDraftId.New(), User, ScanFunction.OrderIssue)).Should().Be(ScanRuleNames.FunctionInvalid);
        Rule(() => ScanDraft.OpenFree(ScanDraftId.New(), Guid.Empty, ScanFunction.StoreIn)).Should().Be(ScanRuleNames.FunctionInvalid);

        var draft = Free(ScanFunction.Dispose);

        draft.Function.Should().Be(ScanFunction.Dispose);
        draft.IsTaskDraft.Should().BeFalse();
        draft.TargetCode.Should().BeEmpty();
    }

    [Fact]
    public void Auftragsliste_nur_fuer_6_und_7_mit_Auftrag_und_Etappe()
    {
        Rule(() => ScanDraft.OpenForTask(ScanDraftId.New(), User, ScanFunction.StoreIn, Guid.NewGuid(), Guid.NewGuid()))
            .Should().Be(ScanRuleNames.FunctionInvalid);
        Rule(() => ScanDraft.OpenForTask(ScanDraftId.New(), User, ScanFunction.OrderIssue, Guid.NewGuid(), Guid.Empty))
            .Should().Be(ScanRuleNames.FunctionInvalid);

        var task = Guid.NewGuid();
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), User, ScanFunction.OrderReceipt, Guid.NewGuid(), task);

        draft.TaskId.Should().Be(task);
        draft.IsTaskDraft.Should().BeTrue();
    }

    [Fact]
    public void Seriennummer_steht_hoechstens_einmal_in_der_Liste_auch_in_anderer_Schreibweise()
    {
        var draft = Free();
        var serial = Guid.NewGuid();
        draft.AddLine(Guid.NewGuid(), "SN-1", serial, Chair, true, 1, false, false, Now, 2000);

        Rule(() => draft.AddLine(Guid.NewGuid(), "sn-1", null, Chair, true, 1, false, false, Now, 2000))
            .Should().Be(ScanRuleNames.SerialDuplicate);
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-1-B", serial, Chair, true, 1, false, false, Now, 2000))
            .Should().Be(ScanRuleNames.SerialDuplicate);
        draft.HasSerial("Sn-1").Should().BeTrue();
        draft.Lines.Should().ContainSingle();
    }

    [Fact]
    public void Mengen_Code_darf_mehrfach_vorkommen_Seriennummer_hat_Menge_1()
    {
        var draft = Free();
        draft.AddLine(Guid.NewGuid(), "M-1", Guid.NewGuid(), Screws, false, 5, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "M-1", Guid.NewGuid(), Screws, false, 3, false, false, Now, 2000);

        draft.ScannedQuantity(Screws).Should().Be(8);
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-9", null, Chair, true, 2, false, false, Now, 2000))
            .Should().Be(ScanRuleNames.SerialQuantityFixed);
        Rule(() => draft.AddLine(Guid.NewGuid(), "M-2", null, Screws, false, 10000, false, false, Now, 2000))
            .Should().Be(ScanRuleNames.QuantityInvalid);
        Rule(() => draft.AddLine(Guid.NewGuid(), "M-2", null, Screws, false, 1.5m, false, false, Now, 2000))
            .Should().Be(ScanRuleNames.QuantityInvalid);
    }

    [Fact]
    public void Dieselbe_Kennung_des_Scans_wird_nicht_zweimal_aufgenommen()
    {
        var draft = Free();
        var scan = Guid.NewGuid();
        draft.AddLine(scan, "SN-1", null, Chair, true, 1, false, false, Now, 2000);

        draft.HasScan(scan).Should().BeTrue();
        draft.FindScan(scan)!.Code.Should().Be("SN-1");
        Rule(() => draft.AddLine(scan, "SN-2", null, Chair, true, 1, false, false, Now, 2000)).Should().Be(ScanRuleNames.ScanRepeated);
    }

    [Fact]
    public void Liste_hat_hoechstens_die_eingestellte_Zahl_Zeilen()
    {
        var draft = Free();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2);
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2);

        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-3", null, Chair, true, 1, false, false, Now, 2)).Should().Be(ScanRuleNames.DraftFull);
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-3", null, Chair, true, 1, false, false, Now, 0)).Should().Be(ScanRuleNames.DraftFull);
    }

    [Fact]
    public void Zeilen_tragen_Nummer_Mandant_und_Zeit_jede_Aenderung_zaehlt()
    {
        var draft = Free();
        var first = draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        var second = draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now.AddMinutes(1), 2000);

        (first.LineNumber, second.LineNumber).Should().Be((1, 2));
        second.TenantId.Should().Be(draft.TenantId);
        second.DraftId.Should().Be(draft.Id);
        second.ScannedAt.Should().Be(Now.AddMinutes(1));
        draft.LineCount.Should().Be(2);
        draft.Revision.Should().Be(2);

        draft.RemoveLine(first.Id);
        var third = draft.AddLine(Guid.NewGuid(), "SN-3", null, Chair, true, 1, false, false, Now, 2000);

        third.LineNumber.Should().Be(3);
        draft.LineCount.Should().Be(2);
        draft.Revision.Should().Be(4);
    }

    [Fact]
    public void Menge_aendern_nur_bei_Mengenartikeln()
    {
        var draft = Free();
        var serial = draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        var quantity = draft.AddLine(Guid.NewGuid(), "M-1", null, Screws, false, 5, false, false, Now, 2000);

        draft.SetQuantity(quantity.Id, 7);
        draft.SetQuantity(quantity.Id, 9, overbookingConfirmed: true);

        quantity.Quantity.Should().Be(9);
        quantity.OverbookingConfirmed.Should().BeTrue();
        Rule(() => draft.SetQuantity(serial.Id, 2)).Should().Be(ScanRuleNames.SerialQuantityFixed);
        Rule(() => draft.SetQuantity(quantity.Id, 0)).Should().Be(ScanRuleNames.QuantityInvalid);
        Rule(() => draft.SetQuantity(Guid.NewGuid(), 2)).Should().Be(ScanRuleNames.LineNotFound);
    }

    [Fact]
    public void Loeschen_einer_Zeile_oder_aller_Zeilen_eines_Artikels()
    {
        var draft = Free();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        var screws = draft.AddLine(Guid.NewGuid(), "M-1", null, Screws, false, 5, false, false, Now, 2000);

        draft.RemoveItem(Chair).Should().Be(2);
        draft.RemoveItem(Chair).Should().Be(0);
        draft.RemoveLine(screws.Id);

        draft.Lines.Should().BeEmpty();
        draft.LineCount.Should().Be(0);
        Rule(() => draft.RemoveLine(screws.Id)).Should().Be(ScanRuleNames.LineNotFound);
    }

    [Fact]
    public void Platz_gilt_fuer_die_ganze_Liste()
    {
        var draft = Free();

        draft.SetTarget(Bin, " ZH-1-A-01 ");
        var revision = draft.Revision;
        draft.SetTarget(Bin, "ZH-1-A-01");

        (draft.TargetLocationId, draft.TargetCode).Should().Be((Bin, "ZH-1-A-01"));
        draft.Revision.Should().Be(revision, "derselbe Platz noch einmal ändert nichts");
        Rule(() => draft.SetTarget(Guid.Empty, "X")).Should().Be(ScanRuleNames.TargetRequired);
        Rule(() => draft.SetTarget(Bin, new string('A', 101))).Should().Be(ScanRuleNames.CodeInvalid);
    }

    [Fact]
    public void Hinzufuegen_Wechsel_des_Artikels_leert_die_Liste_dieselbe_Wahl_nicht()
    {
        var draft = Free(ScanFunction.AddSerials);
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000)).Should().Be(ScanRuleNames.ItemRequired);

        draft.SelectItem(Client, Chair).Should().BeTrue();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.SelectItem(Client, Chair).Should().BeFalse();
        draft.Lines.Should().ContainSingle();
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-2", null, Screws, true, 1, false, false, Now, 2000)).Should().Be(ScanRuleNames.ItemRequired);

        draft.SelectItem(Client, Screws).Should().BeTrue();
        draft.Lines.Should().BeEmpty();
        draft.ItemId.Should().Be(Screws);
        Rule(() => Free().SelectItem(Client, Chair)).Should().Be(ScanRuleNames.FunctionInvalid);
    }

    [Fact]
    public void Hinzufuegen_Lagerkunde_allein_waehlen_nimmt_Artikel_und_Seriennummern_weg_Abgleich_W6()
    {
        // WR-S40 wie AddViewModel.cs:328-341, :383-398: Der Mandant genügt für den Scan der Artikelnummer; ein Wechsel
        // von Mandant oder Gruppe nimmt Artikel und Seriennummern weg.
        var other = Guid.Parse("5ca00000-0000-4000-8000-0000000000c2");
        var draft = Free(ScanFunction.AddSerials);

        draft.SelectClient(Client).Should().BeTrue();
        draft.ClientId.Should().Be(Client);
        draft.ItemId.Should().BeNull();
        draft.SelectClient(Client).Should().BeFalse("derselbe Lagerkunde ohne Artikel ändert nichts");
        var revision = draft.Revision;

        draft.SelectItem(Client, Chair);
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.SelectClient(Client).Should().BeTrue("Wechsel der Gruppe: der Artikel fällt weg, der Lagerkunde bleibt");
        draft.ItemId.Should().BeNull();
        draft.Lines.Should().BeEmpty();
        draft.Revision.Should().BeGreaterThan(revision);

        draft.SelectItem(Client, Chair);
        draft.SelectClient(other).Should().BeTrue();
        draft.ClientId.Should().Be(other);
        draft.ItemId.Should().BeNull();
        Rule(() => draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000)).Should().Be(ScanRuleNames.ItemRequired);
        Rule(() => draft.SelectClient(Guid.Empty)).Should().Be(ScanRuleNames.ItemRequired);
        Rule(() => Free().SelectClient(Client)).Should().Be(ScanRuleNames.FunctionInvalid);
    }

    [Fact]
    public void Zwischenspeichern_ordnet_die_offenen_Zeilen_dem_Fach_zu()
    {
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), User, ScanFunction.OrderReceipt, Guid.NewGuid(), Guid.NewGuid());
        Rule(() => draft.CommitBatch()).Should().Be(ScanRuleNames.NoOpenLines);
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        Rule(() => draft.CommitBatch()).Should().Be(ScanRuleNames.TargetRequired);
        draft.SetTarget(Bin, "ZH-1-A-01");

        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        draft.CommitBatch().Should().Be(2);
        Rule(() => draft.CommitBatch()).Should().Be(ScanRuleNames.NoOpenLines);

        draft.Lines.Select(line => (line.BatchNumber, line.TargetCode)).Should()
            .Equal(((int?)1, "ZH-1-A-01"), ((int?)1, "ZH-1-A-01"));
        draft.Lines.Should().OnlyContain(line => line.IsCommitted && line.TargetLocationId == Bin);
        Rule(() => Free().CommitBatch()).Should().Be(ScanRuleNames.FunctionInvalid);
    }

    [Fact]
    public void Nach_dem_Zwischenspeichern_braucht_der_naechste_Teil_einen_neuen_Platz()
    {
        // Original OrderMoveInViewModel.cs:128 (warehousePath = ""): ohne neuen Platz-Scan kein zweites Zwischenspeichern.
        var second = Guid.Parse("5ca00000-0000-4000-8000-0000000000b2");
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), User, ScanFunction.OrderReceipt, Guid.NewGuid(), Guid.NewGuid());
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.SetTarget(Bin, "ZH-1-A-01");
        draft.CommitBatch().Should().Be(1);

        (draft.TargetLocationId, draft.TargetCode).Should().Be(((Guid?)null, string.Empty));
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        Rule(() => draft.CommitBatch()).Should().Be(ScanRuleNames.TargetRequired);
        draft.UncommittedCount.Should().Be(1);

        draft.SetTarget(Bin, "ZH-1-A-01");
        draft.CommitBatch().Should().Be(1);
        draft.AddLine(Guid.NewGuid(), "SN-3", null, Chair, true, 1, false, false, Now, 2000);
        draft.SetTarget(second, "ZH-1-A-02");
        draft.CommitBatch().Should().Be(1);

        draft.Lines.Select(line => (line.BatchNumber, line.TargetLocationId, line.TargetCode)).Should().Equal(
            ((int?)1, (Guid?)Bin, "ZH-1-A-01"), ((int?)2, (Guid?)Bin, "ZH-1-A-01"), ((int?)3, (Guid?)second, "ZH-1-A-02"));
        draft.TargetCode.Should().BeEmpty();
    }

    [Fact]
    public void Artikelnummer_Regel_prueft_Muster_Art_Reihenfolge_und_Beschreibung()
    {
        var rule = BarcodeRule.Create(Guid.NewGuid(), null, 10, BarcodeMatchKind.Contains, " ima ", BarcodeTransform.SecondSegmentAndTwo, "Etikett IMA");

        rule.Pattern.Should().Be("ima");
        rule.IsActive.Should().BeTrue();
        rule.ToData().Should().Be(new Helios.Modules.Warehouse.Domain.Wms.Devices.Rules.BarcodeRuleData(
            rule.Id, null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo));

        rule.Change(Client, 5, BarcodeMatchKind.LastSegmentStartsWith, "87", BarcodeTransform.None, false, string.Empty);
        (rule.ClientId, rule.SortOrder, rule.IsActive).Should().Be((Client, 5, false));

        Rule(() => rule.Change(null, 1, BarcodeMatchKind.Contains, " ", BarcodeTransform.None, true, "")).Should().Be(ScanRuleNames.RulePatternInvalid);
        Rule(() => rule.Change(null, 1, BarcodeMatchKind.Contains, new string('x', 51), BarcodeTransform.None, true, ""))
            .Should().Be(ScanRuleNames.RulePatternInvalid);
        Rule(() => rule.Change(null, 1, (BarcodeMatchKind)9, "x", BarcodeTransform.None, true, "")).Should().Be(ScanRuleNames.RuleKindInvalid);
        Rule(() => rule.Change(null, -1, BarcodeMatchKind.Contains, "x", BarcodeTransform.None, true, "")).Should().Be(ScanRuleNames.RuleSortOrderInvalid);
        Rule(() => rule.Change(null, 1, BarcodeMatchKind.Contains, "x", BarcodeTransform.None, true, new string('n', 201)))
            .Should().Be(ScanRuleNames.RuleNoteTooLong);
    }
}
