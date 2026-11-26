using FluentAssertions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Tests.Domain.Primitives;

public sealed class ValueObjectTests
{
    private sealed class Coordinate : ValueObject
    {
        public Coordinate(decimal latitude, decimal longitude)
        {
            Latitude = latitude;
            Longitude = longitude;
        }

        public decimal Latitude { get; }

        public decimal Longitude { get; }

        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return Latitude;
            yield return Longitude;
        }
    }

    private sealed class Label : ValueObject
    {
        public Label(string? text)
        {
            Text = text;
        }

        public string? Text { get; }

        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return Text;
        }
    }

    [Fact]
    public void ValueObjects_WithSameComponents_AreEqual()
    {
        var first = new Coordinate(47.3769m, 8.5417m);
        var second = new Coordinate(47.3769m, 8.5417m);

        first.Should().Be(second);
        (first == second).Should().BeTrue();
        first.GetHashCode().Should().Be(second.GetHashCode());
    }

    [Fact]
    public void ValueObjects_WithDifferentComponents_AreNotEqual()
    {
        new Coordinate(47m, 8m).Should().NotBe(new Coordinate(47m, 9m));
        (new Coordinate(47m, 8m) != new Coordinate(47m, 9m)).Should().BeTrue();
    }

    [Fact]
    public void ValueObjects_OfDifferentTypes_AreNotEqual()
    {
        new Coordinate(1m, 2m).Equals(new Label("x")).Should().BeFalse();
    }

    [Fact]
    public void Equality_WithNull_ReturnsFalse()
    {
        var coordinate = new Coordinate(1m, 2m);

        coordinate.Equals(null).Should().BeFalse();
        (coordinate == null).Should().BeFalse();
        (null == coordinate).Should().BeFalse();
    }

    [Fact]
    public void Equality_WithTwoNulls_ReturnsTrue()
    {
        Coordinate? first = null;
        Coordinate? second = null;

        (first == second).Should().BeTrue();
    }

    [Fact]
    public void Equality_HandlesNullComponents()
    {
        new Label(null).Should().Be(new Label(null));
        new Label(null).Should().NotBe(new Label("x"));
    }

    [Fact]
    public void ComponentOrder_IsRelevantForHashCode()
    {
        new Coordinate(1m, 2m).GetHashCode().Should().NotBe(new Coordinate(2m, 1m).GetHashCode());
    }
}

public sealed class StronglyTypedIdTests
{
    [Fact]
    public void New_CreatesNonEmptyIdentifier()
    {
        var id = TenantId.New();

        id.IsEmpty.Should().BeFalse();
        id.Value.Should().NotBe(Guid.Empty);
    }

    [Fact]
    public void Empty_IsEmptyIdentifier()
    {
        TenantId.Empty.IsEmpty.Should().BeTrue();
        UserId.Empty.Value.Should().Be(Guid.Empty);
    }

    [Fact]
    public void From_WrapsExistingGuid()
    {
        var guid = Guid.NewGuid();

        UserId.From(guid).Value.Should().Be(guid);
    }

    [Fact]
    public void Parse_ReadsStringRepresentation()
    {
        var id = TenantId.New();

        TenantId.Parse(id.ToString()).Should().Be(id);
    }

    [Fact]
    public void TryParse_WithInvalidValue_ReturnsFalse()
    {
        UserId.TryParse("kein-guid", out var result).Should().BeFalse();
        result.Should().Be(UserId.Empty);
    }

    [Fact]
    public void TryParse_WithValidValue_ReturnsTrue()
    {
        var guid = Guid.NewGuid();

        UserId.TryParse(guid.ToString(), out var result).Should().BeTrue();
        result.Value.Should().Be(guid);
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        var guid = Guid.NewGuid();

        TenantId.From(guid).Should().Be(TenantId.From(guid));
        TenantId.From(guid).Should().NotBe(TenantId.New());
    }

    [Fact]
    public void ToString_ReturnsGuidRepresentation()
    {
        var guid = Guid.NewGuid();

        UserId.From(guid).ToString().Should().Be(guid.ToString());
    }
}
