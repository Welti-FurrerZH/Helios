using FluentResults;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.Salutations;

// Lesezugriff für andere Masken und Module (Adresse, Kontakt, Benutzer, Dokumente):
//
//   var result = await sender.Send(new ListSalutationOptions(), cancellationToken);
//   var name   = result.Value[0].NameIn(LanguageCode.Fr);
//
// Im Altsystem laden die Masken «Adresse», «Mitarbeiter» und «Benutzer» die Anreden über
// dieselbe Prozedur wie die Maske «Anrede», unabhängig vom Recht auf diese Maske. Die
// Abfragen hier verlangen deshalb nur eine Anmeldung.

/// <summary>
/// Die Anreden des Mandanten für Auswahllisten und Dokumente, sortiert nach der deutschen Anrede.
/// </summary>
/// <param name="IncludeDeleted">
/// Auch gelöschte Anreden liefern. Nötig, wo bestehende Verweise aufgelöst werden: Eine Adresse
/// behält ihre Anrede, auch wenn diese später gelöscht wurde (im Altsystem ebenso).
/// </param>
public sealed record ListSalutationOptions(bool IncludeDeleted = false) : IQuery<IReadOnlyList<SalutationOptionDto>>;

public sealed class ListSalutationOptionsHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListSalutationOptions, IReadOnlyList<SalutationOptionDto>>
{
    public async Task<Result<IReadOnlyList<SalutationOptionDto>>> Handle(ListSalutationOptions query, CancellationToken cancellationToken)
    {
        var signedIn = SalutationSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var salutations = query.IncludeDeleted
            ? await repository.ListIncludingDeletedAsync(cancellationToken)
            : await repository.ListAsync(cancellationToken);

        IReadOnlyList<SalutationOptionDto> result = salutations
            .OrderBy(salutation => salutation.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(salutation => salutation.CreatedAt)
            .Select(salutation => salutation.ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Eine Anrede anhand ihrer Id, auch wenn sie inzwischen gelöscht ist
/// (<see cref="SalutationOptionDto.IsDeleted"/>).
/// </summary>
public sealed record GetSalutationOption(Guid Id) : IQuery<SalutationOptionDto>;

public sealed class GetSalutationOptionHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetSalutationOption, SalutationOptionDto>
{
    public async Task<Result<SalutationOptionDto>> Handle(GetSalutationOption query, CancellationToken cancellationToken)
    {
        var signedIn = SalutationSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Die Tabelle ist klein (im Altsystem 7 Zeilen); eine eigene Abfrage je Id lohnt sich nicht.
        var id = SalutationId.From(query.Id);
        var salutations = await repository.ListIncludingDeletedAsync(cancellationToken);
        var salutation = salutations.FirstOrDefault(entry => entry.Id == id);

        return salutation is null
            ? Result.Fail<SalutationOptionDto>(SalutationSupport.SalutationNotFound(query.Id))
            : Result.Ok(salutation.ToOptionDto());
    }
}
