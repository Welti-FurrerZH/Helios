using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity.Devices;

/// <summary>Identität eines Handgeräts, an dem sich Benutzer mit Personal-Nr. und PIN anmelden.</summary>
public readonly record struct SignInDeviceId(Guid Value) : IGuidStronglyTypedId<SignInDeviceId>
{
    public static SignInDeviceId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static SignInDeviceId New() => new(Guid.CreateVersion7());

    public static SignInDeviceId From(Guid value) => new(value);

    public static SignInDeviceId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out SignInDeviceId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new SignInDeviceId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
