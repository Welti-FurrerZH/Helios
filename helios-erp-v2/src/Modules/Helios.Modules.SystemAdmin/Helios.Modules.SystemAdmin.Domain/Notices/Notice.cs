using System.Text;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Notices;

/// <summary>
/// Interne Mitteilung einer Firma, die auf der Startseite allen angemeldeten Benutzern
/// gezeigt wird.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblTextDashboard</c>, Maske «Text Dashboard (interne Mitteilungen)». Titel und
/// Text lagen dort je Sprache in <c>tblTextDetail</c>; der Text war formatiert (RTF). Hier hat
/// eine Mitteilung genau einen Titel und einen Text, und der Text ist reiner Text: er wird
/// allen Benutzern gezeigt und darf deshalb kein Markup enthalten, das der Browser ausführt.
/// </para>
/// <para>
/// Gezeigt wird eine Mitteilung, wenn sie aktiv ist und ihr Datum erreicht ist
/// (<see cref="IsVisibleOn"/>). Das Altsystem achtete nur auf «Aktiv».
/// </para>
/// </remarks>
public sealed class Notice : AuditableEntity<NoticeId>
{
    public const int TitleMaxLength = 200;

    /// <summary>Höchstlänge des Textes. Das Altsystem kannte keine Grenze (<c>nvarchar(max)</c>).</summary>
    public const int TextMaxLength = 20000;

    private Notice(NoticeId id)
        : base(id)
    {
        Title = string.Empty;
        Text = string.Empty;
    }

    private Notice()
    {
        Title = string.Empty;
        Text = string.Empty;
    }

    /// <summary>Feld «Datum» der Maske (<c>dtmIssueDate</c>): ab diesem Tag wird die Mitteilung gezeigt.</summary>
    public DateOnly IssueDate { get; private set; }

    /// <summary>Feld «Titel»; im Altsystem die Beschriftung des Reiters der Mitteilung.</summary>
    public string Title { get; private set; }

    /// <summary>Text der Mitteilung als reiner Text; Zeilenumbrüche sind <c>\n</c>.</summary>
    public string Text { get; private set; }

    /// <summary>Feld «Sortierung» (<c>intSort</c>): Reihenfolge auf der Startseite, aufsteigend.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Feld «Aktiv»: nur aktive Mitteilungen erscheinen auf der Startseite.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTextDashboard.intTextDashboardID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static Notice Create(
        NoticeId id,
        DateOnly issueDate,
        string? title,
        string? text,
        int sortOrder,
        bool isActive,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Mitteilung darf nicht leer sein.", nameof(id));
        }

        var notice = new Notice(id) { LegacyId = legacyId };
        notice.Change(issueDate, title, text, sortOrder, isActive);
        return notice;
    }

    /// <summary>Ändert die Angaben der Mitteilung. Nach einem Fehler ist sie unverändert.</summary>
    public void Change(DateOnly issueDate, string? title, string? text, int sortOrder, bool isActive)
    {
        if (issueDate == default)
        {
            throw new BusinessRuleViolationException("systemadmin.notice.issue_date_required", "Das Datum ist erforderlich.");
        }

        var newTitle = NormalizeTitle(title);
        if (newTitle.Length == 0)
        {
            throw new BusinessRuleViolationException("systemadmin.notice.title_invalid", "Der Titel ist erforderlich.");
        }

        if (newTitle.Length > TitleMaxLength)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.notice.title_invalid",
                $"Der Titel darf höchstens {TitleMaxLength} Zeichen lang sein.");
        }

        var newText = NormalizeText(text);
        if (newText.Length > TextMaxLength)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.notice.text_too_long",
                $"Der Text darf höchstens {TextMaxLength} Zeichen lang sein.");
        }

        IssueDate = issueDate;
        Title = newTitle;
        Text = newText;
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    /// <summary>Ob die Mitteilung an diesem Tag auf der Startseite erscheint: aktiv und Datum erreicht.</summary>
    // Wie im Original entscheidet allein «Aktiv»; das Datum ist eine Angabe, keine Gültigkeit.
    public bool IsVisibleOn(DateOnly day) => IsActive;

    /// <summary>Der Titel ist einzeilig: Zeilenumbrüche und Tabulatoren werden zu Leerzeichen.</summary>
    private static string NormalizeTitle(string? value)
    {
        var builder = new StringBuilder((value ?? string.Empty).Length);
        foreach (var character in value ?? string.Empty)
        {
            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// Vereinheitlicht die Zeilenumbrüche auf <c>\n</c>, entfernt übrige Steuerzeichen (ausser
    /// Tabulator) und Leerraum am Anfang und am Ende.
    /// </summary>
    private static string NormalizeText(string? value)
    {
        var source = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var builder = new StringBuilder(source.Length);
        foreach (var character in source)
        {
            if (character is '\n' or '\t' || !char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Trim();
    }
}
