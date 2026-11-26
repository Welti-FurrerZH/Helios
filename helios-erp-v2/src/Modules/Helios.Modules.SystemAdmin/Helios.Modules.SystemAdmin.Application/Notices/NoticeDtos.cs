using Helios.Modules.SystemAdmin.Domain.Notices;

namespace Helios.Modules.SystemAdmin.Application.Notices;

/// <summary>Interne Mitteilung, wie die Maske «Text Dashboard (interne Mitteilungen)» sie zeigt.</summary>
/// <param name="IssueDate">Feld «Datum»: ab diesem Tag erscheint die Mitteilung auf der Startseite.</param>
/// <param name="Text">Reiner Text; Zeilenumbrüche sind <c>\n</c>. Darf nie als HTML ausgegeben werden.</param>
/// <param name="SortOrder">Feld «Sortierung»: Reihenfolge auf der Startseite, aufsteigend.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record NoticeDto(
    Guid Id,
    DateOnly IssueDate,
    string Title,
    string Text,
    int SortOrder,
    bool IsActive,
    uint Version);

/// <summary>
/// Mitteilung für die Startseite. Enthält nur, was dort gezeigt wird: wer sie liest, muss die
/// Maske der Mitteilungen nicht öffnen dürfen.
/// </summary>
/// <param name="Text">Reiner Text; Zeilenumbrüche sind <c>\n</c>. Darf nie als HTML ausgegeben werden.</param>
public sealed record CurrentNoticeDto(Guid Id, DateOnly IssueDate, string Title, string Text);

internal static class NoticeMapping
{
    public static NoticeDto ToDto(this Notice notice) =>
        new(notice.Id.Value, notice.IssueDate, notice.Title, notice.Text, notice.SortOrder, notice.IsActive, notice.Version);

    public static CurrentNoticeDto ToCurrentDto(this Notice notice) =>
        new(notice.Id.Value, notice.IssueDate, notice.Title, notice.Text);
}
