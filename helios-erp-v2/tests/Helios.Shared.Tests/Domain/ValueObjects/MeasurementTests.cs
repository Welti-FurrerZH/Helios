using FluentAssertions;
using Helios.Shared.Domain.Enums;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class WeightTests
{
    [Fact]
    public void FromKilograms_KeepsUnit()
    {
        var weight = Weight.FromKilograms(80.5m);

        weight.Value.Should().Be(80.5m);
        weight.Unit.Should().Be(WeightUnit.Kilogram);
        weight.Kilograms.Should().Be(80.5m);
    }

    [Fact]
    public void FromTonnes_ConvertsToKilograms()
    {
        Weight.FromTonnes(1.5m).Kilograms.Should().Be(1500m);
    }

    [Fact]
    public void FromGrams_ConvertsToKilograms()
    {
        Weight.FromGrams(2500m).Kilograms.Should().Be(2.5m);
    }

    [Fact]
    public void ToKilograms_ChangesUnit()
    {
        var converted = Weight.FromTonnes(2m).ToKilograms();

        converted.Unit.Should().Be(WeightUnit.Kilogram);
        converted.Value.Should().Be(2000m);
    }

    [Fact]
    public void ConvertTo_ConvertsBetweenUnits()
    {
        Weight.FromKilograms(3000m).ConvertTo(WeightUnit.Tonne).Value.Should().Be(3m);
        Weight.FromKilograms(1.5m).ConvertTo(WeightUnit.Gram).Value.Should().Be(1500m);
    }

    [Fact]
    public void Create_WithNegativeValue_Throws()
    {
        Action act = () => Weight.FromKilograms(-1m);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Addition_NormalizesToKilograms()
    {
        var total = Weight.FromTonnes(1m) + Weight.FromKilograms(500m);

        total.Unit.Should().Be(WeightUnit.Kilogram);
        total.Kilograms.Should().Be(1500m);
    }

    [Fact]
    public void Comparison_UsesKilograms()
    {
        (Weight.FromGrams(999m) < Weight.FromKilograms(1m)).Should().BeTrue();
        (Weight.FromTonnes(1m) > Weight.FromKilograms(999m)).Should().BeTrue();
        Weight.FromKilograms(1m).CompareTo(Weight.FromGrams(1000m)).Should().Be(0);
    }

    [Fact]
    public void Multiplication_ScalesValue()
    {
        (Weight.FromKilograms(10m) * 3m).Value.Should().Be(30m);
    }

    [Fact]
    public void ToString_IncludesUnitSymbol()
    {
        Weight.FromKilograms(12.5m).ToString().Should().Be("12.5 kg");
        Weight.FromTonnes(2m).ToString().Should().Be("2 t");
    }
}

public sealed class VolumeTests
{
    [Fact]
    public void FromCubicMeters_KeepsUnit()
    {
        var volume = Volume.FromCubicMeters(35m);

        volume.Unit.Should().Be(VolumeUnit.CubicMeter);
        volume.CubicMeters.Should().Be(35m);
    }

    [Fact]
    public void FromLiters_ConvertsToCubicMeters()
    {
        Volume.FromLiters(1500m).CubicMeters.Should().Be(1.5m);
    }

    [Fact]
    public void FromCubicFeet_ConvertsToCubicMeters()
    {
        Volume.FromCubicFeet(1m).CubicMeters.Should().Be(Volume.CubicFootInCubicMeter);
    }

    [Fact]
    public void ToCubicMeters_ChangesUnit()
    {
        var converted = Volume.FromLiters(2000m).ToCubicMeters();

        converted.Unit.Should().Be(VolumeUnit.CubicMeter);
        converted.Value.Should().Be(2m);
    }

    [Fact]
    public void ConvertTo_ConvertsBetweenUnits()
    {
        Volume.FromCubicMeters(1m).ConvertTo(VolumeUnit.Liter).Value.Should().Be(1000m);
    }

    [Fact]
    public void Create_WithNegativeValue_Throws()
    {
        Action act = () => Volume.FromCubicMeters(-0.1m);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Addition_NormalizesToCubicMeters()
    {
        var total = Volume.FromCubicMeters(30m) + Volume.FromLiters(5000m);

        total.CubicMeters.Should().Be(35m);
    }

    [Fact]
    public void Comparison_UsesCubicMeters()
    {
        (Volume.FromLiters(999m) < Volume.FromCubicMeters(1m)).Should().BeTrue();
        (Volume.FromCubicMeters(2m) >= Volume.FromLiters(2000m)).Should().BeTrue();
    }

    [Fact]
    public void ToString_IncludesUnitSymbol()
    {
        Volume.FromCubicMeters(35.5m).ToString().Should().Be("35.5 m3");
    }
}

public sealed class DimensionsTests
{
    [Fact]
    public void Volume_IsCalculatedFromEdges()
    {
        Dimensions.Create(2m, 1m, 0.5m).Volume.CubicMeters.Should().Be(1m);
    }

    [Fact]
    public void FloorArea_IsLengthTimesWidth()
    {
        Dimensions.Create(2m, 1.5m, 1m).FloorArea.Should().Be(3m);
    }

    [Fact]
    public void LongestEdge_ReturnsMaximum()
    {
        Dimensions.Create(2m, 3m, 1m).LongestEdge.Should().Be(3m);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, -1, 1)]
    [InlineData(1, 1, 0)]
    public void Create_WithNonPositiveEdge_Throws(decimal length, decimal width, decimal height)
    {
        Action act = () => Dimensions.Create(length, width, height);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void FromCentimeters_ConvertsToMeters()
    {
        var dimensions = Dimensions.FromCentimeters(120m, 60m, 80m);

        dimensions.Length.Should().Be(1.2m);
        dimensions.Width.Should().Be(0.6m);
        dimensions.Height.Should().Be(0.8m);
    }

    [Fact]
    public void FitsInto_IgnoresAxisOrder()
    {
        var box = Dimensions.Create(1m, 0.5m, 2m);
        var container = Dimensions.Create(2m, 1m, 1m);

        box.FitsInto(container).Should().BeTrue();
    }

    [Fact]
    public void FitsInto_WithTooLargeObject_ReturnsFalse()
    {
        Dimensions.Create(3m, 1m, 1m)
            .FitsInto(Dimensions.Create(2m, 2m, 2m))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void ToString_ShowsEdgesInMeters()
    {
        Dimensions.Create(2m, 1m, 0.5m).ToString().Should().Be("2 x 1 x 0.5 m");
    }
}
