using FluentResults;
using MediatR;

namespace Helios.Shared.Application.Messaging;

/// <summary>Handler für ein Kommando ohne Rückgabewert.</summary>
/// <typeparam name="TCommand">Der Kommandotyp.</typeparam>
public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand, Result>
    where TCommand : ICommand
{
}

/// <summary>Handler für ein Kommando mit Rückgabewert.</summary>
/// <typeparam name="TCommand">Der Kommandotyp.</typeparam>
/// <typeparam name="TResponse">Typ des Ergebnisses.</typeparam>
public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, Result<TResponse>>
    where TCommand : ICommand<TResponse>
{
}
