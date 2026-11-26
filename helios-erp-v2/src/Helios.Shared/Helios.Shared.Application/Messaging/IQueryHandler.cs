using FluentResults;
using MediatR;

namespace Helios.Shared.Application.Messaging;

/// <summary>Handler für eine lesende Abfrage.</summary>
/// <typeparam name="TQuery">Der Abfragetyp.</typeparam>
/// <typeparam name="TResponse">Typ des Abfrageergebnisses.</typeparam>
public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, Result<TResponse>>
    where TQuery : IQuery<TResponse>
{
}
