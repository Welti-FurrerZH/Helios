using FluentResults;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Example;

/// <summary>
/// Adapter des Beispiel-Ports <see cref="IUserNameLookup"/> (Geschäftskern-Vertrag, M-4): spricht
/// die Systemverwaltung nur über MediatR an, übersetzt deren Auswahlzeilen und reicht ihre Fehler
/// unverändert durch. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Ein echter Adapter liegt unter <c>Integration/&lt;Aufrufer&gt;/&lt;Ordner&gt;/&lt;Port ohne I&gt;Adapter.cs</c>
/// und wird in <see cref="IntegrationRegistration.AddHeliosIntegration"/> mit
/// <c>services.Replace(ServiceDescriptor.Scoped&lt;IPort, Adapter&gt;())</c> eingetragen.
/// </remarks>
internal sealed class UserNameLookupAdapter(ISender sender) : IUserNameLookup
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserNameEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return Result.Ok<IReadOnlyList<UserNameEntry>>([]);
        }

        var options = await ListAllAsync(cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<IReadOnlyList<UserNameEntry>>(options.Errors);
        }

        var wanted = userIds.ToHashSet();
        IReadOnlyList<UserNameEntry> entries = options.Value
            .Where(option => wanted.Contains(option.Id))
            .Select(ToEntry)
            .ToList();
        return Result.Ok(entries);
    }

    /// <inheritdoc />
    public async Task<Result<UserNameEntry>> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var options = await ListAllAsync(cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<UserNameEntry>(options.Errors);
        }

        var option = options.Value.FirstOrDefault(candidate => candidate.Id == userId);
        return option is null
            ? Result.Fail<UserNameEntry>(new NotFoundError("Benutzer", userId))
            : Result.Ok(ToEntry(option));
    }

    // Ein Aufruf liefert alle Benutzer der Firma (K-2). Gesperrte gehören dazu, weil sie bestehende
    // Verweise beschriften.
    private Task<Result<IReadOnlyList<UserOptionDto>>> ListAllAsync(CancellationToken cancellationToken) =>
        sender.Send(new ListUserOptions(IncludeInactive: true), cancellationToken);

    private static UserNameEntry ToEntry(UserOptionDto option) =>
        new(option.Id, option.DisplayName, option.Initials, option.IsLocked);
}
