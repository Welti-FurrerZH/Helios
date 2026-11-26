using System.Globalization;
using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Invoice.Orders;

/// <summary>
/// Schreibaufrufe der Adapter der Rechnung an das Modul Auftrag. Ein Versionskonflikt beim Speichern
/// des verschachtelten Befehls (Position, Auftragskopf oder Rückmeldung gleichzeitig geändert) wird zum
/// <see cref="ConflictError"/>, statt als Ausnahme die Rechnung abzubrechen: Nach dem Abschliessen ist
/// die Nummer schon vergeben, die Nachmeldung ist dann eine Warnung, und der Abgleich wiederholt sie
/// (Entwurf Rechnung 5.5, 5.10; Muster <c>QuotationHandoverSourceAdapter</c>). Der Kontext des
/// Auftrags hat seine veralteten Änderungen dabei schon verworfen.
/// </summary>
internal static class InvoiceOrderCommands
{
    /// <summary>Sendet den Befehl; ein Versionskonflikt wird zum Fehler.</summary>
    public static async Task<Result> SendAsync(ISender sender, IRequest<Result> command, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sender);
        try
        {
            return await sender.Send(command, cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result.Fail(ConflictOf(name, exception));
        }
    }

    /// <summary>Der Fehler zu einem Versionskonflikt; er nennt Befehl und Entitätstyp, keine Inhalte.</summary>
    private static ConflictError ConflictOf(string command, ConcurrencyConflictException exception)
    {
        var error = new ConflictError(string.Create(
            CultureInfo.InvariantCulture,
            $"Die Meldung an den Auftrag ({command}) ist an einer gleichzeitigen Änderung gescheitert ({exception.EntityType})."));
        error.WithMetadata("command", command);
        error.WithMetadata("entityType", exception.EntityType);
        return error;
    }
}
