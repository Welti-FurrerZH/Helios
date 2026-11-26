using FluentAssertions;
using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Extensions;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Shared.Tests.Application.Extensions;

public sealed class ResultExtensionsTests
{
    private static Error TestError() => new("helios.test.failed", "Fehlgeschlagen");

    [Fact]
    public void ToResult_WithValue_ReturnsSuccess()
    {
        var result = "wert".ToResult(TestError());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("wert");
    }

    [Fact]
    public void ToResult_WithNull_ReturnsFailure()
    {
        string? value = null;

        var result = value.ToResult(TestError());

        result.IsFailed.Should().BeTrue();
        result.FirstErrorCode().Should().Be("helios.test.failed");
    }

    [Fact]
    public void ToResult_WithEntityInformation_ReturnsNotFoundError()
    {
        string? value = null;

        var result = value.ToResult("Customer", 7);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<NotFoundError>();
        result.FirstErrorCode().Should().Be(ErrorCodes.Resource.NotFound);
    }

    [Fact]
    public void Ensure_WithFulfilledCondition_KeepsSuccess()
    {
        Result.Ok(10).Ensure(value => value > 5, TestError()).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Ensure_WithViolatedCondition_ReturnsFailure()
    {
        Result.Ok(1).Ensure(value => value > 5, TestError()).IsFailed.Should().BeTrue();
    }

    [Fact]
    public void Ensure_OnNonGenericResult_Works()
    {
        Result.Ok().Ensure(() => false, TestError()).IsFailed.Should().BeTrue();
        Result.Ok().Ensure(() => true, TestError()).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Ensure_OnFailedResult_SkipsPredicate()
    {
        var evaluated = false;

        Result.Fail<int>(TestError()).Ensure(
            _ =>
            {
                evaluated = true;
                return true;
            },
            TestError());

        evaluated.Should().BeFalse();
    }

    [Fact]
    public void Tap_OnSuccess_ExecutesAction()
    {
        var captured = 0;

        Result.Ok(5).Tap(value => captured = value);

        captured.Should().Be(5);
    }

    [Fact]
    public void Tap_OnFailure_DoesNotExecuteAction()
    {
        var executed = false;

        Result.Fail<int>(TestError()).Tap(_ => executed = true);

        executed.Should().BeFalse();
    }

    [Fact]
    public void TapError_OnFailure_ExecutesAction()
    {
        var count = 0;

        Result.Fail<int>(TestError()).TapError(errors => count = errors.Count);

        count.Should().Be(1);
    }

    [Fact]
    public void Map_ProjectsSuccessValue()
    {
        ResultExtensions.Map(Result.Ok(21), value => value * 2).Value.Should().Be(42);
    }

    [Fact]
    public void Map_PropagatesFailure()
    {
        var result = ResultExtensions.Map(Result.Fail<int>(TestError()), value => value * 2);

        result.IsFailed.Should().BeTrue();
        result.FirstErrorMessage().Should().Be("Fehlgeschlagen");
    }

    [Fact]
    public void Bind_ChainsSuccessfulOperations()
    {
        var result = ResultExtensions.Bind(Result.Ok(4), value => Result.Ok(value.ToString(provider: null)));

        result.Value.Should().Be("4");
    }

    [Fact]
    public void Bind_PropagatesFailure()
    {
        ResultExtensions.Bind(Result.Fail<int>(TestError()), Result.Ok)
            .IsFailed
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task BindAsync_ChainsAsynchronousOperations()
    {
        var result = await Result.Ok(2).BindAsync(value => Task.FromResult(Result.Ok(value + 1)));

        result.Value.Should().Be(3);
    }

    [Fact]
    public void Match_MapsBothBranches()
    {
        Result.Ok(1).Match(value => $"ok:{value}", errors => $"fail:{errors.Count}").Should().Be("ok:1");
        Result.Fail<int>(TestError()).Match(value => $"ok:{value}", errors => $"fail:{errors.Count}")
            .Should()
            .Be("fail:1");
    }

    [Fact]
    public void Match_OnNonGenericResult_MapsBothBranches()
    {
        Result.Ok().Match(() => "ok", errors => $"fail:{errors.Count}").Should().Be("ok");
        Result.Fail(TestError()).Match(() => "ok", errors => $"fail:{errors.Count}").Should().Be("fail:1");
    }

    [Fact]
    public void FirstErrorCode_OnSuccess_ReturnsNull()
    {
        Result.Ok().FirstErrorCode().Should().BeNull();
        Result.Ok().FirstErrorMessage().Should().BeNull();
    }

    [Fact]
    public void FirstErrorCode_WithForeignError_ReturnsTechnicalCode()
    {
        Result.Fail("Textfehler").FirstErrorCode().Should().Be(ErrorCodes.Technical.Unexpected);
    }
}
