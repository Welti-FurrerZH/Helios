using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

/// <summary>Regelnamen, Fehler und gemeinsame Prüfungen der Maske «Agentur Bestellung».</summary>
public static class AgencyOrderSupport
{
    /// <summary>Tiefster Status einer Etappe, deren Agentur-Ressourcen bestellt werden (R-40: disponiert).</summary>
    public const int MinTaskStatus = 25;

    /// <summary>Höchster Status einer Etappe, deren Agentur-Ressourcen bestellt werden (R-40).</summary>
    public const int MaxTaskStatus = 29;

    /// <summary>Regelname: Die Agentur hat keinen Empfänger für Bestellungen (R-44).</summary>
    public const string NoRecipientRule = "disposition.agency_order.no_recipient";

    /// <summary>Regelname: Keine Ressource der Agentur steht an diesem Tag auf einer disponierten Etappe (R-44).</summary>
    public const string NoResourcesRule = "disposition.agency_order.no_resources";

    /// <summary>Regelname: Der Mail-Text der Agentur enthält Platzhalter, die sich nicht ersetzen lassen.</summary>
    public const string PlaceholdersRule = "disposition.agency_order.mail_placeholders";

    /// <summary>Regelname: Das Bestell-PDF lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = "disposition.agency_order.not_printable";

    /// <summary>Regelname: Ein angekreuztes Arbeitspapier gehört zu keiner Etappe der Bestellung.</summary>
    public const string UnknownPaperRule = "disposition.agency_order.unknown_paper";

    public const string NoRecipientMessage = "Die Agentur hat keinen Empfänger für Bestellungen (Maske «Agentur Kontakt», E-Mail).";

    public const string NoResourcesMessage = "An diesem Tag steht keine Ressource dieser Agentur auf einer disponierten Etappe des Bereichs.";

    /// <summary>Die Etappe ist disponiert und noch nicht rückgemeldet (R-40: Status 25 bis 29).</summary>
    public static bool IsOrderableStatus(int taskStatus) => taskStatus is >= MinTaskStatus and <= MaxTaskStatus;

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Bestellung wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError AgencyNotFound(Guid id) => new("Agentur", id);

    /// <summary>
    /// Recht und Bereich (Original: Der Bereich ist für Nicht-Administratoren gesperrt und steht auf
    /// dem Bereich des Benutzers, <c>XA:35-36</c>, <c>XA:147</c>): Wer nicht Administrator ist,
    /// arbeitet nur in seinem eigenen Bereich.
    /// </summary>
    public static async Task<Result> EnsureAccessAsync(
        ICurrentUser currentUser,
        IDispositionNames names,
        string permission,
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var allowed = DispositionPermissions.EnsurePermission(currentUser, permission);
        if (allowed.IsFailed || DispositionPermissions.IsAdministrator(currentUser))
        {
            return allowed;
        }

        var user = currentUser.Id is { } userId
            ? await names.GetUserAsync(userId.Value, cancellationToken).ConfigureAwait(false)
            : null;
        return DispositionPermissions.EnsureDepartment(currentUser, departmentId, user?.DepartmentId);
    }

    /// <summary>
    /// Prüft die Versionsmarke: Besteht die Bestellung, muss die Marke stimmen; besteht sie nicht,
    /// darf keine Marke genannt sein (sonst hat jemand anderes inzwischen gespeichert).
    /// </summary>
    public static bool VersionMatches(uint? expected, uint? actual) => expected == actual;
}

/// <summary>Schreibweisen der Maske und des Bestell-PDF, unabhängig von der Einstellung des Servers.</summary>
public static class AgencyOrderFormat
{
    private const int OrderBlockSize = 100_000;

    private static readonly string[] _weekdays = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    /// <summary>Datum <c>dd.MM.yyyy</c>.</summary>
    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Tag mit Wochentag: «Donnerstag, 26.11.2026».</summary>
    public static string DateWithWeekday(DateOnly value) => $"{_weekdays[(int)value.DayOfWeek]}, {Date(value)}";

    /// <summary>Zeit <c>HH:mm</c>; leer ohne Zeit.</summary>
    public static string Time(TimeOnly? value) =>
        value is { } time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>
    /// «Dauer» als <c>HH:mm</c> zwischen Beginn und Ende (Original: Minuten zwischen
    /// <c>dtmGrossTimeFrom</c> und <c>dtmGrossTimeTo</c>); leer, wenn eine Zeit fehlt oder das Ende
    /// vor dem Beginn liegt.
    /// </summary>
    public static string Duration(TimeOnly? from, TimeOnly? to)
    {
        if (from is not { } start || to is not { } end || end < start)
        {
            return string.Empty;
        }

        var minutes = (int)(end - start).TotalMinutes;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60:00}:{minutes % 60:00}");
    }

    /// <summary>
    /// Auftragsnummer wie in der Oberfläche (<c>formatOrderNumber</c>): Bereichsnummer, Bindestrich,
    /// laufende Nummer fünfstellig; leer ohne Nummer.
    /// </summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{number / OrderBlockSize}-{number % OrderBlockSize:00000}");

    /// <summary>«Nr.-A-Etappe» wie im Original (<c>udf_ORDE_FormatOrderNo</c> + «-A» + Etappe): «300-00012-A1».</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{OrderNumber(orderNumber)}-A{taskNumber}");

    /// <summary>Dossiernummer wie in der Oberfläche: bis fünf Stellen unverändert, sonst «ddd.jj.mm.nnn»; leer ohne.</summary>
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
        return string.Join('.', new[] { Slice(0, 3), Slice(3, 5), Slice(5, 7), Slice(7, text.Length) }.Where(part => part.Length > 0));
    }

    /// <summary>
    /// Dateiname des Bestell-PDF (R-41, Original <c>BL:2833</c>):
    /// <c>Agenturbestellung-&lt;Agentur&gt;-&lt;TT.MM.JJJJ&gt;.pdf</c>. Zeichen, die in Dateinamen
    /// unzulässig sind, werden aus dem Namen der Agentur entfernt.
    /// </summary>
    public static string FileName(string? agencyName, DateOnly date)
    {
        var name = new string((agencyName ?? string.Empty)
            .Where(character => !char.IsControl(character) && character is not ('/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'))
            .ToArray()).Trim().Trim('.');
        if (name.Length > 80)
        {
            name = name[..80].TrimEnd();
        }

        return name.Length == 0
            ? $"Agenturbestellung-{Date(date)}.pdf"
            : $"Agenturbestellung-{name}-{Date(date)}.pdf";
    }
}
