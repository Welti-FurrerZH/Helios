using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Disposition.Domain.AgencyOrders;

/// <summary>
/// Ein Arbeitspapier einer Agentur-Bestellung: die Etappe, deren Auftragsschein und Lieferschein
/// der Mail beiliegen, wenn das Kästchen «mitsenden» gesetzt ist (Altsystem: eine Zeile in
/// <c>tblOrderTaskResourceGroupDocument</c>). Auftrag und Etappe gehören dem Modul Auftrag und
/// stehen hier nur als Id.
/// </summary>
public sealed class AgencyOrderPaper : Entity<AgencyOrderPaperId>
{
    /// <summary>Höchstlänge der Beschriftung «Nr.-A-Etappe».</summary>
    public const int LabelMaxLength = 50;

    internal AgencyOrderPaper(AgencyOrderPaperId id, Guid orderId, Guid taskId, string label, bool isIncluded, int? legacyId)
        : base(id)
    {
        OrderId = orderId;
        TaskId = taskId;
        Label = label;
        IsIncluded = isIncluded;
        LegacyId = legacyId;
    }

    private AgencyOrderPaper()
    {
        Label = string.Empty;
    }

    /// <summary>Der Auftrag (Modul Auftrag).</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Die Etappe (Modul Auftrag); je Bestellung höchstens ein Papier je Etappe.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Beschriftung im Stand der letzten Speicherung, z. B. «300-00012-A1» (Altsystem <c>strOrderNo</c>).</summary>
    public string Label { get; private set; }

    /// <summary>«mitsenden»: Auftragsschein und Lieferschein der Etappe liegen der Mail bei.</summary>
    public bool IsIncluded { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intOrderTaskResourceGroupDocumentID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Führt Beschriftung und Kästchen nach; <c>true</c>, wenn sich etwas geändert hat.</summary>
    internal bool Apply(Guid orderId, string label, bool isIncluded)
    {
        if (OrderId == orderId && string.Equals(Label, label, StringComparison.Ordinal) && IsIncluded == isIncluded)
        {
            return false;
        }

        OrderId = orderId;
        Label = label;
        IsIncluded = isIncluded;
        return true;
    }
}

/// <summary>Angaben eines Arbeitspapiers beim Speichern der Bestellung.</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Label">Beschriftung «Nr.-A-Etappe».</param>
/// <param name="IsIncluded">«mitsenden».</param>
/// <param name="LegacyId">Schlüssel im Altsystem; nur bei der Übernahme.</param>
public sealed record AgencyOrderPaperData(Guid OrderId, Guid TaskId, string Label, bool IsIncluded, int? LegacyId = null);
