using FluentAssertions;
using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Shared.Tests.Application.Errors;

public sealed class ErrorTests
{
    [Fact]
    public void Error_ExposesCodeInMetadata()
    {
        var error = new Error("helios.test.code", "Testmeldung");

        error.Code.Should().Be("helios.test.code");
        error.Message.Should().Be("Testmeldung");
        error.Metadata.Should().ContainKey(Error.CodeMetadataKey);
        error.Metadata[Error.CodeMetadataKey].Should().Be("helios.test.code");
        error.Reasons.Should().BeEmpty();
    }

    [Fact]
    public void WithMetadata_AddsEntry()
    {
        var error = new Error("helios.test.code", "Testmeldung").WithMetadata("tenant", "acme");

        error.Metadata["tenant"].Should().Be("acme");
    }

    [Fact]
    public void ValidationError_CarriesPropertyContext()
    {
        var error = new ValidationError("PostalCode", "Ungültige PLZ.", "999");

        error.PropertyName.Should().Be("PostalCode");
        error.AttemptedValue.Should().Be("999");
        error.Code.Should().Be(ErrorCodes.Validation.Failed);
        error.Metadata[ValidationError.PropertyNameMetadataKey].Should().Be("PostalCode");
        error.ToString().Should().Contain("PostalCode");
    }

    [Fact]
    public void NotFoundError_BuildsMessageFromEntity()
    {
        var error = NotFoundError.For<CurrencyPlaceholder>(42);

        error.Code.Should().Be(ErrorCodes.Resource.NotFound);
        error.Message.Should().Contain("CurrencyPlaceholder");
        error.Message.Should().Contain("42");
    }

    [Fact]
    public void ConflictError_AlreadyExists_UsesSpecificCode()
    {
        ConflictError.AlreadyExists("Customer", "K-1001").Code
            .Should()
            .Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public void ForbiddenError_MissingPermission_AddsMetadata()
    {
        var error = ForbiddenError.MissingPermission("orders.create");

        error.Code.Should().Be(ErrorCodes.Security.Forbidden);
        error.Metadata["permission"].Should().Be("orders.create");
    }

    [Fact]
    public void UnauthorizedError_TenantMissing_UsesTenantCode()
    {
        var error = UnauthorizedError.TenantMissing();

        error.Metadata[Error.CodeMetadataKey].Should().Be(ErrorCodes.Security.TenantMissing);
    }

    [Fact]
    public void BusinessRuleError_FromException_KeepsDomainCode()
    {
        var exception = new CurrencyMismatchException("CHF", "EUR");

        var error = BusinessRuleError.FromException(exception);

        error.Code.Should().Be(CurrencyMismatchException.ErrorCode);
        error.Message.Should().Contain("CHF");
    }

    [Fact]
    public void BusinessRuleError_InvalidStateTransition_UsesSpecificCode()
    {
        BusinessRuleError.InvalidStateTransition("Draft", "Closed").Code
            .Should()
            .Be(ErrorCodes.BusinessRule.InvalidStateTransition);
    }

    [Fact]
    public void ErrorCodes_FollowNamingConvention()
    {
        var codes = new[]
        {
            ErrorCodes.Validation.Required,
            ErrorCodes.Resource.NotFound,
            ErrorCodes.Security.Forbidden,
            ErrorCodes.BusinessRule.Violated,
            ErrorCodes.Technical.Unexpected,
        };

        codes.Should().OnlyContain(code => code.StartsWith("helios.", StringComparison.Ordinal));
    }

    private sealed class CurrencyPlaceholder;
}

public sealed class ResultFactoryTests
{
    [Fact]
    public void IsResultType_DetectsFluentResultTypes()
    {
        ResultFactory.IsResultType<Result>().Should().BeTrue();
        ResultFactory.IsResultType<Result<int>>().Should().BeTrue();
        ResultFactory.IsResultType<string>().Should().BeFalse();
    }

    [Fact]
    public void CreateFailedResult_ForNonGenericResult_ReturnsFailure()
    {
        var result = ResultFactory.CreateFailedResult<Result>(new Error("helios.test.x", "Fehler"));

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().HaveCount(1);
    }

    [Fact]
    public void CreateFailedResult_ForGenericResult_ReturnsFailure()
    {
        var result = ResultFactory.CreateFailedResult<Result<Guid>>(
            new IError[] { new Error("helios.test.x", "Fehler"), new Error("helios.test.y", "Fehler 2") });

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().HaveCount(2);
    }

    [Fact]
    public void CreateFailedResult_ForUnsupportedType_Throws()
    {
        Action act = () => ResultFactory.CreateFailedResult<string>(new Error("helios.test.x", "Fehler"));

        act.Should().Throw<InvalidOperationException>();
    }
}
