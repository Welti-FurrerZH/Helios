using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Texte eines Lagerkunden in einer Sprache (WR-05).</summary>
/// <param name="DisplayName">Mandantenname.</param>
/// <param name="DocumentHeader">Dokumentenkopf.</param>
/// <param name="Terms">AGB.</param>
/// <param name="DocumentFooter">Fusszeile.</param>
public sealed record WmsClientTextSet(string DisplayName, string DocumentHeader, string Terms, string DocumentFooter)
{
    /// <summary>Alle vier Texte leer.</summary>
    public static WmsClientTextSet Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>Alle vier Texte leer oder nur Leerzeichen.</summary>
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(DisplayName) && string.IsNullOrWhiteSpace(DocumentHeader)
        && string.IsNullOrWhiteSpace(Terms) && string.IsNullOrWhiteSpace(DocumentFooter);

    internal WmsClientTextSet Cleaned() => new(
        WmsValues.Clean(DisplayName),
        WmsValues.Clean(DocumentHeader),
        WmsValues.Clean(Terms),
        WmsValues.Clean(DocumentFooter));
}

/// <summary>
/// Texte eines Lagerkunden je Sprache (<c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>; Spalte <c>texts jsonb</c>, 3.3).
/// Deutsch ist immer vorhanden; gedruckt wird die Sprache des Kunden, sonst Deutsch (WR-05).
/// </summary>
/// <param name="ByLanguage">Die Texte je Sprachkürzel.</param>
public sealed record WmsClientTexts(IReadOnlyDictionary<string, WmsClientTextSet> ByLanguage)
{
    /// <summary>Nur leere deutsche Texte.</summary>
    public static WmsClientTexts Empty { get; } = new(new Dictionary<string, WmsClientTextSet>(StringComparer.Ordinal)
    {
        [WmsValues.DefaultLanguage] = WmsClientTextSet.Empty,
    });

    /// <summary>Die Texte der Sprache, sonst die deutschen (WR-05).</summary>
    /// <param name="language">Sprachkürzel (<c>de</c>, <c>fr</c>, …); Gross-/Kleinschreibung egal.</param>
    public WmsClientTextSet For(string? language)
    {
        var key = WmsValues.Clean(language).ToLowerInvariant();
        if (ByLanguage.TryGetValue(key, out var texts) && !texts.IsEmpty)
        {
            return texts;
        }

        return ByLanguage.TryGetValue(WmsValues.DefaultLanguage, out var german) ? german : WmsClientTextSet.Empty;
    }

    /// <summary>
    /// Bereinigt: Sprachkürzel klein, nur die vier Sprachen, leere Fremdsprachen entfallen, Deutsch immer vorhanden.
    /// Ein unbekanntes Sprachkürzel ergibt <see cref="WmsRuleNames.ClientLanguageUnknown"/>.
    /// </summary>
    public WmsClientTexts Normalize()
    {
        var cleaned = new SortedDictionary<string, WmsClientTextSet>(StringComparer.Ordinal);
        foreach (var (language, texts) in ByLanguage ?? new Dictionary<string, WmsClientTextSet>())
        {
            var key = WmsValues.Clean(language).ToLowerInvariant();
            if (!WmsValues.Languages.Contains(key))
            {
                throw new BusinessRuleViolationException(WmsRuleNames.ClientLanguageUnknown, $"Unbekannte Sprache «{language}» der Texte.");
            }

            var set = (texts ?? WmsClientTextSet.Empty).Cleaned();
            if (key == WmsValues.DefaultLanguage || !set.IsEmpty)
            {
                cleaned[key] = set;
            }
        }

        cleaned.TryAdd(WmsValues.DefaultLanguage, WmsClientTextSet.Empty);
        return new WmsClientTexts(new Dictionary<string, WmsClientTextSet>(cleaned, StringComparer.Ordinal));
    }

    /// <summary>Inhaltsgleichheit (für den Vergleich der gespeicherten Spalte).</summary>
    public bool SameAs(WmsClientTexts? other) =>
        other is not null
        && ByLanguage.Count == other.ByLanguage.Count
        && ByLanguage.All(pair => other.ByLanguage.TryGetValue(pair.Key, out var texts) && texts == pair.Value);
}

/// <summary>Die Felder eines Lagerkunden aus Maske und Übernahme (3.3; Portal-Felder: Teil 4).</summary>
public sealed record WmsClientData(
    int Number,
    string Abbreviation,
    string Name,
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? OrderChecklistId,
    string Email,
    WmsClientTexts Texts,
    string OrderGroup,
    WmsPriceDistanceId? DefaultDistanceId,
    string Notes);

/// <summary>
/// Lagerkunde (Tabelle <c>wms_clients</c>; Altsystem <c>tblCompanyDepartment</c> des WMS; Entwurf «WMS-Kern» 3.3)
/// mit seinen Sparten (<c>wms_client_branches</c>).
/// </summary>
/// <remarks>
/// Pflicht nach WR-01: Nummer &gt; 0, Kürzel, Name, Kunde, Bereich, Sparte. Die Eindeutigkeit der Nummer, die
/// Übereinstimmung mit der Kundennummer (WR-02) und die Löschsperre (WR-04) prüft die Anwendung. Übernommene
/// Lagerkunden (<see cref="LegacyId"/> gesetzt) dürfen ohne Kürzel bestehen, weil das Altsystem es nicht erzwang;
/// die Geräteauswahl zeigt sie dann nicht.
/// </remarks>
public sealed class WmsClient : AuditableEntity<WmsClientId>
{
    private readonly List<WmsClientBranch> _branches = [];

    private WmsClient(WmsClientId id, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
    }

    private WmsClient()
    {
    }

    /// <summary>Nummer (= Kundennummer, <c>intDepNumber</c>).</summary>
    public int Number { get; private set; }

    public string Abbreviation { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Kunde (Modul Kunde).</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Betreuender Bereich (Monatsdossier, Sichtbereich).</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Sparte des Monatsdossiers (WR-55).</summary>
    public Guid BranchId { get; private set; }

    public Guid? ResponsibleUserId { get; private set; }

    public Guid? ConsultantUserId { get; private set; }

    public Guid? SalesUserId { get; private set; }

    /// <summary>Auftrags-Checkliste der Schnellerfassung und des Portals.</summary>
    public Guid? OrderChecklistId { get; private set; }

    public string Email { get; private set; } = string.Empty;

    /// <summary>Texte je Sprache (WR-05).</summary>
    public WmsClientTexts Texts { get; private set; } = WmsClientTexts.Empty;

    /// <summary>Auftragsgruppe = Standort des Lagerkunden (Geräteliste, WR-52).</summary>
    public string OrderGroup { get; private set; } = string.Empty;

    /// <summary>Distanz der Preisberechnung (WR-71).</summary>
    public WmsPriceDistanceId? DefaultDistanceId { get; private set; }

    public string Notes { get; private set; } = string.Empty;

    /// <summary>Aktiv (Auswahllisten der Handbuchung und des Geräts zeigen nur aktive).</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Altsystem <c>intCompDepID</c> (WMS).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die nicht gelöschten Sparten nach Nummer.</summary>
    public IReadOnlyList<WmsClientBranch> Branches => _branches.OrderBy(branch => branch.Number).ToList();

    private bool IsImported => LegacyId is not null;

    /// <summary>Legt einen Lagerkunden an (WR-01).</summary>
    public static WmsClient Create(WmsClientId id, WmsClientData data, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Lagerkunde braucht eine Id.", nameof(id));
        }

        var client = new WmsClient(id, legacyId);
        client.Apply(data);
        return client;
    }

    /// <summary>Ändert die Felder (WR-01).</summary>
    public void Update(WmsClientData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>Aktiv bzw. inaktiv setzen.</summary>
    public void SetActive(bool isActive) => IsActive = isActive;

    /// <summary>Legt eine Sparte an (WR-03: Nummer &gt; 0, eindeutig je Lagerkunde; Name Pflicht).</summary>
    public WmsClientBranch AddBranch(int number, string abbreviation, string name, string notes, int? legacyId = null)
    {
        EnsureBranchNumberFree(number, null);
        var branch = new WmsClientBranch(WmsClientBranchId.New(), Id, legacyId);
        branch.Apply(number, abbreviation, name, notes);
        _branches.Add(branch);
        return branch;
    }

    /// <summary>Ändert eine Sparte (WR-03).</summary>
    public void UpdateBranch(WmsClientBranchId id, int number, string abbreviation, string name, string notes)
    {
        var branch = FindBranch(id);
        EnsureBranchNumberFree(number, id);
        branch.Apply(number, abbreviation, name, notes);
    }

    /// <summary>Entfernt eine Sparte (weich gelöscht; ob noch Aufträge auf ihr stehen, prüft die Anwendung, WR-03).</summary>
    public void RemoveBranch(WmsClientBranchId id) => _branches.Remove(FindBranch(id));

    private WmsClientBranch FindBranch(WmsClientBranchId id) =>
        _branches.Find(branch => branch.Id == id)
        ?? throw new BusinessRuleViolationException(WmsRuleNames.BranchNotFound, "Die Sparte gehört nicht zu diesem Lagerkunden.");

    private void EnsureBranchNumberFree(int number, WmsClientBranchId? except)
    {
        if (number <= 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.BranchNumberRequired, "Die Nummer der Sparte muss grösser als 0 sein.");
        }

        if (_branches.Exists(branch => branch.Number == number && branch.Id != except))
        {
            throw new BusinessRuleViolationException(WmsRuleNames.BranchNumberExists, $"Die Sparte Nr. {number} besteht schon.");
        }
    }

    private void Apply(WmsClientData data)
    {
        if (data.Number <= 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ClientNumberRequired, "Die Nummer des Lagerkunden muss grösser als 0 sein.");
        }

        var abbreviation = IsImported
            ? WmsValues.Text(data.Abbreviation, WmsValues.AbbreviationMaxLength, "Kürzel")
            : WmsValues.RequiredText(data.Abbreviation, WmsValues.AbbreviationMaxLength, WmsRuleNames.ClientAbbreviationRequired, "Kürzel");
        var name = WmsValues.RequiredText(data.Name, WmsValues.NameMaxLength, WmsRuleNames.ClientNameRequired, "Name");

        Number = data.Number;
        Abbreviation = abbreviation;
        Name = name;
        CustomerId = WmsValues.RequiredId(data.CustomerId, WmsRuleNames.ClientCustomerRequired, "Kunde");
        DepartmentId = WmsValues.RequiredId(data.DepartmentId, WmsRuleNames.ClientDepartmentRequired, "Bereich");
        BranchId = WmsValues.RequiredId(data.BranchId, WmsRuleNames.ClientBranchRequired, "Sparte");
        ResponsibleUserId = WmsValues.OptionalId(data.ResponsibleUserId);
        ConsultantUserId = WmsValues.OptionalId(data.ConsultantUserId);
        SalesUserId = WmsValues.OptionalId(data.SalesUserId);
        OrderChecklistId = WmsValues.OptionalId(data.OrderChecklistId);
        Email = WmsValues.Text(data.Email, WmsValues.EmailMaxLength, "E-Mail");
        Texts = (data.Texts ?? WmsClientTexts.Empty).Normalize();
        OrderGroup = WmsValues.Text(data.OrderGroup, WmsValues.OrderGroupMaxLength, "Auftragsgruppe");
        DefaultDistanceId = data.DefaultDistanceId is { IsEmpty: false } distance ? distance : null;
        Notes = WmsValues.LongText(data.Notes);
    }
}

/// <summary>Sparte eines Lagerkunden (<c>wms_client_branches</c>; Altsystem <c>tblCompanyDepartmentBranch</c>).</summary>
public sealed class WmsClientBranch : AuditableEntity<WmsClientBranchId>
{
    internal WmsClientBranch(WmsClientBranchId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsClientBranch()
    {
    }

    public WmsClientId ClientId { get; private set; }

    /// <summary>Nummer (<c>intDepBraNumber</c>), eindeutig je Lagerkunde.</summary>
    public int Number { get; private set; }

    public string Abbreviation { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Notes { get; private set; } = string.Empty;

    /// <summary>Altsystem <c>intCompDepBraID</c>.</summary>
    public int? LegacyId { get; private set; }

    internal void Apply(int number, string abbreviation, string name, string notes)
    {
        Number = number;
        Abbreviation = WmsValues.Text(abbreviation, WmsValues.AbbreviationMaxLength, "Kürzel");
        Name = WmsValues.RequiredText(name, WmsValues.NameMaxLength, WmsRuleNames.BranchNameRequired, "Name");
        Notes = WmsValues.LongText(notes);
    }
}
