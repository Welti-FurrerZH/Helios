using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Devices;

/// <summary>
/// Scanliste einer Funktion der Scanner-App (Tabelle <c>wms_scan_drafts</c>; Entwurf «Scanner-App» 3.2, WR-S20 bis
/// WR-S28). Ersetzt die Listen im Speicher des Geräts und die Zwischenstände <c>xst_trtWMSOrderTask</c> und
/// <c>xst_trtWMSOrderTaskMoveIn</c>. Eine offene Liste je Benutzer und freier Funktion, je Etappe und Richtung bei
/// Aufträgen (eindeutige Indizes). Gelöscht wird hart: Die Liste ist Arbeitsstand, der Beleg ist die Buchung von Teil 1.
/// </summary>
/// <remarks>
/// Jede Änderung zählt <see cref="Revision"/> hoch. So gilt die Kopfzeile auch dann als geändert, wenn nur Zeilen
/// dazukommen oder wegfallen: Die Versionsmarke (<c>xmin</c>) erkennt zwei gleichzeitige Anfragen auf dieselbe Liste,
/// und «geändert am» stimmt für die Anzeige «Offene Liste vom …».
/// </remarks>
public sealed class ScanDraft : AggregateRoot<ScanDraftId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private readonly List<ScanDraftLine> _lines = [];

    private ScanDraft(ScanDraftId id, Guid userId, ScanFunction function)
        : base(id)
    {
        UserId = userId;
        Function = function;
        TargetCode = string.Empty;
        CreatedBy = string.Empty;
    }

    private ScanDraft()
    {
        TargetCode = string.Empty;
        CreatedBy = string.Empty;
    }

    public Guid TenantId { get; private set; }

    /// <summary>Benutzer der Sitzung (heute <c>intAbacusID</c>).</summary>
    public Guid UserId { get; private set; }

    public ScanFunction Function { get; private set; }

    /// <summary>Helios-Auftrag (nur Funktionen 6 und 7).</summary>
    public Guid? OrderId { get; private set; }

    /// <summary>Etappe (nur Funktionen 6 und 7).</summary>
    public Guid? TaskId { get; private set; }

    /// <summary>Gewählter Lagerkunde («Hinzufügen»).</summary>
    public Guid? ClientId { get; private set; }

    /// <summary>Gewählter Kundenartikel («Hinzufügen»).</summary>
    public Guid? ItemId { get; private set; }

    /// <summary>Zuletzt gescanntes Fach (WR-S25); bei «Auftrag Einlagern» nur bis zum Zwischenspeichern (WR-S37).</summary>
    public Guid? TargetLocationId { get; private set; }

    /// <summary>Platzcode des zuletzt gescannten Fachs.</summary>
    public string TargetCode { get; private set; }

    /// <summary>Zeilen in der Reihenfolge der Scans.</summary>
    public IReadOnlyList<ScanDraftLine> Lines => _lines.AsReadOnly();

    /// <summary>Anzahl Zeilen (gespeichert, damit Übersichten die Zeilen nicht laden müssen).</summary>
    public int LineCount { get; private set; }

    /// <summary>Zähler der Änderungen (siehe Bemerkung der Klasse).</summary>
    public int Revision { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Zuletzt geändert (für «Offene Liste vom …»).</summary>
    public DateTimeOffset UpdatedAt => ModifiedAt ?? CreatedAt;

    /// <summary>Die Liste gehört zu einer Etappe (Funktionen 6 und 7).</summary>
    public bool IsTaskDraft => TaskId is not null;

    /// <summary>Zeilen ohne Fach und Nummer des Zwischenspeicherns (WR-S37).</summary>
    public int UncommittedCount => _lines.Count(line => line.BatchNumber is null);

    /// <summary>Funktionen ohne Auftrag (1 bis 5).</summary>
    public static bool IsFreeFunction(ScanFunction function) =>
        function is ScanFunction.AddSerials or ScanFunction.StoreIn or ScanFunction.Dispose
            or ScanFunction.TransferOut or ScanFunction.TransferIn;

    /// <summary>Funktionen auf Auftrag (6 und 7).</summary>
    public static bool IsTaskFunction(ScanFunction function) =>
        function is ScanFunction.OrderIssue or ScanFunction.OrderReceipt;

    /// <summary>Neue Liste einer freien Funktion (1 bis 5).</summary>
    public static ScanDraft OpenFree(ScanDraftId id, Guid userId, ScanFunction function)
    {
        RequireIdentity(id, userId);
        if (!IsFreeFunction(function))
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.FunctionInvalid, "Ohne Auftrag gibt es nur die Funktionen Hinzufügen, Einlagern, Entsorgen und Umlagern.");
        }

        return new ScanDraft(id, userId, function);
    }

    /// <summary>Neue Liste einer angenommenen Etappe (6 und 7; WR-S31).</summary>
    public static ScanDraft OpenForTask(ScanDraftId id, Guid userId, ScanFunction function, Guid orderId, Guid taskId)
    {
        RequireIdentity(id, userId);
        if (!IsTaskFunction(function))
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.FunctionInvalid, "Auf Auftrag gibt es nur die Funktionen Auftrag Auslagern und Auftrag Einlagern.");
        }

        if (orderId == Guid.Empty || taskId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.FunctionInvalid, "Auftrag und Etappe fehlen.");
        }

        return new ScanDraft(id, userId, function) { OrderId = orderId, TaskId = taskId };
    }

    /// <summary>
    /// WR-S40: Lagerkunde und Artikel in «Hinzufügen» wählen; ein Wechsel leert die Liste. Dieselbe Wahl noch einmal
    /// ändert nichts (auch nicht die Liste, etwa bei der Wiederholung eines Scans der Artikelnummer).
    /// </summary>
    /// <returns><c>true</c>, wenn sich die Wahl geändert hat.</returns>
    public bool SelectItem(Guid clientId, Guid itemId)
    {
        if (Function != ScanFunction.AddSerials)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.FunctionInvalid, "Einen Artikel wählt man nur in «Hinzufügen».");
        }

        if (clientId == Guid.Empty || itemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.ItemRequired, "Bitte Lagerkunde und Artikel wählen.");
        }

        if (ClientId == clientId && ItemId == itemId)
        {
            return false;
        }

        ClientId = clientId;
        ItemId = itemId;
        _lines.Clear();
        Touch();
        return true;
    }

    /// <summary>
    /// WR-S40: nur den Lagerkunden in «Hinzufügen» wählen («Mandant», <c>AddViewModel.cs:383-398</c>); danach erkennt
    /// ein Scan der Artikelnummer den Artikel dieses Lagerkunden (<c>AddViewModel.cs:328-341</c>). Ein gewählter
    /// Artikel und die Seriennummern fallen weg, wie heute beim Wechsel von Mandant oder Gruppe (<c>itemList = null</c>).
    /// Derselbe Lagerkunde ohne Artikel noch einmal ändert nichts.
    /// </summary>
    /// <returns><c>true</c>, wenn sich die Wahl geändert hat.</returns>
    public bool SelectClient(Guid clientId)
    {
        if (Function != ScanFunction.AddSerials)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.FunctionInvalid, "Einen Lagerkunden wählt man nur in «Hinzufügen».");
        }

        if (clientId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.ItemRequired, "Bitte einen Lagerkunden wählen.");
        }

        if (ClientId == clientId && ItemId is null && _lines.Count == 0)
        {
            return false;
        }

        ClientId = clientId;
        ItemId = null;
        _lines.Clear();
        Touch();
        return true;
    }

    /// <summary>WR-S23: Der Scan mit dieser Kennung steht schon in der Liste.</summary>
    public bool HasScan(Guid scanId) => _lines.Exists(line => line.ScanId == scanId);

    /// <summary>WR-S21: Die Seriennummer steht schon in der Liste (ohne Gross- und Kleinschreibung).</summary>
    public bool HasSerial(string code) =>
        !string.IsNullOrEmpty(code) && _lines.Exists(line => line.IsSerial && string.Equals(line.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Die Zeile mit dieser Kennung des Scans.</summary>
    public ScanDraftLine? FindScan(Guid scanId) => _lines.Find(line => line.ScanId == scanId);

    /// <summary>Die erste Zeile mit diesem Code (ohne Gross- und Kleinschreibung), z. B. ein schon gescannter Mengen-Code.</summary>
    public ScanDraftLine? FindCode(string code) =>
        string.IsNullOrEmpty(code) ? null : _lines.Find(line => string.Equals(line.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Die Zeile eines Mengen-Codes aus diesem Quellfach (Fachwahl am Gerät, W6b): gleicher Code, gleiche Quelle; eine
    /// Zeile ohne Quelle gilt für jedes Fach (sie stammt aus der Zeit vor der Wahl oder aus einer Funktion ohne Quelle).
    /// </summary>
    public ScanDraftLine? FindQuantityCode(string code, Guid? sourceLocationId) =>
        string.IsNullOrEmpty(code)
            ? null
            : _lines.Find(line => !line.IsSerial
                && string.Equals(line.Code, code, StringComparison.OrdinalIgnoreCase)
                && (sourceLocationId is null || line.SourceLocationId is null || line.SourceLocationId == sourceLocationId));

    /// <summary>Die Zeile mit dieser Id.</summary>
    public ScanDraftLine? FindLine(Guid lineId) => _lines.Find(line => line.Id == lineId);

    /// <summary>Die Zeilen eines Artikels.</summary>
    public IReadOnlyList<ScanDraftLine> LinesOf(Guid itemId) => [.. _lines.Where(line => line.ItemId == itemId)];

    /// <summary>Summe der Mengen eines Artikels (Ist, WR-S32).</summary>
    public decimal ScannedQuantity(Guid itemId) => _lines.Where(line => line.ItemId == itemId).Sum(line => line.Quantity);

    /// <summary>
    /// Nimmt einen Scan auf (WR-S21, WR-S22, WR-S28). Seriennummern haben die Menge 1 und stehen höchstens einmal in der
    /// Liste (auch nicht unter anderer Id derselben Seriennummer); Mengenartikel 1 bis 9'999; in «Hinzufügen» nur zum
    /// gewählten Artikel. Ein Mengenartikel kann sein Quellfach tragen (Fachwahl am Gerät, W6b); eine Seriennummer
    /// trägt ihr Fach selbst.
    /// </summary>
    public ScanDraftLine AddLine(
        Guid scanId,
        string code,
        Guid? serialId,
        Guid itemId,
        bool isSerial,
        decimal quantity,
        bool isForeign,
        bool overbookingConfirmed,
        DateTimeOffset at,
        int maxLines,
        Guid? sourceLocationId = null,
        string? sourceCode = null)
    {
        if (scanId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.CodeInvalid, "Der Scan hat keine Kennung.");
        }

        if (string.IsNullOrWhiteSpace(code) || code.Length > DraftLimits.CodeMaxLength)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.CodeInvalid, $"Der Code ist leer oder länger als {DraftLimits.CodeMaxLength} Zeichen.");
        }

        if (itemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.CodeInvalid, "Die Zeile hat keinen Artikel.");
        }

        if (HasScan(scanId))
        {
            throw new BusinessRuleViolationException(ScanRuleNames.ScanRepeated, "Dieser Scan ist schon aufgenommen.");
        }

        if (Function == ScanFunction.AddSerials && ItemId != itemId)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.ItemRequired, "Bitte zuerst Lagerkunde und Artikel wählen.");
        }

        if (isSerial)
        {
            if (quantity != 1m)
            {
                throw new BusinessRuleViolationException(ScanRuleNames.SerialQuantityFixed, "Eine Seriennummer hat immer die Menge 1.");
            }

            if (HasSerial(code) || (serialId is { } id && _lines.Exists(line => line.IsSerial && line.SerialId == id)))
            {
                throw new BusinessRuleViolationException(ScanRuleNames.SerialDuplicate, $"Seriennummer {code} bereits erfasst.");
            }
        }
        else
        {
            RequireQuantity(quantity);
        }

        var source = sourceLocationId is null ? string.Empty : RequireSource(isSerial, sourceLocationId.Value, sourceCode);
        var limit = Math.Clamp(maxLines, 1, DraftLimits.MaxLines);
        if (_lines.Count >= limit)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.DraftFull, $"Die Liste hat schon {limit} Zeilen. Bitte zuerst abschliessen.");
        }

        var number = _lines.Count == 0 ? 1 : _lines.Max(line => line.LineNumber) + 1;
        var line = new ScanDraftLine(
            Guid.CreateVersion7(), Id, number, scanId, code, serialId, itemId, isSerial, quantity, isForeign, overbookingConfirmed, at);
        if (sourceLocationId is { } sourceId)
        {
            line.ChangeSource(sourceId, source);
        }

        line.SetTenant(TenantId);
        _lines.Add(line);
        Touch();
        return line;
    }

    /// <summary>
    /// Quellfach einer Zeile ohne Quelle nachtragen (Fachwahl am Gerät, W6b): Eine Zeile aus der Zeit vor der Wahl
    /// erhält beim nächsten Scan desselben Codes das gewählte Fach. Eine Zeile mit anderer Quelle bleibt, wie sie ist.
    /// </summary>
    public void AssignSource(Guid lineId, Guid sourceLocationId, string? sourceCode)
    {
        var line = RequireLine(lineId);
        var code = RequireSource(line.IsSerial, sourceLocationId, sourceCode);
        if (line.SourceLocationId is not null)
        {
            if (line.SourceLocationId != sourceLocationId)
            {
                throw new BusinessRuleViolationException(ScanRuleNames.CodeInvalid, "Die Zeile hat schon ein anderes Quellfach.");
            }

            return;
        }

        line.ChangeSource(sourceLocationId, code);
        Touch();
    }

    /// <summary>WR-S22: neue Menge eines Mengenartikels (ganze Zahl 1 bis 9'999).</summary>
    public void SetQuantity(Guid lineId, decimal quantity)
    {
        var line = RequireLine(lineId);
        if (line.IsSerial)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.SerialQuantityFixed, "Eine Seriennummer hat immer die Menge 1.");
        }

        RequireQuantity(quantity);
        if (line.Quantity == quantity)
        {
            return;
        }

        line.ChangeQuantity(quantity);
        Touch();
    }

    /// <summary>Wie <see cref="SetQuantity"/>, zusätzlich mit der Bestätigung «Überbuchen» (WR-S33).</summary>
    public void SetQuantity(Guid lineId, decimal quantity, bool overbookingConfirmed)
    {
        SetQuantity(lineId, quantity);
        var line = RequireLine(lineId);
        if (overbookingConfirmed && !line.OverbookingConfirmed)
        {
            line.ConfirmOverbooking();
            Touch();
        }
    }

    /// <summary>WR-S26: eine Zeile löschen.</summary>
    public void RemoveLine(Guid lineId)
    {
        var line = RequireLine(lineId);
        _lines.Remove(line);
        Touch();
    }

    /// <summary>WR-S26: alle Zeilen eines Artikels löschen (ohne Zeilen: nichts).</summary>
    /// <returns>Anzahl gelöschter Zeilen.</returns>
    public int RemoveItem(Guid itemId)
    {
        var removed = _lines.RemoveAll(line => line.ItemId == itemId);
        if (removed > 0)
        {
            Touch();
        }

        return removed;
    }

    /// <summary>WR-S25: das zuletzt gescannte Fach gilt für die ganze Liste.</summary>
    public void SetTarget(Guid locationId, string code)
    {
        if (locationId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.TargetRequired, "Lagerplatz unbekannt.");
        }

        var text = (code ?? string.Empty).Trim();
        if (text.Length > DraftLimits.TargetCodeMaxLength)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.CodeInvalid, $"Der Platzcode ist länger als {DraftLimits.TargetCodeMaxLength} Zeichen.");
        }

        if (TargetLocationId == locationId && TargetCode == text)
        {
            return;
        }

        TargetLocationId = locationId;
        TargetCode = text;
        Touch();
    }

    /// <summary>
    /// WR-S37 «Zwischenspeichern» (nur «Auftrag Einlagern»): Die offenen Zeilen erhalten das gescannte Fach und die
    /// nächste Nummer. Verlangt mindestens eine offene Zeile und ein Fach. Danach ist kein Fach mehr gewählt
    /// (<c>OrderMoveInViewModel.cs:128</c> <c>warehousePath = ""</c>): Der nächste Teil braucht einen neuen Platz-Scan,
    /// sonst landete er unbemerkt im Fach des vorigen.
    /// </summary>
    /// <returns>Anzahl zugeordneter Zeilen.</returns>
    public int CommitBatch()
    {
        if (Function != ScanFunction.OrderReceipt)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.FunctionInvalid, "Zwischenspeichern gibt es nur bei «Auftrag Einlagern».");
        }

        var open = _lines.Where(line => line.BatchNumber is null).ToList();
        if (open.Count == 0)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.NoOpenLines, "Es gibt keine offenen Zeilen zum Zwischenspeichern.");
        }

        if (TargetLocationId is not { } target)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.TargetRequired, "Bitte zuerst einen Lagerplatz scannen.");
        }

        var batch = (_lines.Max(line => line.BatchNumber) ?? 0) + 1;
        foreach (var line in open)
        {
            line.Commit(target, TargetCode, batch);
        }

        TargetLocationId = null;
        TargetCode = string.Empty;
        Touch();
        return open.Count;
    }

    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    public void SetTenant(Guid tenantId)
    {
        TenantId = tenantId;
        foreach (var line in _lines)
        {
            line.SetTenant(tenantId);
        }
    }

    private static void RequireIdentity(ScanDraftId id, Guid userId)
    {
        if (id.IsEmpty || userId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.FunctionInvalid, "Liste und Benutzer brauchen eine Id.");
        }
    }

    private static void RequireQuantity(decimal quantity)
    {
        if (!DraftLimits.IsValidQuantity(quantity))
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.QuantityInvalid,
                $"Die Menge muss eine ganze Zahl von {DraftLimits.MinQuantity:0} bis {DraftLimits.MaxQuantity:0} sein.");
        }
    }

    private static string RequireSource(bool isSerial, Guid sourceLocationId, string? sourceCode)
    {
        if (isSerial)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.CodeInvalid, "Eine Seriennummer trägt ihr Fach selbst.");
        }

        if (sourceLocationId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.CodeInvalid, "Das Quellfach hat keine Id.");
        }

        return ShortSourceCode(sourceCode);
    }

    /// <summary>
    /// Anzeige des Quellfachs, höchstens <see cref="DraftLimits.TargetCodeMaxLength"/> Zeichen: Ein Fach ohne
    /// vollständigen Platzcode zeigt seinen Pfad (Namen bis 200 Zeichen, mit «/» verbunden); ein längerer Pfad wird vorne
    /// gekürzt («…» und das Ende mit dem Fach), nie abgewiesen. Die Quelle selbst ist die Id.
    /// </summary>
    private static string ShortSourceCode(string? sourceCode)
    {
        var text = (sourceCode ?? string.Empty).Trim();
        if (text.Length <= DraftLimits.TargetCodeMaxLength)
        {
            return text;
        }

        var tail = text[^(DraftLimits.TargetCodeMaxLength - 1)..];
        if (char.IsLowSurrogate(tail[0]))
        {
            tail = tail[1..];
        }

        return "\x2026" + tail.TrimStart();
    }

    private ScanDraftLine RequireLine(Guid lineId) =>
        FindLine(lineId) ?? throw new BusinessRuleViolationException(ScanRuleNames.LineNotFound, "Die Zeile ist nicht in der Liste.");

    private void Touch()
    {
        LineCount = _lines.Count;
        Revision = unchecked(Revision + 1);
    }
}

/// <summary>Zeile einer Scanliste (Tabelle <c>wms_scan_draft_lines</c>; 3.2).</summary>
public sealed class ScanDraftLine : Entity<Guid>, ITenantScoped, ITenantStamp
{
    internal ScanDraftLine(
        Guid id,
        ScanDraftId draftId,
        int lineNumber,
        Guid scanId,
        string code,
        Guid? serialId,
        Guid itemId,
        bool isSerial,
        decimal quantity,
        bool isForeign,
        bool overbookingConfirmed,
        DateTimeOffset scannedAt)
        : base(id)
    {
        DraftId = draftId;
        LineNumber = lineNumber;
        ScanId = scanId;
        Code = code;
        SerialId = serialId;
        ItemId = itemId;
        IsSerial = isSerial;
        Quantity = quantity;
        IsForeign = isForeign;
        OverbookingConfirmed = overbookingConfirmed;
        TargetCode = string.Empty;
        SourceCode = string.Empty;
        ScannedAt = scannedAt;
    }

    private ScanDraftLine()
    {
        Code = string.Empty;
        TargetCode = string.Empty;
        SourceCode = string.Empty;
    }

    public Guid TenantId { get; private set; }

    public ScanDraftId DraftId { get; private set; }

    /// <summary>Reihenfolge der Scans.</summary>
    public int LineNumber { get; private set; }

    /// <summary>Kennung des Scans vom Gerät (WR-S23).</summary>
    public Guid ScanId { get; private set; }

    /// <summary>Gescannter Code nach WR-S10.</summary>
    public string Code { get; private set; }

    /// <summary>Seriennummer bzw. Mengen-Code von Teil 1; leer bei «Hinzufügen» (neue Nummer).</summary>
    public Guid? SerialId { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>Serienartikel (Menge 1) oder Mengenartikel.</summary>
    public bool IsSerial { get; private set; }

    public decimal Quantity { get; private set; }

    /// <summary>Fremdartikel bestätigt (WR-S34).</summary>
    public bool IsForeign { get; private set; }

    /// <summary>Überbuchen bestätigt (WR-S33).</summary>
    public bool OverbookingConfirmed { get; private set; }

    /// <summary>«Auftrag Einlagern»: Fach des Zwischenspeicherns (WR-S37).</summary>
    public Guid? TargetLocationId { get; private set; }

    public string TargetCode { get; private set; }

    /// <summary>
    /// Quellfach eines Mengenartikels (Fachwahl am Gerät, W6b: «Auftrag Auslagern», «Entsorgen», «Umlagern Ausgang»);
    /// leer = Teil 1 ermittelt die Quelle (einziges Fach mit Bestand) bzw. die Funktion braucht keine.
    /// </summary>
    public Guid? SourceLocationId { get; private set; }

    /// <summary>Platzcode des Quellfachs (sonst sein Pfad, vorne gekürzt) für die Anzeige; leer ohne Quelle.</summary>
    public string SourceCode { get; private set; }

    /// <summary>«Auftrag Einlagern»: Nummer des Zwischenspeicherns; leer = offen.</summary>
    public int? BatchNumber { get; private set; }

    public DateTimeOffset ScannedAt { get; private set; }

    /// <summary>Zwischengespeichert (WR-S37).</summary>
    public bool IsCommitted => BatchNumber is not null;

    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    internal void ChangeQuantity(decimal quantity) => Quantity = quantity;

    internal void ConfirmOverbooking() => OverbookingConfirmed = true;

    internal void ChangeSource(Guid locationId, string code)
    {
        SourceLocationId = locationId;
        SourceCode = code;
    }

    internal void Commit(Guid locationId, string code, int batchNumber)
    {
        TargetLocationId = locationId;
        TargetCode = code;
        BatchNumber = batchNumber;
    }
}
