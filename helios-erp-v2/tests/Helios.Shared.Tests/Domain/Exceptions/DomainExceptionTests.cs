using FluentAssertions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Tests.Domain.Exceptions;

public sealed class DomainExceptionTests
{
    [Fact]
    public void BusinessRuleViolationException_CarriesRuleAndCode()
    {
        var exception = new BusinessRuleViolationException("OrderMustHaveItems", "Auftrag ohne Positionen.");

        exception.Rule.Should().Be("OrderMustHaveItems");
        exception.Code.Should().Be(BusinessRuleViolationException.ErrorCode);
        exception.Message.Should().Be("Auftrag ohne Positionen.");
        exception.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void InvalidValueObjectException_PrefixesValueObjectName()
    {
        var exception = new InvalidValueObjectException("Money", "Betrag ungültig.");

        exception.ValueObjectName.Should().Be("Money");
        exception.Reason.Should().Be("Betrag ungültig.");
        exception.Message.Should().Be("Money: Betrag ungültig.");
    }

    [Fact]
    public void CurrencyMismatchException_ContainsBothCurrencies()
    {
        var exception = new CurrencyMismatchException("CHF", "EUR");

        exception.ExpectedCurrency.Should().Be("CHF");
        exception.ActualCurrency.Should().Be("EUR");
        exception.Message.Should().Contain("CHF").And.Contain("EUR");
    }

    [Fact]
    public void EntityNotFoundException_ContainsEntityAndId()
    {
        var exception = new EntityNotFoundException("Order", 4711);

        exception.EntityType.Should().Be("Order");
        exception.Id.Should().Be(4711);
        exception.Code.Should().Be(EntityNotFoundException.ErrorCode);
    }

    [Fact]
    public void EntityNotFoundException_For_UsesTypeName()
    {
        EntityNotFoundException.For<DomainExceptionTests>(1).EntityType
            .Should()
            .Be(nameof(DomainExceptionTests));
    }

    [Fact]
    public void ConcurrencyConflictException_WrapsInnerException()
    {
        var inner = new InvalidOperationException("db");

        var exception = new ConcurrencyConflictException("Order", 1, inner);

        exception.InnerException.Should().BeSameAs(inner);
        exception.Code.Should().Be(ConcurrencyConflictException.ErrorCode);
    }

    [Fact]
    public void AllDomainExceptions_UseHeliosCodePrefix()
    {
        var codes = new[]
        {
            BusinessRuleViolationException.ErrorCode,
            InvalidValueObjectException.ErrorCode,
            CurrencyMismatchException.ErrorCode,
            EntityNotFoundException.ErrorCode,
            ConcurrencyConflictException.ErrorCode,
        };

        codes.Should().OnlyContain(code => code.StartsWith("helios.domain.", StringComparison.Ordinal));
    }
}
