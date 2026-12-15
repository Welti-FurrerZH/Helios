using FluentAssertions;
using FluentResults;
using FluentValidation;
using Helios.Shared.Application.Behaviors;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Shared.Tests.Application.Behaviors;

public sealed class ValidationBehaviorTests
{
    private sealed record CreateCustomer(string Name) : ICommand<Guid>;

    private sealed class CreateCustomerValidator : AbstractValidator<CreateCustomer>
    {
        public CreateCustomerValidator()
        {
            RuleFor(command => command.Name).NotEmpty().MaximumLength(10);
        }
    }

    private static ValidationBehavior<CreateCustomer, Result<Guid>> CreateBehavior(
        params IValidator<CreateCustomer>[] validators) =>
        new(validators, NullLogger<ValidationBehavior<CreateCustomer, Result<Guid>>>.Instance);

    [Fact]
    public async Task Handle_WithValidRequest_CallsNext()
    {
        var expected = Guid.NewGuid();
        var behavior = CreateBehavior(new CreateCustomerValidator());

        var result = await behavior.Handle(
            new CreateCustomer("Müller"),
            () => Task.FromResult(Result.Ok(expected)),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expected);
    }

    [Fact]
    public async Task Handle_WithInvalidRequest_ReturnsFailedResultWithoutCallingNext()
    {
        var nextCalled = false;
        var behavior = CreateBehavior(new CreateCustomerValidator());

        var result = await behavior.Handle(
            new CreateCustomer(string.Empty),
            () =>
            {
                nextCalled = true;
                return Task.FromResult(Result.Ok(Guid.NewGuid()));
            },
            CancellationToken.None);

        nextCalled.Should().BeFalse();
        result.IsFailed.Should().BeTrue();
        result.Errors.Should().AllBeOfType<ValidationError>();
        result.Errors.Cast<ValidationError>().Should().Contain(error => error.PropertyName == "Name");
    }

    [Fact]
    public async Task Handle_MapsRequiredErrorCode()
    {
        var behavior = CreateBehavior(new CreateCustomerValidator());

        var result = await behavior.Handle(
            new CreateCustomer(string.Empty),
            () => Task.FromResult(Result.Ok(Guid.NewGuid())),
            CancellationToken.None);

        result.Errors.Cast<ValidationError>().Should()
            .Contain(error => error.Code == ErrorCodes.Validation.Required);
    }

    private sealed record SetDevicePin(string NewPin, string ShippingNote) : ICommand<Guid>;

    private sealed class SetDevicePinValidator : AbstractValidator<SetDevicePin>
    {
        public SetDevicePinValidator()
        {
            RuleFor(command => command.NewPin).Length(6);
            RuleFor(command => command.ShippingNote).MaximumLength(3);
        }
    }

    [Fact]
    public async Task Handle_HidesTheAttemptedValueOfAPin()
    {
        var behavior = new ValidationBehavior<SetDevicePin, Result<Guid>>(
            [new SetDevicePinValidator()], NullLogger<ValidationBehavior<SetDevicePin, Result<Guid>>>.Instance);

        var result = await behavior.Handle(
            new SetDevicePin("1234", "Rampe Nord"),
            () => Task.FromResult(Result.Ok(Guid.NewGuid())),
            CancellationToken.None);

        var errors = result.Errors.Cast<ValidationError>().ToList();
        errors.Single(error => error.PropertyName == "NewPin").AttemptedValue.Should().BeNull();
        errors.Single(error => error.PropertyName == "ShippingNote").AttemptedValue.Should().Be("Rampe Nord");
    }

    [Fact]
    public async Task Handle_WithoutValidators_CallsNext()
    {
        var behavior = CreateBehavior();

        var result = await behavior.Handle(
            new CreateCustomer(string.Empty),
            () => Task.FromResult(Result.Ok(Guid.NewGuid())),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }
}

public sealed class UnitOfWorkBehaviorTests
{
    private sealed record ArchiveOrder : ICommand;

    private sealed record GetOrder : IQuery<string>;

    private sealed class CountingUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    [Fact]
    public async Task Handle_WithSuccessfulCommand_Saves()
    {
        var unitOfWork = new CountingUnitOfWork();
        var behavior = new UnitOfWorkBehavior<ArchiveOrder, Result>(
            [unitOfWork],
            NullLogger<UnitOfWorkBehavior<ArchiveOrder, Result>>.Instance);

        var result = await behavior.Handle(
            new ArchiveOrder(),
            () => Task.FromResult(Result.Ok()),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        unitOfWork.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Handle_WithFailedCommand_DoesNotSave()
    {
        var unitOfWork = new CountingUnitOfWork();
        var behavior = new UnitOfWorkBehavior<ArchiveOrder, Result>(
            [unitOfWork],
            NullLogger<UnitOfWorkBehavior<ArchiveOrder, Result>>.Instance);

        await behavior.Handle(
            new ArchiveOrder(),
            () => Task.FromResult(Result.Fail(new Error("helios.test.x", "Fehler"))),
            CancellationToken.None);

        unitOfWork.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Handle_WithQuery_DoesNotSave()
    {
        var unitOfWork = new CountingUnitOfWork();
        var behavior = new UnitOfWorkBehavior<GetOrder, Result<string>>(
            [unitOfWork],
            NullLogger<UnitOfWorkBehavior<GetOrder, Result<string>>>.Instance);

        await behavior.Handle(
            new GetOrder(),
            () => Task.FromResult(Result.Ok("A-1001")),
            CancellationToken.None);

        unitOfWork.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Handle_WithoutUnitOfWork_StillSucceeds()
    {
        var behavior = new UnitOfWorkBehavior<ArchiveOrder, Result>(
            [],
            NullLogger<UnitOfWorkBehavior<ArchiveOrder, Result>>.Instance);

        var result = await behavior.Handle(
            new ArchiveOrder(),
            () => Task.FromResult(Result.Ok()),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }
}

public sealed class LoggingAndPerformanceBehaviorTests
{
    private sealed record Ping : IQuery<string>;

    [Fact]
    public async Task LoggingBehavior_PassesResponseThrough()
    {
        var behavior = new LoggingBehavior<Ping, Result<string>>(
            NullLogger<LoggingBehavior<Ping, Result<string>>>.Instance);

        var result = await behavior.Handle(
            new Ping(),
            () => Task.FromResult(Result.Ok("pong")),
            CancellationToken.None);

        result.Value.Should().Be("pong");
    }

    [Fact]
    public async Task LoggingBehavior_RethrowsExceptions()
    {
        var behavior = new LoggingBehavior<Ping, Result<string>>(
            NullLogger<LoggingBehavior<Ping, Result<string>>>.Instance);

        var act = async () => await behavior.Handle(
            new Ping(),
            () => throw new InvalidOperationException("kaputt"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task PerformanceBehavior_PassesResponseThrough()
    {
        var behavior = new PerformanceBehavior<Ping, Result<string>>(
            NullLogger<PerformanceBehavior<Ping, Result<string>>>.Instance,
            []);

        var result = await behavior.Handle(
            new Ping(),
            () => Task.FromResult(Result.Ok("pong")),
            CancellationToken.None);

        result.Value.Should().Be("pong");
    }
}

public sealed class DomainEventNotificationTests
{
    private sealed record OrderPlaced(Guid OrderId) : Helios.Shared.Domain.Primitives.DomainEvent;

    [Fact]
    public void Notification_WrapsDomainEvent()
    {
        var domainEvent = new OrderPlaced(Guid.NewGuid());

        var notification = new DomainEventNotification<OrderPlaced>(domainEvent);

        notification.DomainEvent.Should().Be(domainEvent);
        notification.Should().BeAssignableTo<INotification>();
    }
}
