using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Series;

/// <summary>Zustand eines Laufs der Serienfakturierung (Entwurf 3.4).</summary>
public enum InvoiceSeriesRunState
{
    /// <summary>Offen: Rechnungen werden vorgeschlagen, gespeichert und abgeschlossen.</summary>
    Open = 0,

    /// <summary>Abgeschlossen: keine Rechnung des Laufs ist mehr Entwurf.</summary>
    Finalized = 1,
}

/// <summary>Zustand der Zeile eines Auftrags in einem Lauf (Entwurf 3.4, R-84).</summary>
public enum InvoiceSeriesItemState
{
    /// <summary>Vorgeschlagen, nicht gespeichert.</summary>
    Proposed = 0,

    /// <summary>Als Entwurf gespeichert.</summary>
    Saved = 1,

    /// <summary>Rechnung abgeschlossen.</summary>
    Finalized = 2,

    /// <summary>Speichern oder Abschliessen gescheitert; der Grund steht in der Meldung.</summary>
    Failed = 3,
}

/// <summary>
/// Lauf der Serienfakturierung (Tabelle <c>invoice.invoice_series_runs</c>; Entwurf 3.4, R-84 bis
/// R-86). Das Original kennt keinen Lauf: «Serie» waren dort alle Rechnungen eines Dossiers mit
/// <c>IsInvoiceSeries = 1</c>, ein Status galt für alle und Fehler blieben stumm (F-05, F-26). Der
/// Lauf führt je Auftrag eine Zeile mit Zustand und Meldung und ist wiederholbar.
/// </summary>
public sealed class InvoiceSeriesRun : AuditableEntity<InvoiceSeriesRunId>
{
    private readonly List<InvoiceSeriesRunItem> _items = [];

    private InvoiceSeriesRun(InvoiceSeriesRunId id)
        : base(id)
    {
    }

    private InvoiceSeriesRun()
    {
    }

    public Guid DossierId { get; private set; }

    public DateOnly PeriodEndDate { get; private set; }

    public Guid VatCodeId { get; private set; }

    public Guid ResponsibleUserId { get; private set; }

    public InvoiceSeriesRunState State { get; private set; }

    public DateTimeOffset? FinalizedAt { get; private set; }

    /// <summary>Schlüssel im Altsystem; heute unbenutzt (das Original kennt keinen Lauf).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Zeilen).</summary>
    public int Revision { get; private set; }

    /// <summary>Je Auftrag eine Zeile (immer mitgeladen).</summary>
    public IReadOnlyCollection<InvoiceSeriesRunItem> Items => _items.AsReadOnly();

    /// <summary>Legt einen offenen Lauf an (R-80).</summary>
    public static InvoiceSeriesRun Create(InvoiceSeriesRunId id, Guid dossierId, DateOnly periodEndDate, Guid vatCodeId, Guid responsibleUserId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Der Lauf braucht eine Id.", nameof(id));
        }

        var run = new InvoiceSeriesRun(id)
        {
            DossierId = InvoiceValues.RequiredId(dossierId, InvoiceRules.RequiredPrefix + "dossier", "Das Dossier"),
            PeriodEndDate = periodEndDate != default
                ? periodEndDate
                : throw InvoiceRules.Violation(InvoiceRules.RequiredPrefix + "period_end_date", "Das Periodenende ist ein Pflichtfeld."),
            State = InvoiceSeriesRunState.Open,
        };
        run.ChangeDefaults(vatCodeId, responsibleUserId);
        run.Revision = 0;
        return run;
    }

    /// <summary>Ändert MwSt.-Code und Sachbearbeiter eines offenen Laufs.</summary>
    public void ChangeDefaults(Guid vatCodeId, Guid responsibleUserId)
    {
        EnsureOpen();
        VatCodeId = InvoiceValues.RequiredId(vatCodeId, InvoiceRules.RequiredPrefix + "vat_code", "Die MwSt.");
        ResponsibleUserId = InvoiceValues.RequiredId(responsibleUserId, InvoiceRules.RequiredPrefix + "responsible_user", "Der Sachbearbeiter");
        Revision++;
    }

    /// <summary>
    /// Setzt die Zeile eines Auftrags (R-84): je Lauf und Auftrag genau eine. Eine bestehende Zeile
    /// wird überschrieben; eine bereits gesetzte Rechnung bleibt, wenn <paramref name="invoiceId"/> leer ist.
    /// </summary>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="invoiceId">Die Rechnung des Auftrags in diesem Lauf, sobald sie gespeichert ist.</param>
    /// <param name="state">Zustand.</param>
    /// <param name="message">Meldung (Grund eines Fehlers), höchstens 500 Zeichen.</param>
    public void SetItem(Guid orderId, Guid? invoiceId, InvoiceSeriesItemState state, string message)
    {
        EnsureOpen();
        InvoiceValues.RequiredId(orderId, InvoiceRules.RequiredPrefix + "order", "Der Auftrag");

        var item = _items.Find(existing => existing.OrderId == orderId);
        if (item is null)
        {
            _items.Add(InvoiceSeriesRunItem.Create(Id, orderId, invoiceId, state, message));
        }
        else
        {
            item.Set(invoiceId, state, message);
        }

        Revision++;
    }

    /// <summary>
    /// Führt den Zustand nach (R-85): Gespeicherte Zeilen, deren Rechnung kein Entwurf mehr ist, gelten
    /// als abgeschlossen. Der Lauf ist <see cref="InvoiceSeriesRunState.Finalized"/>, wenn er
    /// mindestens eine Rechnung trägt und keine seiner Rechnungen mehr Entwurf ist.
    /// </summary>
    /// <param name="draftInvoiceIds">Die Rechnungen des Laufs, die noch Entwurf (Status 35) sind.</param>
    /// <param name="at">Zeitpunkt für <see cref="FinalizedAt"/>.</param>
    public void RefreshState(IReadOnlyCollection<Guid> draftInvoiceIds, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(draftInvoiceIds);
        if (State == InvoiceSeriesRunState.Finalized)
        {
            return;
        }

        var changed = false;
        foreach (var item in _items)
        {
            if (item.InvoiceId is { } invoiceId
                && item.State == InvoiceSeriesItemState.Saved
                && !draftInvoiceIds.Contains(invoiceId))
            {
                item.Set(invoiceId, InvoiceSeriesItemState.Finalized, string.Empty);
                changed = true;
            }
        }

        var invoiceIds = _items.Where(item => item.InvoiceId is not null).Select(item => item.InvoiceId!.Value).ToList();
        if (invoiceIds.Count > 0 && !invoiceIds.Exists(draftInvoiceIds.Contains))
        {
            State = InvoiceSeriesRunState.Finalized;
            FinalizedAt = at?.ToUniversalTime();
            changed = true;
        }

        if (changed)
        {
            Revision++;
        }
    }

    private void EnsureOpen()
    {
        if (State == InvoiceSeriesRunState.Finalized)
        {
            throw InvoiceRules.Violation(InvoiceRules.SeriesRunFinalized, "Der Lauf der Serienfakturierung ist abgeschlossen und kann nicht mehr geändert werden.");
        }
    }
}

/// <summary>
/// Zeile eines Auftrags in einem Lauf (Tabelle <c>invoice.invoice_series_run_items</c>; Entwurf 3.4):
/// eindeutig je Lauf und Auftrag.
/// </summary>
public sealed class InvoiceSeriesRunItem : AuditableEntity<InvoiceSeriesRunItemId>
{
    private InvoiceSeriesRunItem(InvoiceSeriesRunItemId id)
        : base(id)
    {
    }

    private InvoiceSeriesRunItem()
    {
    }

    public InvoiceSeriesRunId RunId { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid? InvoiceId { get; private set; }

    public InvoiceSeriesItemState State { get; private set; }

    public string Message { get; private set; } = string.Empty;

    internal static InvoiceSeriesRunItem Create(InvoiceSeriesRunId runId, Guid orderId, Guid? invoiceId, InvoiceSeriesItemState state, string? message)
    {
        var item = new InvoiceSeriesRunItem(InvoiceSeriesRunItemId.New()) { RunId = runId, OrderId = orderId };
        item.Set(invoiceId, state, message);
        return item;
    }

    internal void Set(Guid? invoiceId, InvoiceSeriesItemState state, string? message)
    {
        InvoiceId = InvoiceValues.OptionalId(invoiceId) ?? InvoiceId;
        State = state;
        Message = InvoiceValues.Truncate((message ?? string.Empty).Trim(), InvoiceValues.SeriesMessageMaxLength);
    }
}
