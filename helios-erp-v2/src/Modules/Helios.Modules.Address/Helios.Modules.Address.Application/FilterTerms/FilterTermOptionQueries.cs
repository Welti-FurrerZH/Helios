using FluentResults;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.FilterTerms;

// Lesezugriff für andere Masken (Adresse, Adresssuche, Selektionen):
//
//   var result   = await sender.Send(new ListFilterTermOptions(), cancellationToken);
//   var category = result.Value.FirstOrDefault(group => group.Number == FilterTermGroup.CategoryNumber);
//
// Im Altsystem lädt die Maske «Adresse» die Begriffe über usp_SYST_GetTextFilter und
// usp_SYST_GetTextFilterList, unabhängig vom Recht auf die Maske «Adressen Filterbegriffe».
// Die Abfrage hier verlangt deshalb nur eine Anmeldung.

/// <summary>
/// Die Gruppen des Mandanten mit ihren Begriffen für Auswahllisten, sortiert nach der Nummer
/// der Gruppe; die Begriffe nach dem Text.
/// </summary>
/// <param name="IncludeDeleted">
/// Auch gelöschte Begriffe (und gelöschte Gruppen) liefern. Nötig, wo bestehende Verweise
/// aufgelöst werden: Eine Adresse zeigt ihre Begriffe, auch wenn einer später gelöscht wurde
/// (im Altsystem ebenso). Für die Auswahl in einem Formular bleibt es bei <c>false</c>.
/// </param>
public sealed record ListFilterTermOptions(bool IncludeDeleted = false) : IQuery<IReadOnlyList<FilterTermGroupOptionDto>>;

public sealed class ListFilterTermOptionsHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListFilterTermOptions, IReadOnlyList<FilterTermGroupOptionDto>>
{
    public async Task<Result<IReadOnlyList<FilterTermGroupOptionDto>>> Handle(ListFilterTermOptions query, CancellationToken cancellationToken)
    {
        var signedIn = FilterTermSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var groups = query.IncludeDeleted
            ? await repository.ListIncludingDeletedAsync(cancellationToken)
            : await repository.ListAsync(cancellationToken);

        IReadOnlyList<FilterTermGroupOptionDto> result = groups
            .OrderBy(group => group.Number)
            .Select(group => group.ToOptionDto(query.IncludeDeleted))
            .ToList();

        return Result.Ok(result);
    }
}
