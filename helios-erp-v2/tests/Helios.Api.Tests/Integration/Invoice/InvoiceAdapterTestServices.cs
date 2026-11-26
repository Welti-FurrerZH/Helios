using FluentResults;
using Helios.Api.Integration.Invoice;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Container für die Tests der Adapter der Rechnung: Attrappe für <see cref="ISender"/>, die Adapter
/// über <see cref="InvoiceIntegrationRegistration.AddHeliosInvoiceIntegration"/> eingetragen, Ports
/// aus einem Geltungsbereich geholt (Muster <c>Integration/Example/UserNameLookupAdapterTests.cs</c>).
/// </summary>
internal sealed class InvoiceAdapterTestServices : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public InvoiceAdapterTestServices(params (string Key, string? Value)[] configuration)
    {
        var services = IntegrationTestServices.WithSender(Sender);
        services.AddHeliosInvoiceIntegration(IntegrationTestServices.Configuration(configuration));
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    public ISender Sender { get; } = Substitute.For<ISender>();

    public TPort Get<TPort>()
        where TPort : notnull =>
        _scope.ServiceProvider.GetRequiredService<TPort>();

    /// <summary>Die Abfrage dieses Typs liefert das Ergebnis, das <paramref name="answer"/> aus ihr bildet.</summary>
    public void Answer<TQuery, TResponse>(Func<TQuery, TResponse> answer)
        where TQuery : IRequest<Result<TResponse>> =>
        Sender.Send<Result<TResponse>>(Arg.Any<TQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(answer(call.Arg<TQuery>()))));

    /// <summary>Der Befehl dieses Typs gelingt bzw. scheitert, wie <paramref name="outcome"/> sagt.</summary>
    public void Outcome<TCommand>(Func<TCommand, Result> outcome)
        where TCommand : IRequest<Result> =>
        Sender.Send<Result>(Arg.Any<TCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(outcome(call.Arg<TCommand>())));

    /// <summary>Die Abfrage dieses Typs scheitert mit <paramref name="error"/>.</summary>
    public void Fails<TQuery, TResponse>(IError error)
        where TQuery : IRequest<Result<TResponse>> =>
        Sender.Send<Result<TResponse>>(Arg.Any<TQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TResponse>(error)));

    /// <summary>Alle gesendeten Anfragen dieses Typs in der Reihenfolge der Aufrufe.</summary>
    public IReadOnlyList<TRequest> Sent<TRequest>() =>
        Sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<TRequest>().ToList();

    /// <summary>Anzahl aller gesendeten Anfragen.</summary>
    public int SentCount => Sender.ReceivedCalls().Count();

    public static IReadOnlyList<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
