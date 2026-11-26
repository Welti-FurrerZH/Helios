using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>Entwurf Auftrag 3.5: Zuordnung der alten Ressourcenschlüssel der Zuteilung.</summary>
public sealed class LegacyResourceKeyTests
{
    [Theory]
    [InlineData(1, 4711, LegacyResourceKey.EmployeeKind, 4711)]
    [InlineData(1, 1, LegacyResourceKey.EmployeeKind, 1)]
    [InlineData(1, 99_999, LegacyResourceKey.EmployeeKind, 99_999)]
    [InlineData(1, 100_001, LegacyResourceKey.AgencyEmployeeKind, 1)]
    [InlineData(1, 100_250, LegacyResourceKey.AgencyEmployeeKind, 250)]
    [InlineData(2, 37, LegacyResourceKey.VehicleKind, 37)]
    [InlineData(2, 99_999, LegacyResourceKey.VehicleKind, 99_999)]
    [InlineData(2, 100_012, LegacyResourceKey.AgencyVehicleKind, 12)]
    public void Map_SplitsOwnAndAgencyResources(int resourceType, int resourceId, int expectedKind, int expectedLegacyId)
    {
        LegacyResourceKey.Map(resourceType, resourceId).Should().Be((expectedKind, expectedLegacyId));
    }

    [Theory]
    [InlineData(1, 100_000)]
    [InlineData(2, 100_000)]
    [InlineData(1, 0)]
    [InlineData(2, -5)]
    [InlineData(0, 4711)]
    [InlineData(3, 4711)]
    [InlineData(3, 100_001)]
    public void Map_WithoutAClearCase_GivesNothing(int resourceType, int resourceId)
    {
        LegacyResourceKey.Map(resourceType, resourceId).Should().BeNull();
    }

    [Fact]
    public void Kinds_AreTheValuesOfTheNewModel()
    {
        LegacyResourceKey.EmployeeKind.Should().Be(1);
        LegacyResourceKey.VehicleKind.Should().Be(2);
        LegacyResourceKey.AgencyEmployeeKind.Should().Be(3);
        LegacyResourceKey.AgencyVehicleKind.Should().Be(4);
        LegacyResourceKey.AgencyOffset.Should().Be(100_000);
    }
}
