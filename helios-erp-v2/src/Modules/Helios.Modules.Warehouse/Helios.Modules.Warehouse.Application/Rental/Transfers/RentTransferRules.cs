using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Rental.Transfers;

/// <summary>Regeln, Grenzen, Meldungen und Abbildungen des Transfers (Entwurf Mietkonto 4.11; Paket MT).</summary>
public static class RentTransferRules
{
    /// <summary>Für die Quelle läuft schon ein Transfer mit erledigten Schritten nach einem anderen Ziel.</summary>
    public const string UnfinishedRule = "warehouse.rent.transfer_unfinished";

    /// <summary>Ein Quellauftrag hat mehr offene Mietpositionen, als ein Schritt umziehen kann.</summary>
    public const string TooManyPositionsRule = "warehouse.rent.transfer_too_many_positions";

    /// <summary>Positionen je Schritt: Grenze von <c>TransferRentalOrder</c> (Auftrag, 1 bis 200 Ids).</summary>
    public const int MaxPositionsPerOrder = 200;

    /// <summary>Schutzgrenze der Kundenliste (heute einige hundert Kunden mit Mietpositionen).</summary>
    public const int CustomerLimit = 10_000;

    /// <summary>Schutzgrenze der Quell-Dossiers eines Kunden.</summary>
    public const int SourceLimit = 2_000;

    /// <summary>Höchstlänge der Suche.</summary>
    public const int SearchMaxLength = 100;

    /// <summary>Kurzname von <see cref="IWarehouseNames"/> in <c>IntegrationErrors.Unavailable</c> (Gesamtplan).</summary>
    public const string NamesPort = "warehouse_names";

    private static readonly CultureInfo _swiss = CultureInfo.GetCultureInfo("de-CH");

    /// <summary>Namen in Schweizer Sortierung, ohne Gross- und Kleinschreibung.</summary>
    public static StringComparer NameComparer { get; } = StringComparer.Create(_swiss, ignoreCase: true);

    /// <summary>Enthält <paramref name="text"/> den Suchbegriff (Schweizer Regeln, ohne Gross- und Kleinschreibung)?</summary>
    public static bool ContainsText(string? text, string term) =>
        !string.IsNullOrEmpty(text) && _swiss.CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase) >= 0;

    /// <summary>
    /// Übertragbare Position (R-63): nicht geschlossen, Saldo &gt; 0, Art 3 ohne Lagermiete, mit
    /// Auftragsposition (ohne Position kann der Auftrag nichts kopieren; das Original zieht solche nie um).
    /// </summary>
    public static bool IsTransferable(RentAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return RentLineRules.IsTransferCandidate(line) && line.PositionId is { } position && position != Guid.Empty;
    }

    /// <summary>Dossiernummer wie in der Oberfläche: bis fünf Stellen unverändert, sonst «ddd.jj.mm.nnn».</summary>
    public static string DossierNumber(long? number)
    {
        if (number is not { } value || value <= 0)
        {
            return string.Empty;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 5)
        {
            return text;
        }

        string Slice(int start, int end) => start >= text.Length ? string.Empty : text[start..Math.Min(end, text.Length)];
        return $"{Slice(0, 3)}.{Slice(3, 5)}.{Slice(5, 7)}.{Slice(7, text.Length)}";
    }

    /// <summary>R-68: Meldung am Ende.</summary>
    public static string CompletedMessage(int movedCount, long? sourceNumber, long? targetNumber) =>
        $"{movedCount} Artikel wurden von Dossier: {DossierNumber(sourceNumber)} nach Dossier: {DossierNumber(targetNumber)} transferiert.";

    /// <summary>Grund der Unterbrechung eines Schritts: welcher Auftrag, dann der Fehler.</summary>
    public static string StepFailure(int sequence, int stepCount, IEnumerable<IError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var reason = string.Join(" ", errors.Select(error => error.Message).Where(message => !string.IsNullOrWhiteSpace(message)).Distinct());
        return $"Auftrag {sequence} von {stepCount}: {(reason.Length == 0 ? "unbekannter Fehler." : reason)}";
    }

    public static BusinessRuleError Unfinished(long? targetNumber) =>
        RentalErrors.Rule(
            UnfinishedRule,
            $"Für dieses Quell-Dossier ist ein Transfer nach Dossier {DossierNumber(targetNumber)} noch nicht abgeschlossen. Bitte zuerst diesen Transfer fortsetzen (dasselbe Ziel wählen und «Transfer»).");

    public static BusinessRuleError TooManyPositions(int orderNumber, int count) =>
        RentalErrors.Rule(
            TooManyPositionsRule,
            $"Auftrag {orderNumber} hat {count} offene Mietpositionen; ein Transfer zieht je Auftrag höchstens {MaxPositionsPerOrder} um.");

    /// <summary>Ein Schritt ohne offene Position (inzwischen zurückgenommen oder geschlossen).</summary>
    public static BusinessRuleError NothingLeft(int sequence, int stepCount) =>
        RentalErrors.Rule(
            RentalErrors.TransferNothingOpenRule,
            $"Auftrag {sequence} von {stepCount}: Im Quellauftrag ist keine Mietposition mehr offen. Bitte «Transfer» erneut auslösen.");

    public static NotFoundError SourceNotFound() => new("Das Quell-Dossier wurde nicht gefunden.");

    public static NotFoundError TargetNotFound() => new("Das Ziel-Dossier wurde nicht gefunden.");

    /// <summary>Gesperrt für den Transfer: nicht offen, inaktiv oder gesperrt (R-62, R-63; A-Dos-09).</summary>
    public static bool IsLockedTarget(WarehouseDossier dossier)
    {
        ArgumentNullException.ThrowIfNull(dossier);
        return dossier.IsLocked || !dossier.IsOpen || !dossier.IsActive || dossier.IsDeleted;
    }

    /// <summary>Fehler des ersten nicht angeschlossenen Ports, sonst Erfolg (<c>null</c>: Port wird nicht gebraucht).</summary>
    internal static Result EnsurePorts(IWarehouseNames names, IRentOrderDirectory? orders, IRentDossierDirectory? dossiers)
    {
        if (!names.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(NamesPort));
        }

        if (orders is { IsAvailable: false })
        {
            return Result.Fail(IntegrationErrors.Unavailable(UnavailableRentOrderDirectory.PortName));
        }

        return dossiers is { IsAvailable: false }
            ? Result.Fail(IntegrationErrors.Unavailable(UnavailableRentDossierDirectory.PortName))
            : Result.Ok();
    }

    internal static RentTransferDto ToDto(RentTransfer transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        return new RentTransferDto(
            transfer.Id.Value,
            transfer.SourceDossierId,
            transfer.TargetDossierId,
            transfer.State,
            transfer.MovedCount,
            transfer.Message,
            [.. transfer.Steps.Select(step => new RentTransferStepDto(step.SourceOrderId, step.NewOrderId, step.NewOrderNumber, step.State, step.Error))]);
    }
}
