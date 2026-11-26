using FluentResults;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Application.Behaviors;

/// <summary>
/// Klammert Commands mit einem <c>SaveChangesAsync</c>. Queries bleiben
/// unberührt. Gespeichert wird nur, wenn der Handler ein erfolgreiches Ergebnis
/// liefert – fehlgeschlagene Commands hinterlassen keine Änderungen.
/// </summary>
/// <typeparam name="TRequest">Der Request-Typ.</typeparam>
/// <typeparam name="TResponse">Der Antworttyp.</typeparam>
public sealed class UnitOfWorkBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IUnitOfWork> _unitsOfWork;
    private readonly ILogger<UnitOfWorkBehavior<TRequest, TResponse>> _logger;

    /// <summary>Erzeugt das Behavior.</summary>
    /// <param name="unitsOfWork">
    /// Alle registrierten Unit-of-Work-Implementierungen. Im modularen Monolithen
    /// besitzt jedes Modul eine eigene; die Sequenz erlaubt zudem den Betrieb ohne
    /// Persistenz (Tests, reine Query-Module).
    /// </param>
    /// <param name="logger">Logger.</param>
    public UnitOfWorkBehavior(
        IEnumerable<IUnitOfWork> unitsOfWork,
        ILogger<UnitOfWorkBehavior<TRequest, TResponse>> logger)
    {
        _unitsOfWork = unitsOfWork;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        if (request is not IBaseCommand)
        {
            return await next().ConfigureAwait(false);
        }

        var response = await next().ConfigureAwait(false);

        if (response is IResultBase { IsFailed: true })
        {
            _logger.LogDebug(
                "Command {RequestName} war nicht erfolgreich – es wird nicht gespeichert.",
                typeof(TRequest).Name);

            return response;
        }

        foreach (var unitOfWork in _unitsOfWork)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return response;
    }
}
