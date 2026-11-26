using FluentResults;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.SystemAdmin.Application.Navigation;

/// <summary>Menüknoten für die Oberfläche.</summary>
/// <param name="Title">Beschriftung.</param>
/// <param name="ScreenKey">Schlüssel der Maske oder <c>null</c> bei Untermenü und Trennlinie.</param>
/// <param name="Enabled">Der Menüpunkt ist wählbar; sonst wird er grau gezeigt.</param>
/// <param name="Separator">Der Knoten ist eine Trennlinie.</param>
/// <param name="Children">Einträge eines Untermenüs.</param>
public sealed record MenuNodeDto(string Title, string? ScreenKey, bool Enabled, bool Separator, IReadOnlyList<MenuNodeDto> Children);

public sealed record MenuDto(IReadOnlyList<MenuNodeDto> Menu);

/// <summary>
/// Hauptmenü des angemeldeten Benutzers. Wie im Altsystem blendet «Sichtbar» einen Menüpunkt
/// ein oder aus und «Berechtigt» schaltet ihn frei; Untermenüs ohne sichtbaren Eintrag
/// entfallen, Untermenüs ohne wählbaren Eintrag sind grau.
/// </summary>
public sealed record GetMenu : IQuery<MenuDto>;

public sealed class GetMenuHandler(SessionContext sessionContext) : IQueryHandler<GetMenu, MenuDto>
{
    public Task<Result<MenuDto>> Handle(GetMenu query, CancellationToken cancellationToken)
    {
        if (sessionContext.Current is not { } principal)
        {
            return Task.FromResult(Result.Fail<MenuDto>(new UnauthorizedError()));
        }

        var menu = MenuBuilder.Build(MenuCatalog.Default.Menu, principal.ScreenAccess);
        return Task.FromResult(Result.Ok(new MenuDto(menu)));
    }
}

/// <summary>Wendet die Rechte einer Rolle auf den Menübaum an.</summary>
public static class MenuBuilder
{
    public static IReadOnlyList<MenuNodeDto> Build(
        IReadOnlyList<MenuNode> nodes,
        IReadOnlyDictionary<string, AccessRights> access)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(access);

        var result = new List<MenuNodeDto>();
        foreach (var node in nodes)
        {
            if (node.IsSeparator)
            {
                result.Add(new MenuNodeDto(string.Empty, null, false, true, []));
                continue;
            }

            if (node.ScreenKey is { } screenKey)
            {
                var rights = access.GetValueOrDefault(screenKey, AccessRights.None);
                if (rights.IsVisible)
                {
                    result.Add(new MenuNodeDto(node.Title, screenKey, rights.IsEnabled, false, []));
                }

                continue;
            }

            var children = Build(node.Children, access);
            if (children.Any(child => !child.Separator))
            {
                result.Add(new MenuNodeDto(node.Title, null, children.Any(child => child.Enabled), false, children));
            }
        }

        return TrimSeparators(result);
    }

    /// <summary>Entfernt Trennlinien am Rand und fasst aufeinanderfolgende zusammen.</summary>
    private static List<MenuNodeDto> TrimSeparators(List<MenuNodeDto> nodes)
    {
        var trimmed = new List<MenuNodeDto>(nodes.Count);
        foreach (var node in nodes)
        {
            if (node.Separator && (trimmed.Count == 0 || trimmed[^1].Separator))
            {
                continue;
            }

            trimmed.Add(node);
        }

        if (trimmed.Count > 0 && trimmed[^1].Separator)
        {
            trimmed.RemoveAt(trimmed.Count - 1);
        }

        return trimmed;
    }
}
