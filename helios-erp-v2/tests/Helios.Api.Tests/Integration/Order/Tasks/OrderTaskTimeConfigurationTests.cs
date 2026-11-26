using FluentAssertions;
using Helios.Api.Integration.Order.Tasks;
using Helios.Modules.Order.Application.Tasks;

namespace Helios.Api.Tests.Integration.Order.Tasks;

/// <summary>
/// Vorgaben des Schalters «Depot» aus <c>Helios:Order:DefaultStartTime</c> und
/// <c>Helios:Order:DefaultStopTime</c> (Entwurf Auftrag R-31; offener Punkt aus Paket 2).
/// </summary>
public sealed class OrderTaskTimeConfigurationTests
{
    private const string Start = "Helios:Order:DefaultStartTime";
    private const string Stop = "Helios:Order:DefaultStopTime";

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben_des_Originals()
    {
        OrderTaskTimeConfiguration.Read(IntegrationTestServices.Configuration()).Should().Be(OrderTaskTimeDefaults.Original);
    }

    [Theory]
    [InlineData("07:00", "17:30", 7, 0, 17, 30)]
    [InlineData("7:15", "16:45:00", 7, 15, 16, 45)]
    [InlineData(" 06:45 ", "", 6, 45, 18, 0)]
    public void Die_Zeiten_werden_gelesen_ein_fehlender_Wert_bleibt_beim_Original(string start, string stop, int startHour, int startMinute, int stopHour, int stopMinute)
    {
        var defaults = OrderTaskTimeConfiguration.Read(IntegrationTestServices.Configuration((Start, start), (Stop, stop)));

        defaults.DepotStart.Should().Be(new TimeOnly(startHour, startMinute));
        defaults.DepotStop.Should().Be(new TimeOnly(stopHour, stopMinute));
    }

    [Theory]
    [InlineData("halb sieben", "18:00")]
    [InlineData("06:20", "18:00")]
    [InlineData("18:00", "06:30")]
    public void Eine_ungueltige_Vorgabe_bricht_den_Start_ab(string start, string stop)
    {
        var read = () => OrderTaskTimeConfiguration.Read(IntegrationTestServices.Configuration((Start, start), (Stop, stop)));

        read.Should().Throw<InvalidOperationException>().WithMessage("*Helios:Order*");
    }
}
