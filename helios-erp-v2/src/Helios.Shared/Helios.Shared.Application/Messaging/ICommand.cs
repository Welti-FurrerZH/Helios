using FluentResults;
using MediatR;

namespace Helios.Shared.Application.Messaging;

/// <summary>
/// Zustandsveränderndes Kommando ohne Rückgabewert. Commands werden vom
/// <c>UnitOfWorkBehavior</c> automatisch in eine Transaktion eingebettet.
/// </summary>
public interface ICommand : IRequest<Result>, IBaseCommand
{
}

/// <summary>
/// Zustandsveränderndes Kommando mit Rückgabewert.
/// </summary>
/// <typeparam name="TResponse">Typ des Ergebnisses.</typeparam>
public interface ICommand<TResponse> : IRequest<Result<TResponse>>, IBaseCommand
{
}

/// <summary>
/// Nicht-generischer Marker für alle Commands. Wird von den Pipeline-Behaviors
/// zur Typprüfung genutzt, da generische Interfaces dort nicht direkt
/// abgefragt werden können.
/// </summary>
public interface IBaseCommand
{
}
