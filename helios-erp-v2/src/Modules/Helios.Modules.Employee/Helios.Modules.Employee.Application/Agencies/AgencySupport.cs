using System.Globalization;
using FluentResults;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Agencies;

internal static class AgencySupport
{
    public const string NameRequiredMessage = "Der Name der Agentur ist erforderlich.";
    public const string DepartmentRequiredMessage = "Der Bereich ist erforderlich.";
    public const string CountryInvalidMessage = "Das Land ist ungültig.";
    public const string SendTimeInvalidMessage = "Die Versandzeit muss eine Uhrzeit in der Form HH:mm sein.";
    public const string EmailInvalidMessage =
        "Die E-Mail-Adresse ist ungültig. Mehrere Adressen werden mit Strichpunkt getrennt.";

    private static readonly string[] SendTimeFormats = ["HH\\:mm", "H\\:mm", "HH\\:mm\\:ss"];

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Agenturen und der Kontakt einer Agentur gehören zu jeder Maske, die eine
    /// Agentur zeigt (Agenturmitarbeiter, Agenturfahrzeug, Agentur Bestellung). Sie verlangen
    /// deshalb kein Recht auf die Maske «Agentur Kontakt», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Agentur wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError AgencyNotFound(Guid id) => new("Agentur", id);

    /// <summary>
    /// Sagt, wer noch auf die Agentur verweist, z. B. «einem Agenturmitarbeiter und 3
    /// Agenturfahrzeugen»; <c>null</c>, wenn niemand auf sie verweist.
    /// </summary>
    public static string? DescribeUses(int agencyEmployees, int agencyVehicles)
    {
        var users = new List<string>();
        if (agencyEmployees > 0)
        {
            users.Add(agencyEmployees == 1 ? "einem Agenturmitarbeiter" : $"{agencyEmployees} Agenturmitarbeitern");
        }

        if (agencyVehicles > 0)
        {
            users.Add(agencyVehicles == 1 ? "einem Agenturfahrzeug" : $"{agencyVehicles} Agenturfahrzeugen");
        }

        return users.Count == 0 ? null : string.Join(" und ", users);
    }

    /// <summary>
    /// Zählt die nicht gelöschten Agenturmitarbeiter und Agenturfahrzeuge, die auf die Agentur
    /// verweisen, und beschreibt sie wie <see cref="DescribeUses"/>.
    /// </summary>
    public static async Task<string?> FindUsesAsync(
        IAgencyRepository repository,
        AgencyId id,
        CancellationToken cancellationToken)
    {
        var agencyEmployees = await repository.CountAgencyEmployeesAsync(id, cancellationToken);
        var agencyVehicles = await repository.CountAgencyVehiclesAsync(id, cancellationToken);
        return DescribeUses(agencyEmployees, agencyVehicles);
    }

    /// <summary>Liest die Versandzeit der API (<c>HH:mm</c>); leer heisst «keine».</summary>
    public static bool TryParseSendTime(string? value, out TimeOnly? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!TimeOnly.TryParseExact(value.Trim(), SendTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        time = parsed;
        return true;
    }

    public static bool IsSendTime(string? value) => TryParseSendTime(value, out _);

    public static bool IsEmail(string? value) => Agency.TryNormalizeEmail(value, out _);

    /// <summary>
    /// Verhindert zwei Agenturen desselben Bereichs mit demselben Namen (ohne Rücksicht auf Gross-
    /// und Kleinschreibung). Das Altsystem prüfte das nicht; in den Auswahllisten von
    /// Agenturmitarbeiter und Agenturfahrzeug, die nur den Namen zeigen, wären zwei gleich benannte
    /// Agenturen aber nicht zu unterscheiden.
    /// </summary>
    public static ConflictError? FindNameConflict(
        IReadOnlyList<Agency> agencies,
        string? name,
        Guid? departmentId,
        AgencyId? except)
    {
        var key = Agency.NormalizeNameKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var exists = agencies.Any(agency =>
            agency.DepartmentId == departmentId && agency.NameKey == key && (except is null || agency.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Agentur", Agency.NormalizeLine(name)) : null;
    }
}
