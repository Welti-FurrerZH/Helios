#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using System.Text.RegularExpressions;
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Persistence;

/// <summary>
/// Die Abfragen des Mietkontos lassen sich in SQL übersetzen, sind begrenzt und treffen die Indizes (Entwurf
/// Mietkonto 3.6). Geprüft mit <c>ToQueryString</c>, ohne Datenbank.
/// </summary>
public sealed class RentalQueryTests
{
    private static readonly Guid Tenant = Guid.Parse("6d000000-0000-4000-8000-0000000000f1");

    /// <summary>Die Bedingungen ab <c>WHERE</c> (die Spaltenliste nennt alle Spalten).</summary>
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    private static RentAccountLineRepository Repository(WarehouseDbContext context) =>
        new(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());

    [Fact]
    public void Blaettern_nach_Id_ist_ein_Zeilenvergleich_mit_dem_Mandanten()
    {
        using var context = RentalModelTests.CreateContext(Tenant);
        var repository = Repository(context);

        var sql = repository.After(context.Set<RentAccountLine>().Where(line => !line.IsClosed), RentAccountLineId.New())
            .OrderBy(line => line.Id)
            .Take(500)
            .ToQueryString();

        Regex.IsMatch(sql, @"\(\w+\.tenant_id, \w+\.id\) > \(@\w+, @\w+\)").Should().BeTrue(sql);
        sql.Should().Contain("is_closed").And.Contain("LIMIT").And.Contain("ORDER BY");
    }

    [Fact]
    public void Ohne_Startpunkt_bleibt_die_Abfrage_unveraendert()
    {
        using var context = RentalModelTests.CreateContext(Tenant);
        var repository = Repository(context);
        var query = context.Set<RentAccountLine>().Where(line => !line.IsClosed);

        repository.After(query, null).Should().BeSameAs(query);
        repository.After(query, RentAccountLineId.Empty).Should().BeSameAs(query);
    }

    [Fact]
    public void Kandidaten_der_Nachtlaeufe_folgen_den_Indexfiltern()
    {
        using var context = RentalModelTests.CreateContext(Tenant);

        var autoClose = Where(context.Set<RentAccountLine>().Where(RentAccountLineRepository.AutoCloseCandidate).OrderBy(line => line.Id).Take(100).ToQueryString());
        var history = Where(context.Set<RentAccountLine>().Where(RentAccountLineRepository.HistoryCandidate).OrderBy(line => line.Id).Take(100).ToQueryString());

        foreach (var column in new[] { "position_id IS NOT NULL", "item_group_type_number = 3", "is_warehouse_rent", "has_serial_numbers", "returned_quantity" })
        {
            autoClose.Should().Contain(column);
        }

        autoClose.Should().NotContain("is_closed", "R-46 nimmt auch geschlossene Positionen");
        history.Should().Contain("is_closed").And.Contain("position_id IS NOT NULL").And.NotContain("has_serial_numbers");
        autoClose.Should().Contain("tenant_id").And.Contain("is_deleted");
    }

    [Fact]
    public void Ruecknahme_sucht_ueber_Auftrag_und_Konten_der_Art_Miete()
    {
        using var context = RentalModelTests.CreateContext(Tenant);
        var repository = Repository(context);

        var sql = repository.ReturnableQuery(Guid.NewGuid(), Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("rent_accounts").And.Contain("order_id").And.Contain("item_id").And.Contain("returned_quantity");
        sql.Should().Contain($"kind = {(int)RentAccountKind.Rent}");
    }

    [Fact]
    public void Offene_Verkaeufe_des_Mietverlaufs_sind_begrenzt_und_ohne_Doppel()
    {
        using var context = RentalModelTests.CreateContext(Tenant);
        var repository = Repository(context);

        var sql = repository.UnrecordedSaleLineIdsQuery(5_000).ToQueryString();

        sql.Should().Contain("DISTINCT").And.Contain("is_recorded_in_history").And.Contain("rent_account_lines");
        Regex.Match(sql, @"LIMIT\s+(@\w+|\d+)").Success.Should().BeTrue(sql);
        sql.Should().Contain(RentalModelBuilding.MaxTake.ToString(System.Globalization.CultureInfo.InvariantCulture), "take wird auf höchstens 1'000 begrenzt");
    }

    [Fact]
    public void Begrenzungen()
    {
        RentalModelBuilding.Take(0).Should().Be(1);
        RentalModelBuilding.Take(50).Should().Be(50);
        RentalModelBuilding.Take(1_000_000).Should().Be(RentalModelBuilding.MaxTake);
        RentalModelBuilding.InChunks(Enumerable.Range(0, 450).Concat(Enumerable.Range(0, 10))).Select(chunk => chunk.Length)
            .Should().Equal(200, 200, 50);
    }
}
#endif
