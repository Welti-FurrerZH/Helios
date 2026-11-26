using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferCalculations;

/// <summary>Adapter Offerte → Freigabegrenze der Systemverwaltung (Offerte-Entwurf 4.7, Paket 3).</summary>
public sealed class OfferApprovalLimitsAdapterTests : IDisposable
{
    private static readonly Guid Anna = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e01");
    private static readonly Guid Department = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5ed1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferApprovalLimitsAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IOfferApprovalLimits Limits => _scope.ServiceProvider.GetRequiredService<IOfferApprovalLimits>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private void LimitIs(decimal? amount) =>
        _sender.Send(Arg.Any<GetApprovalLimit>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new EffectiveApprovalLimit(amount))));

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Limits.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Fragt_die_Grenze_des_Benutzers_fuer_Offerten_im_Bereich()
    {
        LimitIs(25_000m);

        var result = await Limits.GetLimitAsync(Anna, Department, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(25_000m);
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new GetApprovalLimit(UserId.From(Anna), ApprovalModule.Quotation, DepartmentId.From(Department)));
    }

    [Fact]
    public async Task Ohne_Bereich_und_ohne_Grenze()
    {
        LimitIs(null);

        var result = await Limits.GetLimitAsync(Anna, null, CancellationToken.None);

        result.Value.Should().BeNull();
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new GetApprovalLimit(UserId.From(Anna), ApprovalModule.Quotation, null));
    }

    [Fact]
    public async Task Reicht_den_Fehler_der_Abfrage_unveraendert_durch()
    {
        var error = new ForbiddenError("Kein Recht.");
        _sender.Send(Arg.Any<GetApprovalLimit>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<EffectiveApprovalLimit>(error)));

        var result = await Limits.GetLimitAsync(Anna, Department, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
