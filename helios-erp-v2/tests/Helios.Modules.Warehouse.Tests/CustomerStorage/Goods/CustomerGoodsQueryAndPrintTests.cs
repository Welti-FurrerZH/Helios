using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Goods;

/// <summary>Liste, ein Gut und Güterliste der Maske «Güter» (R-KL-34, 5.8).</summary>
public sealed class CustomerGoodsQueryAndPrintTests
{
    private static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    [Fact]
    public async Task Liste_blaettert_begrenzt_die_Seitengroesse_und_zeigt_Pfad_und_Saldo_R_KL_34()
    {
        var kit = new GoodsTestKit();
        var stored = kit.Add(StorageSamples.StoredGood(quantity: 6m));
        kit.Add(StorageSamples.NewGood(quantity: 2m, uniqueNumber: 1002, label: 30));

        var result = await kit.SearchHandler().Handle(new SearchCustomerGoods(StorageSamples.CustomerId, "  ", 0, 5000), default);

        result.IsSuccess.Should().BeTrue();
        kit.Store.LastSearch.Should().Be((StorageSamples.CustomerId, (string?)null, 1, CustomerGoodsLimits.MaxPageSize));
        result.Value.TotalCount.Should().Be(2);
        var first = result.Value.Items[0];
        first.Id.Should().Be(stored.Id.Value);
        first.LocationPath.Should().Be("Zürich/EG/F01");
        first.Balance.Should().Be(6m);
        first.IsStored.Should().BeTrue();
        first.CanChangeQuantity.Should().BeFalse();
        var second = result.Value.Items[1];
        second.Balance.Should().Be(0m);
        second.LocationPath.Should().BeEmpty();
        second.CanChangeQuantity.Should().BeTrue();
    }

    [Fact]
    public async Task Liste_ohne_Recht_ansehen_ist_verboten()
    {
        var kit = new GoodsTestKit();

        var result = await kit.SearchHandler(GoodsTestKit.User()).Handle(new SearchCustomerGoods(StorageSamples.CustomerId, null, 1, 50), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ein_fehlendes_Gut_meldet_nicht_gefunden()
    {
        var kit = new GoodsTestKit();

        var result = await kit.GetHandler().Handle(new GetCustomerGood(Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Gueter_nach_Id_in_der_Reihenfolge_der_Ids_ohne_fehlende_und_geloeschte()
    {
        // Für die Oberfläche nach «Neu»: die neuen Güter oben in der Liste (KE 5.8).
        var kit = new GoodsTestKit();
        var created = await kit.CreateHandler().Handle(new CreateCustomerGoods(StorageSamples.CustomerId, 3, false), default);
        created.IsSuccess.Should().BeTrue();
        kit.Store.Goods.AddRange(kit.Goods.Added);
        var deleted = kit.Add(StorageSamples.NewGood(uniqueNumber: 1009, label: 99));
        deleted.MarkDeleted(StorageSamples.Now, "tester");
        var ids = created.Value.Reverse().Append(Guid.NewGuid()).Append(deleted.Id.Value).ToList();

        var result = await kit.ByIdsHandler().Handle(new ListCustomerGoodsByIds(ids), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(good => good.Id).Should().Equal(created.Value.Reverse());
        result.Value.Select(good => good.LabelNumber).Should().Equal(103, 102, 101);
        kit.Store.ByIdsCalls.Should().ContainSingle().Which.Should().HaveCount(5);
    }

    [Fact]
    public async Task Gueter_nach_Id_ohne_Recht_ansehen_ist_verboten_und_hoechstens_200()
    {
        var kit = new GoodsTestKit();
        var validator = new ListCustomerGoodsByIdsValidator();
        var id = Guid.NewGuid();

        var result = await kit.ByIdsHandler(GoodsTestKit.User()).Handle(new ListCustomerGoodsByIds([id]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        validator.Validate(new ListCustomerGoodsByIds([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())])).IsValid.Should().BeFalse();
        validator.Validate(new ListCustomerGoodsByIds([id, id])).IsValid.Should().BeFalse();
        validator.Validate(new ListCustomerGoodsByIds([Guid.Empty])).IsValid.Should().BeFalse();
        validator.Validate(new ListCustomerGoodsByIds([])).IsValid.Should().BeFalse();
        validator.Validate(new ListCustomerGoodsByIds([.. Enumerable.Range(0, 200).Select(_ => Guid.NewGuid())])).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Gueterliste_druckt_den_Saldo_nur_fuer_Gueter_an_Lager()
    {
        // Original (usp_CUST_LL_GetCustRentGoods): decQty - decQtyReturned auch ohne Lagerort; berichtigt: Bestand an Lager.
        var stored = StorageSamples.StoredGood(quantity: 6m);
        var notStored = StorageSamples.NewGood(quantity: 3m, uniqueNumber: 1002, label: 30);
        var input = new GoodsListInput(
            null,
            "de",
            [new GoodsListRow(stored, 30000001, "Zürich/EG/F01"), new GoodsListRow(notStored, null, string.Empty)],
            StorageSamples.Day);

        var document = GoodsListComposer.Compose(input);

        var table = document.Blocks.OfType<PrintTable>().Should().ContainSingle().Subject;
        table.Columns.Select(column => column.Header).Should().Equal(
            "Nr.", "Etiketten-Nr.", "Auftrag", "Beschreibung", "Eigentümer", "Menge", "Rücknahme", "Saldo", "Lagerort", "Ersteinlagerung");
        table.Rows[0].Cells.Should().Equal("1001", "12", "300-00001", "Sofa", string.Empty, "6", "0", "6", "Zürich/EG/F01", "30.11.2026");
        table.Rows[1].Cells[7].Should().Be("0");
        table.Rows[1].Cells[2].Should().BeEmpty();
        var total = table.Rows[^1];
        total.Style.Should().Be(PrintRowStyle.Total);
        total.Cells[5].Should().Be("9");
        total.Cells[7].Should().Be("6");
        document.Page.WidthMm.Should().BeGreaterThan(document.Page.HeightMm);
    }

    [Theory]
    [InlineData("fr", "Liste des biens", "Solde")]
    [InlineData("IT", "Elenco dei beni", "Saldo")]
    [InlineData("en", "List of goods", "Balance")]
    [InlineData("xx", "Güterliste", "Saldo")]
    [InlineData(null, "Güterliste", "Saldo")]
    public void Gueterliste_in_der_Sprache_der_Adresse(string? language, string title, string balance)
    {
        var input = new GoodsListInput(null, language ?? string.Empty, [new GoodsListRow(StorageSamples.NewGood(), null, string.Empty)], StorageSamples.Day);

        var document = GoodsListComposer.Compose(input);

        document.Title.Should().Be(title);
        document.Blocks.OfType<PrintTable>().Single().Columns[7].Header.Should().Be(balance);
    }

    [Fact]
    public async Task Drucken_liefert_das_PDF_in_der_Sprache_des_Kunden_mit_Auftrag_und_Dateiname()
    {
        var kit = new GoodsTestKit();
        kit.Add(StorageSamples.StoredGood(quantity: 6m));
        kit.Store.LineOrders[StorageSamples.Line] = new GoodsLineOrder(GoodsTestKit.OrderId, 30000001);

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be($"Güterliste-{GoodsTestKit.CustomerNumber}.pdf");
        result.Value.PageCount.Should().Be(2);
        var document = kit.Rendered.Should().ContainSingle().Subject;
        document.Language.Should().Be("fr");
        document.Info.Should().Contain(new PrintInfoLine("Client", $"{GoodsTestKit.CustomerNumber} Muster AG"));
        document.Blocks.OfType<PrintTable>().Single().Rows[0].Cells[2].Should().Be("300-00001");
    }

    [Fact]
    public async Task Drucken_ohne_Gueter_meldet_nichts_zu_drucken()
    {
        var kit = new GoodsTestKit();

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        RuleOf(result).Should().Be(BuildGoodsListHandler.NothingToPrintRule);
        kit.Rendered.Should().BeEmpty();
    }

    [Fact]
    public void Gueterliste_in_Teilen_traegt_Teil_n_von_m_und_die_Summe_aller_Gueter_im_letzten_Teil()
    {
        var goods = Enumerable.Range(0, 5)
            .Select(index => new GoodsListRow(StorageSamples.NewGood(quantity: 1m + index, uniqueNumber: 2001 + index, label: 21 + index), null, string.Empty))
            .ToList();
        var input = new GoodsListInput(null, "de", goods, StorageSamples.Day);

        var parts = GoodsListComposer.ComposeParts(input, 2);

        parts.Should().HaveCount(3);
        parts.Select(part => part.Blocks.OfType<PrintTable>().Single().Rows.Count).Should().Equal(2, 2, 2);
        parts.Select(part => part.Info.Single(line => line.Label == "Teil").Value).Should().Equal("1 von 3", "2 von 3", "3 von 3");
        parts[0].Blocks.OfType<PrintTable>().Single().Rows.Should().OnlyContain(row => row.Style != PrintRowStyle.Total);
        var last = parts[2].Blocks.OfType<PrintTable>().Single().Rows;
        last[0].Cells[0].Should().Be("2005");
        last[^1].Style.Should().Be(PrintRowStyle.Total);
        last[^1].Cells[1].Should().Be("5 Güter");
        last[^1].Cells[5].Should().Be("15");
        GoodsListComposer.ComposeParts(input, 5).Should().ContainSingle().Which.Info.Should().NotContain(line => line.Label == "Teil");
    }

    [Fact]
    public async Task Drucken_von_mehr_als_einem_Teil_fuegt_die_Teile_zu_einem_PDF_zusammen()
    {
        // Das Original druckte alle Güter; ein Dokument fasst höchstens 5'000 Tabellenzeilen.
        var kit = new GoodsTestKit();
        for (var index = 0; index <= CustomerGoodsLimits.PrintPartGoods; index++)
        {
            kit.Store.Goods.Add(CustomerGood.Create(StorageSamples.CustomerId, 10_000 + index, 1 + index, false));
        }

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        result.IsSuccess.Should().BeTrue();
        kit.Rendered.Should().HaveCount(2);
        kit.Rendered[0].Blocks.OfType<PrintTable>().Single().Rows.Should().HaveCount(CustomerGoodsLimits.PrintPartGoods);
        kit.Rendered[1].Blocks.OfType<PrintTable>().Single().Rows.Should().HaveCount(2);
        kit.Rendered[1].Info.Should().Contain(new PrintInfoLine("Partie", "2 sur 2"));
        var merged = kit.Merged.Should().ContainSingle().Subject;
        merged.Title.Should().Be("Liste des biens");
        merged.Files.Select(file => file[2]).Should().Equal((byte)1, (byte)2);
        result.Value.Content.Should().Equal(new byte[] { 9, 9 });
        result.Value.PageCount.Should().Be(4);
        result.Value.FileName.Should().Be($"Güterliste-{GoodsTestKit.CustomerNumber}.pdf");
    }

    [Fact]
    public async Task Drucken_eines_Teils_fuegt_nichts_zusammen()
    {
        var kit = new GoodsTestKit();
        kit.Add(StorageSamples.NewGood());

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        result.IsSuccess.Should().BeTrue();
        kit.Merged.Should().BeEmpty();
        kit.Rendered.Single().Info.Should().NotContain(line => line.Label == "Partie");
    }

    [Fact]
    public async Task Drucken_mit_zu_vielen_Guetern_wird_abgelehnt()
    {
        var kit = new GoodsTestKit();
        for (var index = 0; index <= CustomerGoodsLimits.MaxPrintGoods; index++)
        {
            kit.Store.Goods.Add(CustomerGood.Create(StorageSamples.CustomerId, 10_000 + index, 1 + index, false));
        }

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        RuleOf(result).Should().Be(BuildGoodsListHandler.TooManyGoodsRule);
        kit.Rendered.Should().BeEmpty();
    }

    [Fact]
    public async Task Drucken_ohne_lesbares_Layout_druckt_ohne_Briefkopf()
    {
        var kit = new GoodsTestKit();
        kit.Add(StorageSamples.NewGood());
        kit.Layouts.GetAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<WarehousePrintLayout?>("nicht lesbar")));

        var result = await kit.PrintHandler().Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        result.IsSuccess.Should().BeTrue();
        kit.Rendered.Single().Letterhead.Should().BeNull();
    }

    [Fact]
    public async Task Drucken_ohne_Recht_ansehen_ist_verboten()
    {
        var kit = new GoodsTestKit();

        var result = await kit.PrintHandler(GoodsTestKit.User(CustomerStoragePermissions.CorrectionsView))
            .Handle(new BuildGoodsList(StorageSamples.CustomerId), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }
}
