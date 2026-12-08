using FluentValidation;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Rental.Transfers;

// ---------------------------------------------------------------------------
// Maske «Transfer Mietartikel» (Menüschlüssel ProjectTransferRentItem; Entwurf Mietkonto 2.4, 2.7, 4.11,
// R-60 bis R-68, Ablauf 5; Paket MT). Routen unter api/v1/warehouse/rent-transfers.
//
// Ablauf der Oberfläche: Kunde wählen (ListRentTransferCustomers) → Quell-Dossier (ListRentTransferSources)
// → Ziel-Dossier (ListRentTransferTargets) → TransferRentItems legt nur den Plan an (kein fremder
// Schreibaufruf) → ResumeRentTransfer je Aufruf genau einen Quellauftrag, bis «Completed» oder
// «Interrupted». Scheitert ein Schritt, speichert der Befehl die Unterbrechung selbst und meldet den Fehler
// (Abweichung von Entwurf 5, siehe RentTransferCommands.cs); die Oberfläche liest dann GetRentTransfer und
// bietet «Fortsetzen». Erfolg mit «Interrupted» meldet ResumeRentTransfer nur, wenn von den geplanten
// Positionen keine mehr offen ist: dann plant ein neuer «Transfer» neu, «Fortsetzen» hilft nicht.
// ---------------------------------------------------------------------------

/// <summary>R-60: Kunden mit mindestens einer offenen Mietposition (Konto der Art «Miete»), geblättert.</summary>
/// <param name="Search">Teil von Name oder Kundennummer; leer: alle.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, höchstens <see cref="MaxPageSize"/>.</param>
public sealed record ListRentTransferCustomers(string? Search, int Page, int PageSize) : IQuery<PagedResult<RentTransferCustomerDto>>
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;
}

/// <summary>Zeile der Kundenliste.</summary>
/// <param name="CustomerId">Kunde.</param>
/// <param name="Number">Kundennummer (im Original «Abacus ID»).</param>
/// <param name="Name">Wie im Original die Kundenadresse (Name, Vorname, Strasse, PLZ, Ort); ohne Adresse der Name des Kunden.</param>
/// <param name="OpenLineCount">Offene Mietpositionen des Kontos mit Dossier.</param>
public sealed record RentTransferCustomerDto(Guid CustomerId, int Number, string Name, int OpenLineCount);

/// <summary>R-61: Dossiers der Aufträge mit offenen Mietpositionen dieses Kunden, nach Nummer absteigend.</summary>
public sealed record ListRentTransferSources(Guid CustomerId) : IQuery<IReadOnlyList<RentTransferDossierDto>>;

/// <summary>
/// R-62: offene Dossiers desselben Bereichs wie die Quelle, ohne die Quelle; gesperrte sind gekennzeichnet
/// (<see cref="RentTransferDossierDto.IsLocked"/>) und werden beim Transfer abgelehnt.
/// </summary>
/// <param name="SourceDossierId">Quell-Dossier.</param>
/// <param name="Search">Teil von Nummer oder Name.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, höchstens <see cref="MaxPageSize"/>.</param>
public sealed record ListRentTransferTargets(Guid SourceDossierId, string? Search, int Page, int PageSize) : IQuery<PagedResult<RentTransferDossierDto>>
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 100;
}

/// <summary>Zeile der Dossier-Listen (Spalten Dossier-Nr., Name, Sachbearbeiter, Kunde).</summary>
/// <param name="DossierId">Dossier.</param>
/// <param name="Number">Dossiernummer.</param>
/// <param name="Name">Name (Zeile 1).</param>
/// <param name="ResponsibleName">Sachbearbeiter.</param>
/// <param name="CustomerId">Kunde des Dossiers.</param>
/// <param name="CustomerName">Name des Kunden.</param>
/// <param name="IsLocked">Nicht offen, inaktiv oder gesperrt: als Ziel abgelehnt (R-63).</param>
/// <param name="OpenLineCount">Offene Mietpositionen des gewählten Kunden (nur Quelle; Ziel 0).</param>
public sealed record RentTransferDossierDto(
    Guid DossierId,
    long? Number,
    string Name,
    string ResponsibleName,
    Guid? CustomerId,
    string CustomerName,
    bool IsLocked,
    int OpenLineCount);

/// <summary>
/// Plant den Transfer (R-63, Schritt 1): prüft Rechte, Bereich, Ziel und offene Positionen und legt je
/// Quellauftrag einen Schritt mit vorab vergebener Id des neuen Auftrags an. Kein fremder Schreibaufruf.
/// Liefert die Id des Transfers; hat die Quelle schon einen Transfer nach demselben Ziel mit bestehendem neuem
/// Auftrag ohne umgehängte Positionen oder in Arbeit, dessen Id (sonst wird ein liegen gebliebener Plan ersetzt).
/// </summary>
public sealed record TransferRentItems(Guid SourceDossierId, Guid TargetDossierId) : ICommand<Guid>;

/// <summary>Führt den nächsten offenen Schritt aus (genau einen Quellauftrag; Schritte 2a bis 2c).</summary>
public sealed record ResumeRentTransfer(Guid TransferId) : ICommand<RentTransferDto>;

/// <summary>Stand eines Transfers.</summary>
public sealed record GetRentTransfer(Guid TransferId) : IQuery<RentTransferDto>;

/// <summary>Stand eines Transfers.</summary>
/// <param name="Id">Transfer.</param>
/// <param name="SourceDossierId">Quell-Dossier.</param>
/// <param name="TargetDossierId">Ziel-Dossier.</param>
/// <param name="State">Zustand.</param>
/// <param name="MovedCount">Umgezogene Positionen bisher.</param>
/// <param name="Message">Meldung am Ende (R-68) bzw. Grund der Unterbrechung.</param>
/// <param name="Steps">Je Quellauftrag ein Schritt, in ihrer Reihenfolge.</param>
public sealed record RentTransferDto(
    Guid Id,
    Guid SourceDossierId,
    Guid TargetDossierId,
    RentTransferState State,
    int MovedCount,
    string Message,
    IReadOnlyList<RentTransferStepDto> Steps);

/// <summary>Ein Schritt des Transfers.</summary>
/// <param name="SourceOrderId">Quellauftrag.</param>
/// <param name="NewOrderId">Neuer Auftrag (vorab vergeben).</param>
/// <param name="NewOrderNumber">Seine Nummer, sobald er besteht.</param>
/// <param name="State">Zustand des Schritts.</param>
/// <param name="Error">Grund, wenn der Schritt gescheitert ist.</param>
public sealed record RentTransferStepDto(Guid SourceOrderId, Guid NewOrderId, int? NewOrderNumber, RentTransferStepState State, string? Error);

public sealed class ListRentTransferCustomersValidator : AbstractValidator<ListRentTransferCustomers>
{
    public ListRentTransferCustomersValidator()
    {
        RuleFor(query => query.Search).MaximumLength(RentTransferRules.SearchMaxLength);
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListRentTransferCustomers.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {ListRentTransferCustomers.MaxPageSize}.");
    }
}

public sealed class ListRentTransferSourcesValidator : AbstractValidator<ListRentTransferSources>
{
    public ListRentTransferSourcesValidator()
    {
        RuleFor(query => query.CustomerId).NotEmpty().WithMessage("Bitte einen Kunden wählen.");
    }
}

public sealed class ListRentTransferTargetsValidator : AbstractValidator<ListRentTransferTargets>
{
    public ListRentTransferTargetsValidator()
    {
        RuleFor(query => query.SourceDossierId).NotEmpty().WithMessage("Bitte ein Quell-Dossier wählen.");
        RuleFor(query => query.Search).MaximumLength(RentTransferRules.SearchMaxLength);
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListRentTransferTargets.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {ListRentTransferTargets.MaxPageSize}.");
    }
}

public sealed class TransferRentItemsValidator : AbstractValidator<TransferRentItems>
{
    public TransferRentItemsValidator()
    {
        RuleFor(command => command.SourceDossierId).NotEmpty().WithMessage("Bitte ein Quell-Dossier wählen.");
        RuleFor(command => command.TargetDossierId).NotEmpty().WithMessage("Bitte ein Ziel-Dossier wählen.");
    }
}

public sealed class ResumeRentTransferValidator : AbstractValidator<ResumeRentTransfer>
{
    public ResumeRentTransferValidator()
    {
        RuleFor(command => command.TransferId).NotEmpty();
    }
}

public sealed class GetRentTransferValidator : AbstractValidator<GetRentTransfer>
{
    public GetRentTransferValidator()
    {
        RuleFor(query => query.TransferId).NotEmpty();
    }
}
