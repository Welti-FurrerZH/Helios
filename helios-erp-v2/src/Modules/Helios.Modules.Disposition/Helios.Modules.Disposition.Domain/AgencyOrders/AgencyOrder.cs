using System.Globalization;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Disposition.Domain.AgencyOrders;

/// <summary>
/// Agentur-Bestellung: die Bestellung der Ressourcen einer Agentur für einen Tag und einen
/// Dispositionsbereich, mit Bemerkungen und den Arbeitspapieren, die der Mail beiliegen (Entwurf
/// Disposition 3.2; Altsystem <c>tblOrderTaskResourceGroup</c> mit
/// <c>tblOrderTaskResourceGroupDocument</c>).
/// </summary>
/// <remarks>
/// <para>
/// Welche Ressourcen bestellt sind, steht nicht hier: Das sind die Zuteilungen der Agentur-Ressourcen
/// auf den disponierten Etappen des Tages (Modul Auftrag); sie werden je Aufruf gelesen (R-40).
/// </para>
/// <para>
/// Statusmodell: 1 bereit → 54 gesendet oder 9 Fehler; 9 → 54 beim nächsten gelungenen Versand;
/// 54 → 54 bei erneutem Versand (neuer Vermerk). Ein gescheiterter Versand setzt immer 9 und den
/// Vermerk «Fehler: …» (R-43; das Original verschluckte dabei Fehler, F-08). Kein Rückweg auf 1,
/// keine Löschaktion (Entwurf 5.10).
/// </para>
/// <para>
/// Agentur, Tag und Bereich sind der fachliche Schlüssel und ändern sich nie: je Mandant höchstens
/// eine nicht gelöschte Bestellung (eindeutiger Teilindex; das Original prüfte ohne Bereich, F-07).
/// </para>
/// </remarks>
public sealed class AgencyOrder : AuditableEntity<AgencyOrderId>
{
    /// <summary>Höchstlänge der Bemerkungen (formatierter Text mit Auszeichnung).</summary>
    public const int RemarksMaxLength = 200_000;

    /// <summary>Höchstlänge des Versandvermerks (Vermerk oder Fehlertext).</summary>
    public const int SendNoteMaxLength = 2_000;

    /// <summary>Höchstzahl der Arbeitspapiere einer Bestellung.</summary>
    public const int MaxPapers = 500;

    /// <summary>Regelname: unbekannter Status.</summary>
    public const string UnknownStatusRule = "disposition.agency_order.unknown_status";

    /// <summary>Regelname: zu viele, unvollständige oder doppelte Arbeitspapiere.</summary>
    public const string PapersRule = "disposition.agency_order.papers";

    /// <summary>Regelname: Text zu lang.</summary>
    public const string TextTooLongRule = "disposition.agency_order.text_too_long";

    private static readonly char[] _lineBreaks = ['\r', '\n', '\t'];

    private readonly List<AgencyOrderPaper> _papers = [];

    private AgencyOrder(AgencyOrderId id, Guid agencyId, DateOnly date, Guid departmentId)
        : base(id)
    {
        AgencyId = agencyId;
        Date = date;
        DepartmentId = departmentId;
        Status = AgencyOrderRules.Ready;
        SendNote = string.Empty;
        Remarks = string.Empty;
    }

    private AgencyOrder()
    {
        SendNote = string.Empty;
        Remarks = string.Empty;
    }

    /// <summary>Die Agentur (Modul Mitarbeiter).</summary>
    public Guid AgencyId { get; private set; }

    /// <summary>Der Tag der Bestellung: «Datum von» der Etappen (Altsystem <c>dtmDateFrom</c>).</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Der Dispositionsbereich (Modul Systemverwaltung).</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Status nach <see cref="AgencyOrderRules"/>: 1 bereit, 54 gesendet, 9 Fehler.</summary>
    public int Status { get; private set; }

    /// <summary>Zeitpunkt des letzten gelungenen Versands (UTC).</summary>
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>Benutzer des letzten gelungenen Versands (Modul Systemverwaltung).</summary>
    public Guid? SentByUserId { get; private set; }

    /// <summary>Versandvermerk: «Versendet am TT.MM.JJJJ HH:MM» oder «Fehler: …»; leer, solange nie gesendet wurde.</summary>
    public string SendNote { get; private set; }

    /// <summary>«Bemerkungen» der Bestellung (formatierter Text); sie stehen auf dem Bestell-PDF.</summary>
    public string Remarks { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intOrderTaskResourceGroupID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Zähler der Änderungen am Aggregat: Er schreibt die Zeile der Bestellung auch dann, wenn sich
    /// nur ein Arbeitspapier ändert, und wechselt so die Versionsmarke.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Die Arbeitspapiere, je Etappe höchstens eines.</summary>
    public IReadOnlyList<AgencyOrderPaper> Papers => _papers;

    /// <summary>Die Bestellung ist gesendet.</summary>
    public bool IsSent => Status == AgencyOrderRules.Sent;

    /// <summary>Legt eine Bestellung im Status 1 «bereit» an.</summary>
    public static AgencyOrder Create(AgencyOrderId id, Guid agencyId, DateOnly date, Guid departmentId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Bestellung fehlt.", nameof(id));
        }

        if (agencyId == Guid.Empty)
        {
            throw new ArgumentException("Die Agentur fehlt.", nameof(agencyId));
        }

        if (departmentId == Guid.Empty)
        {
            throw new ArgumentException("Der Bereich fehlt.", nameof(departmentId));
        }

        if (date == default)
        {
            throw new ArgumentException("Der Tag der Bestellung fehlt.", nameof(date));
        }

        return new AgencyOrder(id, agencyId, date, departmentId);
    }

    /// <summary>
    /// Stellt eine Bestellung des Altsystems her (Übernahme): Status, Vermerk und Versandangaben wie
    /// im Altsystem, ohne die Übergänge des Statusmodells zu prüfen.
    /// </summary>
    /// <param name="id">Neue Id der Bestellung.</param>
    /// <param name="agencyId">Die Agentur.</param>
    /// <param name="date">Der Tag.</param>
    /// <param name="departmentId">Der Dispositionsbereich.</param>
    /// <param name="status">Status des Altsystems (1, 54 oder 9).</param>
    /// <param name="sendNote">Versandvermerk im Wortlaut.</param>
    /// <param name="sentAt">Zeitpunkt aus dem Vermerk, falls lesbar.</param>
    /// <param name="sentByUserId">Benutzer des Versands, falls bekannt.</param>
    /// <param name="remarks">Bemerkungen als formatierter Text (bereits aus RTF gewandelt).</param>
    /// <param name="papers">Die Arbeitspapiere.</param>
    /// <param name="legacyId">Schlüssel im Altsystem.</param>
    public static AgencyOrder Restore(
        AgencyOrderId id,
        Guid agencyId,
        DateOnly date,
        Guid departmentId,
        int status,
        string? sendNote,
        DateTimeOffset? sentAt,
        Guid? sentByUserId,
        string? remarks,
        IEnumerable<AgencyOrderPaperData> papers,
        int legacyId)
    {
        var order = Create(id, agencyId, date, departmentId);
        order.LegacyId = legacyId;
        order.ApplyLegacy(status, sendNote, sentAt, sentByUserId, remarks, papers);
        order.Revision = 0;
        return order;
    }

    /// <summary>Führt eine übernommene, seither unberührte Bestellung aus dem Altsystem nach.</summary>
    public void ApplyLegacy(
        int status,
        string? sendNote,
        DateTimeOffset? sentAt,
        Guid? sentByUserId,
        string? remarks,
        IEnumerable<AgencyOrderPaperData> papers)
    {
        if (!AgencyOrderRules.IsKnown(status))
        {
            throw new BusinessRuleViolationException(
                UnknownStatusRule,
                string.Create(CultureInfo.InvariantCulture, $"Den Status {status} gibt es für eine Agentur-Bestellung nicht."));
        }

        var note = Note(sendNote);
        var text = Text(remarks);
        var at = sentAt?.ToUniversalTime();
        var user = sentByUserId is { } userId && userId != Guid.Empty ? sentByUserId : null;
        var changed = Status != status
            || !string.Equals(SendNote, note, StringComparison.Ordinal)
            || SentAt != at
            || SentByUserId != user
            || !string.Equals(Remarks, text, StringComparison.Ordinal);
        Status = status;
        SendNote = note;
        SentAt = at;
        SentByUserId = user;
        Remarks = text;
        if (ReplacePapers(papers, keepLegacyIds: false) || changed)
        {
            Revision++;
        }
    }

    /// <summary>Setzt die Bemerkungen (formatierter Text; er wird geprüft und bereinigt).</summary>
    public void ChangeRemarks(string? remarks)
    {
        var text = Text(remarks);
        if (string.Equals(Remarks, text, StringComparison.Ordinal))
        {
            return;
        }

        Remarks = text;
        Revision++;
    }

    /// <summary>
    /// Setzt die Arbeitspapiere: je Etappe eines; Papiere, deren Etappe nicht mehr vorkommt, entfallen.
    /// Bestehende Papiere behalten ihre Identität und ihren Schlüssel des Altsystems.
    /// </summary>
    public void SetPapers(IEnumerable<AgencyOrderPaperData> papers)
    {
        if (ReplacePapers(papers, keepLegacyIds: true))
        {
            Revision++;
        }
    }

    /// <summary>
    /// Vermerkt einen gelungenen Versand: Status 54 und «Versendet am TT.MM.JJJJ HH:MM» (R-43).
    /// </summary>
    /// <param name="at">Zeitpunkt in Schweizer Ortszeit (der Vermerk nennt Datum und Uhrzeit dieses Werts).</param>
    /// <param name="userId">Der Benutzer, der gesendet hat.</param>
    public void MarkSent(DateTimeOffset at, Guid? userId)
    {
        Status = AgencyOrderRules.NextStatus(Status, sendSucceeded: true);
        SentAt = at.ToUniversalTime();
        SentByUserId = userId is { } id && id != Guid.Empty ? userId : null;
        SendNote = SentNote(at);
        Revision++;
    }

    /// <summary>
    /// Vermerkt einen gescheiterten Versand: Status 9 und «Fehler: …» (R-43). Zeitpunkt und Benutzer
    /// des letzten gelungenen Versands bleiben stehen.
    /// </summary>
    /// <param name="text">Die Meldung; sie wird einzeilig und auf die Höchstlänge gekürzt.</param>
    public void MarkFailed(string? text)
    {
        Status = AgencyOrderRules.NextStatus(Status, sendSucceeded: false);
        SendNote = FailureNote(text);
        Revision++;
    }

    /// <summary>Vermerk eines gelungenen Versands.</summary>
    public static string SentNote(DateTimeOffset at) => AgencyOrderRules.SentNote(at.DateTime);

    /// <summary>Vermerk eines gescheiterten Versands: einzeilig, höchstens <see cref="SendNoteMaxLength"/> Zeichen.</summary>
    public static string FailureNote(string? text)
    {
        var message = string.Join(' ', (text ?? string.Empty).Split(_lineBreaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var note = AgencyOrderRules.FailedNote(message.Length == 0 ? "Der Versand ist gescheitert." : message);
        return note.Length <= SendNoteMaxLength ? note : note[..SendNoteMaxLength].TrimEnd();
    }

    private static string Note(string? sendNote)
    {
        var note = (sendNote ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        if (note.Length > SendNoteMaxLength)
        {
            throw new BusinessRuleViolationException(
                TextTooLongRule,
                string.Create(CultureInfo.InvariantCulture, $"Der Versandvermerk ist länger als {SendNoteMaxLength} Zeichen."));
        }

        return note;
    }

    private static string Text(string? remarks)
    {
        var text = RichText.IsEmpty(remarks) ? string.Empty : RichText.Sanitize(remarks);
        if (text.Length > RemarksMaxLength)
        {
            throw new BusinessRuleViolationException(
                TextTooLongRule,
                string.Create(CultureInfo.InvariantCulture, $"Die Bemerkungen sind länger als {RemarksMaxLength} Zeichen."));
        }

        return text;
    }

    private bool ReplacePapers(IEnumerable<AgencyOrderPaperData> papers, bool keepLegacyIds)
    {
        ArgumentNullException.ThrowIfNull(papers);
        var wanted = papers.ToList();
        if (wanted.Count > MaxPapers)
        {
            throw new BusinessRuleViolationException(
                PapersRule,
                string.Create(CultureInfo.InvariantCulture, $"Eine Bestellung trägt höchstens {MaxPapers} Arbeitspapiere."));
        }

        if (wanted.Any(paper => paper.TaskId == Guid.Empty || paper.OrderId == Guid.Empty))
        {
            throw new BusinessRuleViolationException(PapersRule, "Ein Arbeitspapier braucht Auftrag und Etappe.");
        }

        if (wanted.Select(paper => paper.TaskId).Distinct().Count() != wanted.Count)
        {
            throw new BusinessRuleViolationException(PapersRule, "Je Etappe gibt es höchstens ein Arbeitspapier.");
        }

        var changed = false;
        var keep = wanted.Select(paper => paper.TaskId).ToHashSet();
        if (_papers.RemoveAll(paper => !keep.Contains(paper.TaskId)) > 0)
        {
            changed = true;
        }

        foreach (var data in wanted)
        {
            var label = Label(data.Label);
            var existing = _papers.FirstOrDefault(paper => paper.TaskId == data.TaskId);
            if (existing is null)
            {
                _papers.Add(new AgencyOrderPaper(AgencyOrderPaperId.New(), data.OrderId, data.TaskId, label, data.IsIncluded, data.LegacyId));
                changed = true;
            }
            else if (!keepLegacyIds && existing.LegacyId != data.LegacyId)
            {
                // Übernahme: Die Zeile des Altsystems hat gewechselt; das Papier entsteht neu mit ihrem Schlüssel.
                _papers.Remove(existing);
                _papers.Add(new AgencyOrderPaper(AgencyOrderPaperId.New(), data.OrderId, data.TaskId, label, data.IsIncluded, data.LegacyId));
                changed = true;
            }
            else if (existing.Apply(data.OrderId, label, data.IsIncluded))
            {
                changed = true;
            }
        }

        return changed;
    }

    private static string Label(string? label)
    {
        var text = (label ?? string.Empty).Trim();
        return text.Length <= AgencyOrderPaper.LabelMaxLength ? text : text[..AgencyOrderPaper.LabelMaxLength].TrimEnd();
    }
}
