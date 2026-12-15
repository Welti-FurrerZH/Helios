using System.Globalization;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>
/// Regeln einer PIN für die Anmeldung an Handgeräten (WR-S02, C-095): genau so viele Ziffern wie
/// eingestellt, nicht lauter gleiche Ziffern, keine Folge auf- oder absteigender Ziffern, nicht die
/// Personal-Nr. Eine PIN gilt nur zusammen mit einem eingerichteten Gerät und ist nach fünf
/// Fehlversuchen gesperrt; diese Regeln schliessen die PINs aus, die zuerst geraten werden.
/// </summary>
public static class DevicePinPolicy
{
    /// <summary>Weniger Ziffern lässt die Regel nicht zu, gleich was eingestellt ist.</summary>
    public const int MinimumLength = 6;

    /// <summary>Mehr Ziffern lässt die Regel nicht zu.</summary>
    public const int MaximumLength = 12;

    public const string RuleLength = "systemadmin.device_pin.length";
    public const string RuleDigitsOnly = "systemadmin.device_pin.digits_only";
    public const string RuleRepeated = "systemadmin.device_pin.repeated_digit";
    public const string RuleSequence = "systemadmin.device_pin.sequence";
    public const string RulePersonnelNumber = "systemadmin.device_pin.personnel_number";

    /// <summary>Prüft eine PIN.</summary>
    /// <param name="pin">Die eingegebene PIN.</param>
    /// <param name="length">Eingestellte Anzahl Ziffern (<see cref="AuthOptions.DevicePinLength"/>).</param>
    /// <param name="personnelNumber">Personal-Nr. des Benutzers; <c>null</c>, wenn keine erfasst ist.</param>
    /// <returns><c>null</c>, wenn die PIN gültig ist, sonst der Name der verletzten Regel.</returns>
    public static string? Validate(string? pin, int length, int? personnelNumber)
    {
        var required = EffectiveLength(length);
        if (string.IsNullOrEmpty(pin) || pin.Length != required)
        {
            return pin is not null && pin.Length > 0 && !pin.All(char.IsAsciiDigit) ? RuleDigitsOnly : RuleLength;
        }

        if (!pin.All(char.IsAsciiDigit))
        {
            return RuleDigitsOnly;
        }

        if (pin.All(digit => digit == pin[0]))
        {
            return RuleRepeated;
        }

        if (IsSequence(pin, +1) || IsSequence(pin, -1))
        {
            return RuleSequence;
        }

        // Auch mit führenden Nullen («004711» bei Personal-Nr. 4711).
        if (personnelNumber is { } number
            && long.TryParse(pin, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value == number)
        {
            return RulePersonnelNumber;
        }

        return null;
    }

    /// <summary>Meldung für die Oberfläche zu einer verletzten Regel. Die PIN selbst steht nie darin.</summary>
    public static string MessageFor(string rule, int length) => rule switch
    {
        RuleLength or RuleDigitsOnly => $"Die PIN muss aus genau {EffectiveLength(length)} Ziffern bestehen.",
        RuleRepeated => "Die PIN darf nicht aus lauter gleichen Ziffern bestehen.",
        RuleSequence => "Die PIN darf keine Folge auf- oder absteigender Ziffern sein.",
        RulePersonnelNumber => "Die PIN darf nicht die Personal-Nr. sein.",
        _ => "Die PIN ist nicht zulässig.",
    };

    /// <summary>Die Anzahl Ziffern, die tatsächlich gilt: die Einstellung, begrenzt auf 6 bis 12.</summary>
    public static int EffectiveLength(int length) => Math.Clamp(length, MinimumLength, MaximumLength);

    /// <summary>Jede Ziffer folgt auf die vorige mit Abstand <paramref name="step"/>, über 9 und 0 hinweg (z. B. 890123).</summary>
    private static bool IsSequence(string pin, int step)
    {
        for (var index = 1; index < pin.Length; index++)
        {
            var expected = ((pin[index - 1] - '0') + step + 10) % 10;
            if (pin[index] - '0' != expected)
            {
                return false;
            }
        }

        return true;
    }
}
