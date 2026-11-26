using FluentAssertions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.2: <c>PriceLineKind</c> und <c>PriceLineKinds</c>; 4.3, RK-2.</summary>
public sealed class PriceLineKindsTests
{
    [Fact]
    public void T29_FromItemGroupAndToGroupTypeNumber_MapWarehouseRentToRent()
    {
        PriceLineKinds.FromItemGroup(3, true).Should().Be(PriceLineKind.WarehouseRent);
        PriceLineKinds.FromItemGroup(3, false).Should().Be(PriceLineKind.Rent);
        PriceLineKinds.FromItemGroup(5, false).Should().Be(PriceLineKind.Other);
        PriceLineKinds.ToGroupTypeNumber(PriceLineKind.WarehouseRent).Should().Be(3);
    }

    [Theory]
    [InlineData(1, false, PriceLineKind.Sales)]
    [InlineData(1, true, PriceLineKind.Sales)]
    [InlineData(2, false, PriceLineKind.Service)]
    [InlineData(2, true, PriceLineKind.Service)]
    [InlineData(4, false, PriceLineKind.Fee)]
    [InlineData(4, true, PriceLineKind.Fee)]
    [InlineData(6, false, PriceLineKind.FlatNational)]
    [InlineData(7, false, PriceLineKind.FlatInternational)]
    [InlineData(5, true, PriceLineKind.Other)]
    [InlineData(8, false, PriceLineKind.Other)]
    [InlineData(9, false, PriceLineKind.Other)]
    [InlineData(0, false, PriceLineKind.Other)]
    [InlineData(31, false, PriceLineKind.Other)]
    [InlineData(-1, false, PriceLineKind.Other)]
    public void FromItemGroup_MapsGroupTypeNumbers(int groupTypeNumber, bool isWarehouseRent, PriceLineKind expected) =>
        PriceLineKinds.FromItemGroup(groupTypeNumber, isWarehouseRent).Should().Be(expected);

    [Theory]
    [InlineData(PriceLineKind.Other, 0)]
    [InlineData(PriceLineKind.Sales, 1)]
    [InlineData(PriceLineKind.Service, 2)]
    [InlineData(PriceLineKind.Rent, 3)]
    [InlineData(PriceLineKind.Fee, 4)]
    [InlineData(PriceLineKind.FlatNational, 6)]
    [InlineData(PriceLineKind.FlatInternational, 7)]
    [InlineData(PriceLineKind.WarehouseRent, 3)]
    public void ToGroupTypeNumber_ReturnsGroupTypeOfKind(PriceLineKind kind, int expected) =>
        PriceLineKinds.ToGroupTypeNumber(kind).Should().Be(expected);

    [Fact]
    public void FromItemGroup_RoundTripsEveryKind()
    {
        foreach (var kind in Enum.GetValues<PriceLineKind>())
        {
            var groupTypeNumber = PriceLineKinds.ToGroupTypeNumber(kind);

            PriceLineKinds.FromItemGroup(groupTypeNumber, kind == PriceLineKind.WarehouseRent).Should().Be(kind);
        }
    }

    [Theory]
    [InlineData(PriceLineKind.Service, true)]
    [InlineData(PriceLineKind.Rent, true)]
    [InlineData(PriceLineKind.WarehouseRent, true)]
    [InlineData(PriceLineKind.Sales, false)]
    [InlineData(PriceLineKind.Fee, false)]
    [InlineData(PriceLineKind.FlatNational, false)]
    [InlineData(PriceLineKind.FlatInternational, false)]
    [InlineData(PriceLineKind.Other, false)]
    public void UsesFactor_IsTrueForServiceRentAndWarehouseRent(PriceLineKind kind, bool expected) =>
        PriceLineKinds.UsesFactor(kind).Should().Be(expected);

    [Fact]
    public void DisplayOrder_ListsEveryKindOnceInContractOrder()
    {
        PriceLineKinds.DisplayOrder.Select(kind => (int)kind).Should().Equal(2, 1, 3, 31, 4, 6, 7, 0);
        PriceLineKinds.DisplayOrder.Should().BeEquivalentTo(Enum.GetValues<PriceLineKind>());
    }

    [Fact]
    public void Enum_ValuesMatchItemGroupTypes()
    {
        ((int)PriceLineKind.Other).Should().Be(0);
        ((int)PriceLineKind.Sales).Should().Be(1);
        ((int)PriceLineKind.Service).Should().Be(2);
        ((int)PriceLineKind.Rent).Should().Be(3);
        ((int)PriceLineKind.Fee).Should().Be(4);
        ((int)PriceLineKind.FlatNational).Should().Be(6);
        ((int)PriceLineKind.FlatInternational).Should().Be(7);
        ((int)PriceLineKind.WarehouseRent).Should().Be(31);
    }
}
