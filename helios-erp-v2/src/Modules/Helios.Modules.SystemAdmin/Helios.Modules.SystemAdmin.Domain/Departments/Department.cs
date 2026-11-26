using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Domain.Departments;

/// <summary>
/// Die Texte eines Bereichs in einer Sprache, wie Dokumente sie drucken.
/// </summary>
/// <param name="DocumentHeader">Adresse im Dokumentenkopf (Altsystem: Text 1, <c>strDocHeader</c>).</param>
/// <param name="Terms">AGB bzw. langer Hinweis auf Dokumenten (Altsystem: Text 2, <c>strDocLongNotice</c>).</param>
/// <param name="DocumentFooter">Fusszeile der Dokumente (Altsystem: Text 3, <c>strDocFooter</c>).</param>
/// <param name="PrintName">Bereichsname, wie er auf Dokumenten steht (Altsystem: Text 4, <c>strDepartment</c>).</param>
/// <param name="City">Ortschaft, z. B. vor dem Datum eines Briefs (Altsystem: Text 5, <c>strCity</c>).</param>
/// <param name="Remarks">Bemerkungen, gedruckt auf Rechnungen (Altsystem: Text 6).</param>
public sealed record DepartmentTexts(
    string DocumentHeader,
    string Terms,
    string DocumentFooter,
    string PrintName,
    string City,
    string Remarks)
{
    public static DepartmentTexts Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

    public bool IsEmpty =>
        DocumentHeader.Length == 0 && Terms.Length == 0 && DocumentFooter.Length == 0
        && PrintName.Length == 0 && City.Length == 0 && Remarks.Length == 0;
}

/// <summary>Die Angaben eines Bereichs ausser den Texten je Sprache, den Sparten und den Standorten.</summary>
/// <param name="Number">Nummer des Bereichs (Feld «Nr.»); Teil der Auftrags- und der Rechnungsnummer.</param>
/// <param name="Abbreviation">Abkürzung (Feld «Abk.»); Beginn der Offertnummer.</param>
/// <param name="IsSchedulingDepartment">Kennzeichen «Dispositionsbereich».</param>
/// <param name="PriceListLegacyId">
/// Preisliste des Bereichs als Schlüssel des Altsystems (<c>tblItemPrice.intPriceID</c>). Die Maske
/// gibt den gelesenen Wert unverändert zurück; siehe <see cref="Department.PriceListLegacyId"/>.
/// </param>
/// <param name="DocumentPath">Verzeichnis für Dokumente.</param>
/// <param name="TemplatePath">Verzeichnis für Dokumentenvorlagen.</param>
/// <param name="SavePath">Verzeichnis für gespeicherte Dokumente.</param>
/// <param name="FirstPageTray">Papierschacht der ersten Seite in Word-Dokumenten.</param>
/// <param name="OtherPagesTray">Papierschacht der Folgeseiten in Word-Dokumenten.</param>
/// <param name="HighValueQuotationText">Zusatztext für Offerten über dem Schwellenwert.</param>
/// <param name="PriceListId">Feld «Preisliste»: Id einer Preisliste des Moduls Artikel; <c>null</c> ohne Preisliste.</param>
public sealed record DepartmentSettings(
    int Number,
    string? Abbreviation,
    string? Name,
    bool IsSchedulingDepartment = false,
    string? Email = null,
    int? PriceListLegacyId = null,
    string? DocumentPath = null,
    string? TemplatePath = null,
    string? SavePath = null,
    string? FirstPageTray = null,
    string? OtherPagesTray = null,
    string? HighValueQuotationText = null,
    Guid? PriceListId = null);

/// <summary>
/// Bereich einer Firma (Altsystem: <c>tblCompanyDepartment</c>, Maske «Bereich») mit seinen
/// Sparten und Standorten.
/// </summary>
/// <remarks>
/// <para>
/// Jeder Benutzer arbeitet je Firma in genau einem Bereich; fast jede Maske des Altsystems
/// erhält ihn als Parameter (<c>%COMPANYDEPARTMENT%</c>). Der Bereich liefert den Dokumenten
/// Kopf, Fusszeile, AGB, Namen und Ort in der Sprache des Dokuments und bestimmt die
/// Nummernkreise, siehe <see cref="DepartmentNumberRanges"/>.
/// </para>
/// <para>
/// Die Maske des Altsystems speichert Bereich, Sparten und Standorte in einem Zug. Hier sind
/// sie deshalb ein Aggregat: Jede Änderung, auch an einer Sparte oder einem Standort, erhöht
/// <see cref="Revision"/> und damit die Versionsmarke des Bereichs.
/// </para>
/// <para>
/// Nummer, Abkürzung und Name sind bewusst nicht eindeutig: Im Altsystem teilen sich Bereiche
/// mit gleicher Nummer einen Nummernkreis für Aufträge, solche mit gleicher Abkürzung einen
/// für Offerten.
/// </para>
/// </remarks>
public sealed class Department : AuditableEntity<DepartmentId>
{
    public const int NameMaxLength = 255;
    public const int AbbreviationMaxLength = 50;
    public const int EmailMaxLength = 255;
    public const int PathMaxLength = 150;
    public const int TrayMaxLength = 255;
    public const int HighValueQuotationTextMaxLength = 20_000;

    public const int DocumentHeaderMaxLength = 4000;
    public const int TermsMaxLength = 50_000;
    public const int DocumentFooterMaxLength = 4000;
    public const int PrintNameMaxLength = 500;
    public const int CityMaxLength = 500;
    public const int RemarksMaxLength = 20_000;

    /// <summary>
    /// Offerten mit einem Pauschalbetrag über diesem Wert drucken
    /// <see cref="HighValueQuotationText"/> (Altsystem: <c>usp_QUOT_WORD_InitQuotation</c>,
    /// Bedingung <c>decGrossFlatRate &gt; 49999</c>; die Maske beschriftet das Feld mit
    /// «Text wenn Offerte &gt; CHF 50000.00»).
    /// </summary>
    public const decimal HighValueQuotationThreshold = 49_999m;

    private static readonly IReadOnlyDictionary<string, string> NoTranslations =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private readonly List<DepartmentBranch> _branches = [];
    private readonly List<DepartmentLocation> _locations = [];

    private Department(DepartmentId id)
        : base(id)
    {
    }

    private Department()
    {
    }

    /// <summary>Sprachen, für die neben Deutsch eigene Texte geführt werden.</summary>
    public static IReadOnlyList<LanguageCode> TranslationLanguages { get; } = [LanguageCode.Fr, LanguageCode.It, LanguageCode.En];

    /// <summary>
    /// Nummer des Bereichs (Altsystem <c>intDepNumber</c>). Bestimmt den Nummernkreis der
    /// Aufträge und ist Teil der Rechnungsnummer.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>Abkürzung (Altsystem <c>strAbbr</c>); mit dem Jahr der Beginn der Offertnummer.</summary>
    public string Abbreviation { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Dispositionsbereich: Die Disposition zeigt nur Einsätze solcher Bereiche (Altsystem <c>IsForScheduling</c>).</summary>
    public bool IsSchedulingDepartment { get; private set; }

    /// <summary>E-Mail-Adresse des Bereichs; steht auf dem Arbeitspapier der Disposition.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>
    /// Preisliste des Bereichs (Feld «Preisliste»): Id einer Preisliste des Moduls Artikel (Maske
    /// «Artikelpreise»). Das Modul kennt jene Stammdaten nicht; ob es die Preisliste gibt, prüft
    /// es nicht. Die Artikelliste vergleicht die gewählte Preisliste damit; die Preisfindung
    /// fällt darauf zurück, wenn weder Beleg noch Kunde eine Preisliste nennen.
    /// </summary>
    public Guid? PriceListId { get; private set; }

    /// <summary>
    /// Preisliste des Bereichs als Schlüssel des Altsystems (<c>tblItemPrice.intPriceID</c>). Die
    /// Datenübernahme setzt daraus <see cref="PriceListId"/> (<see cref="AdoptLegacyPriceList"/>),
    /// sobald die Preislisten übernommen sind. Ändert oder leert ein Benutzer die Preisliste,
    /// entfällt der Schlüssel: Was der Benutzer entschieden hat, überschreibt eine erneute
    /// Übernahme nicht.
    /// </summary>
    public int? PriceListLegacyId { get; private set; }

    /// <summary>
    /// Verzeichnis für Dokumente (Altsystem <c>strQuotationDocumentPath</c>). Reiner Text,
    /// meist ein Pfad auf einem Dateiserver; leer gilt das Verzeichnis der Firma.
    /// </summary>
    public string DocumentPath { get; private set; } = string.Empty;

    /// <summary>Verzeichnis für Dokumentenvorlagen (Altsystem <c>strQuotationTemplatePath</c>); leer gilt das der Firma.</summary>
    public string TemplatePath { get; private set; } = string.Empty;

    /// <summary>
    /// Verzeichnis für gespeicherte Dokumente (Altsystem <c>strQuotationSavePath</c>); leer
    /// gilt das der Firma. Die Anmeldung des Altsystems übernimmt es als Exportpfad des
    /// Benutzers (<c>%EXPORTPATH%</c>).
    /// </summary>
    public string SavePath { get; private set; } = string.Empty;

    /// <summary>Papierschacht der ersten Seite in Word-Dokumenten (Offerte, Auftrag).</summary>
    public string FirstPageTray { get; private set; } = string.Empty;

    /// <summary>Papierschacht der Folgeseiten in Word-Dokumenten.</summary>
    public string OtherPagesTray { get; private set; } = string.Empty;

    /// <summary>
    /// Zusatztext für Offerten über <see cref="HighValueQuotationThreshold"/> (Altsystem
    /// <c>strNotes</c>). Das Altsystem druckt ihn ausserdem auf Rechnungen, wenn
    /// <see cref="DepartmentTexts.Remarks"/> leer ist; siehe <see cref="InvoiceRemarksIn"/>.
    /// </summary>
    public string HighValueQuotationText { get; private set; } = string.Empty;

    /// <summary>Adresse im Dokumentenkopf, deutsch.</summary>
    public string DocumentHeader { get; private set; } = string.Empty;

    /// <summary>AGB bzw. langer Hinweis auf Dokumenten, deutsch.</summary>
    public string Terms { get; private set; } = string.Empty;

    /// <summary>Fusszeile der Dokumente, deutsch.</summary>
    public string DocumentFooter { get; private set; } = string.Empty;

    /// <summary>Bereichsname auf Dokumenten, deutsch.</summary>
    public string PrintName { get; private set; } = string.Empty;

    /// <summary>Ortschaft auf Dokumenten, deutsch.</summary>
    public string City { get; private set; } = string.Empty;

    /// <summary>Bemerkungen (auf Rechnungen gedruckt), deutsch.</summary>
    public string Remarks { get; private set; } = string.Empty;

    /// <summary>
    /// Die Texte der übrigen Sprachen. Schlüssel ist «Sprache.Feld», z. B. «fr.terms»; nur
    /// belegte Texte sind enthalten. Gelesen wird über <see cref="TextsIn"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> TextTranslations { get; private set; } = NoTranslations;

    /// <summary>
    /// Zähler der Änderungen am Bereich samt Sparten und Standorten. Er sorgt dafür, dass auch
    /// eine Änderung nur an einer Sparte die Zeile des Bereichs und damit dessen Versionsmarke
    /// ändert.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCompanyDepartment.intCompDepID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Sparten einschliesslich der gelöschten (Historie).</summary>
    public IReadOnlyCollection<DepartmentBranch> Branches => _branches.AsReadOnly();

    /// <summary>Alle Standorte einschliesslich der gelöschten (Historie).</summary>
    public IReadOnlyCollection<DepartmentLocation> Locations => _locations.AsReadOnly();

    /// <summary>Die nicht gelöschten Sparten.</summary>
    public IEnumerable<DepartmentBranch> ActiveBranches => _branches.Where(branch => !branch.IsDeleted);

    /// <summary>Die nicht gelöschten Standorte.</summary>
    public IEnumerable<DepartmentLocation> ActiveLocations => _locations.Where(location => !location.IsDeleted);

    /// <summary>
    /// Legt einen Bereich an. Ein leerer Name ist hier zulässig, damit Altdaten unverändert
    /// übernommen werden können; die Anwendungsfälle verlangen ihn als Pflichtfeld.
    /// </summary>
    /// <param name="texts">Texte je Sprache; eine fehlende Sprache hat keine eigenen Texte.</param>
    public static Department Create(
        DepartmentId id,
        DepartmentSettings settings,
        IReadOnlyDictionary<LanguageCode, DepartmentTexts>? texts = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Bereichs darf nicht leer sein.", nameof(id));
        }

        var department = new Department(id) { LegacyId = legacyId };
        department.Apply(settings, texts);
        return department;
    }

    /// <summary>
    /// Ändert die Angaben und die Texte. Die Texte werden als Ganzes ersetzt: Eine Sprache, die
    /// nicht mitgegeben wird, hat danach keine eigenen Texte mehr.
    /// </summary>
    public void Change(DepartmentSettings settings, IReadOnlyDictionary<LanguageCode, DepartmentTexts>? texts)
    {
        Apply(settings, texts);
        Revision++;
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt die Preisliste ein, sobald die Preislisten übernommen sind.
    /// Geändert wird nur diese Angabe.
    /// </summary>
    /// <remarks>
    /// Eingetragen wird nur, wenn der Bereich den Schlüssel des Altsystems noch führt
    /// (<see cref="PriceListLegacyId"/>) und noch keine Preisliste eingetragen ist. Hat ein
    /// Benutzer die Preisliste geändert oder geleert, fehlt der Schlüssel (siehe
    /// <see cref="Change"/>), und die Übernahme lässt die Angabe in Ruhe. Der Schlüssel bleibt
    /// nach dem Eintragen bestehen; er zeigt, woher die Preisliste stammt.
    /// </remarks>
    /// <param name="priceListId">Preisliste zu <see cref="PriceListLegacyId"/>; <c>null</c> lässt den Bereich unverändert.</param>
    /// <returns>Ob die Preisliste eingetragen wurde.</returns>
    public bool AdoptLegacyPriceList(Guid? priceListId)
    {
        if (PriceListLegacyId is null || PriceListId is not null || priceListId is not { } id || id == Guid.Empty)
        {
            return false;
        }

        PriceListId = id;
        Revision++;
        return true;
    }

    /// <summary>
    /// Die Texte in der gewünschten Sprache. Fehlt dort ein Text, gilt für dieses Feld der
    /// deutsche (Altsystem: <c>udf_SYST_GetOneText</c> fällt auf die Sprache der Firma zurück).
    /// </summary>
    public DepartmentTexts TextsIn(LanguageCode language)
    {
        var german = GermanTexts();
        if (language.Value == LanguageCode.Default.Value)
        {
            return german;
        }

        var own = OwnTextsIn(language);
        return new DepartmentTexts(
            own.DocumentHeader.Length > 0 ? own.DocumentHeader : german.DocumentHeader,
            own.Terms.Length > 0 ? own.Terms : german.Terms,
            own.DocumentFooter.Length > 0 ? own.DocumentFooter : german.DocumentFooter,
            own.PrintName.Length > 0 ? own.PrintName : german.PrintName,
            own.City.Length > 0 ? own.City : german.City,
            own.Remarks.Length > 0 ? own.Remarks : german.Remarks);
    }

    /// <summary>Die in genau dieser Sprache erfassten Texte, ohne Rückfall auf Deutsch.</summary>
    public DepartmentTexts OwnTextsIn(LanguageCode language)
    {
        if (language.Value == LanguageCode.Default.Value)
        {
            return GermanTexts();
        }

        return new DepartmentTexts(
            Translation(language, TextField.DocumentHeader),
            Translation(language, TextField.Terms),
            Translation(language, TextField.DocumentFooter),
            Translation(language, TextField.PrintName),
            Translation(language, TextField.City),
            Translation(language, TextField.Remarks));
    }

    /// <summary>
    /// Bemerkung, die eine Rechnung in dieser Sprache druckt: die Bemerkungen des Bereichs,
    /// ersatzweise der Zusatztext für grosse Offerten (Altsystem:
    /// <c>usp_COMM_GetCompanyDepartment</c>, Spalte <c>strText6</c>, und
    /// <c>usp_INVO_LL_InitInvoiceSeries</c>).
    /// </summary>
    public string InvoiceRemarksIn(LanguageCode language)
    {
        var remarks = TextsIn(language).Remarks;
        return remarks.Length > 0 ? remarks : HighValueQuotationText;
    }

    // ---- Sparten -----------------------------------------------------------

    public DepartmentBranch AddBranch(DepartmentBranchId id, int number, string? name, string? notes, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Sparte darf nicht leer sein.", nameof(id));
        }

        if (_branches.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "systemadmin.department.branch_duplicate",
                "Diese Sparte ist bereits vorhanden.");
        }

        var branch = new DepartmentBranch(id, number, name, notes, legacyId);
        _branches.Add(branch);
        Revision++;
        return branch;
    }

    /// <summary>Ändert eine nicht gelöschte Sparte.</summary>
    public void ChangeBranch(DepartmentBranchId branchId, int number, string? name, string? notes)
    {
        FindActiveBranch(branchId).Change(number, name, notes);
        Revision++;
    }

    /// <summary>Löscht eine Sparte. Sie bleibt als Historie erhalten.</summary>
    public void RemoveBranch(DepartmentBranchId branchId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveBranch(branchId).MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    // ---- Standorte ---------------------------------------------------------

    public DepartmentLocation AddLocation(
        DepartmentLocationId id,
        int number,
        string? abbreviation,
        string? name,
        string? notes,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Standorts darf nicht leer sein.", nameof(id));
        }

        if (_locations.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "systemadmin.department.location_duplicate",
                "Dieser Standort ist bereits vorhanden.");
        }

        var location = new DepartmentLocation(id, number, abbreviation, name, notes, legacyId);
        _locations.Add(location);
        Revision++;
        return location;
    }

    /// <summary>Ändert einen nicht gelöschten Standort.</summary>
    public void ChangeLocation(DepartmentLocationId locationId, int number, string? abbreviation, string? name, string? notes)
    {
        FindActiveLocation(locationId).Change(number, abbreviation, name, notes);
        Revision++;
    }

    /// <summary>Löscht einen Standort. Er bleibt als Historie erhalten.</summary>
    public void RemoveLocation(DepartmentLocationId locationId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveLocation(locationId).MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>Löscht alle aktiven Sparten und Standorte, wenn der Bereich selbst gelöscht wird.</summary>
    public void RemoveAllChildren(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var branch in _branches.Where(entry => !entry.IsDeleted))
        {
            branch.MarkDeleted(removedAt, removedBy);
        }

        foreach (var location in _locations.Where(entry => !entry.IsDeleted))
        {
            location.MarkDeleted(removedAt, removedBy);
        }

        Revision++;
    }

    private void Apply(DepartmentSettings settings, IReadOnlyDictionary<LanguageCode, DepartmentTexts>? texts)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Bereich unberührt.
        DepartmentChecks.NumberNotNegative(settings.Number, "systemadmin.department.number_negative", "Die Nummer des Bereichs");
        var abbreviation = Text.Limit(settings.Abbreviation, AbbreviationMaxLength, "systemadmin.department.abbreviation_too_long", "Die Abkürzung");
        var name = Text.Limit(settings.Name, NameMaxLength, "systemadmin.department.name_too_long", "Der Name des Bereichs");
        var email = Text.Limit(settings.Email, EmailMaxLength, "systemadmin.department.email_too_long", "Die E-Mail-Adresse");
        var documentPath = Text.Limit(settings.DocumentPath, PathMaxLength, "systemadmin.department.path_too_long", "Das Verzeichnis für Dokumente");
        var templatePath = Text.Limit(settings.TemplatePath, PathMaxLength, "systemadmin.department.path_too_long", "Das Verzeichnis für Dokumentenvorlagen");
        var savePath = Text.Limit(settings.SavePath, PathMaxLength, "systemadmin.department.path_too_long", "Das Verzeichnis für gespeicherte Dokumente");
        var firstPageTray = Text.Limit(settings.FirstPageTray, TrayMaxLength, "systemadmin.department.tray_too_long", "Der Schacht der ersten Seite");
        var otherPagesTray = Text.Limit(settings.OtherPagesTray, TrayMaxLength, "systemadmin.department.tray_too_long", "Der Schacht der Folgeseiten");
        var highValueText = Text.Limit(
            settings.HighValueQuotationText,
            HighValueQuotationTextMaxLength,
            "systemadmin.department.text_too_long",
            "Der Text für grosse Offerten");

        if (settings.PriceListLegacyId is <= 0 || settings.PriceListId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.department.price_list_invalid",
                "Die Preisliste ist ungültig.");
        }

        var german = DepartmentTexts.Empty;
        var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (language, entry) in texts ?? new Dictionary<LanguageCode, DepartmentTexts>())
        {
            var limited = Limit(entry, language);
            if (language.Value == LanguageCode.Default.Value)
            {
                german = limited;
                continue;
            }

            Put(translations, language, TextField.DocumentHeader, limited.DocumentHeader);
            Put(translations, language, TextField.Terms, limited.Terms);
            Put(translations, language, TextField.DocumentFooter, limited.DocumentFooter);
            Put(translations, language, TextField.PrintName, limited.PrintName);
            Put(translations, language, TextField.City, limited.City);
            Put(translations, language, TextField.Remarks, limited.Remarks);
        }

        Number = settings.Number;
        Abbreviation = abbreviation;
        Name = name;
        IsSchedulingDepartment = settings.IsSchedulingDepartment;
        Email = email;

        // Wer die Preisliste ändert oder leert, hat entschieden: Der Schlüssel des Altsystems
        // entfällt, damit die Datenübernahme die alte Preisliste nicht wieder einträgt. Die Maske
        // gibt den Schlüssel unverändert zurück; nennt die Eingabe zur neuen Preisliste einen
        // anderen Schlüssel als den bisherigen, gilt dieser.
        var priceListChanged = settings.PriceListId != PriceListId;
        PriceListLegacyId = priceListChanged && settings.PriceListLegacyId == PriceListLegacyId ? null : settings.PriceListLegacyId;
        PriceListId = settings.PriceListId;
        DocumentPath = documentPath;
        TemplatePath = templatePath;
        SavePath = savePath;
        FirstPageTray = firstPageTray;
        OtherPagesTray = otherPagesTray;
        HighValueQuotationText = highValueText;

        DocumentHeader = german.DocumentHeader;
        Terms = german.Terms;
        DocumentFooter = german.DocumentFooter;
        PrintName = german.PrintName;
        City = german.City;
        Remarks = german.Remarks;

        // Immer ein neues Verzeichnis: so erkennt der Speicher die Änderung zuverlässig.
        TextTranslations = translations;
    }

    private static DepartmentTexts Limit(DepartmentTexts texts, LanguageCode language)
    {
        ArgumentNullException.ThrowIfNull(texts);

        var suffix = $" ({language.Value})";
        const string Rule = "systemadmin.department.text_too_long";
        return new DepartmentTexts(
            Text.Limit(texts.DocumentHeader, DocumentHeaderMaxLength, Rule, "Der Dokumentenkopf" + suffix),
            Text.Limit(texts.Terms, TermsMaxLength, Rule, "Der Text «Dokument AGB»" + suffix),
            Text.Limit(texts.DocumentFooter, DocumentFooterMaxLength, Rule, "Die Fusszeile" + suffix),
            Text.Limit(texts.PrintName, PrintNameMaxLength, Rule, "Der Bereichsname" + suffix),
            Text.Limit(texts.City, CityMaxLength, Rule, "Die Ortschaft" + suffix),
            Text.Limit(texts.Remarks, RemarksMaxLength, Rule, "Die Bemerkungen" + suffix));
    }

    private static void Put(Dictionary<string, string> translations, LanguageCode language, string field, string text)
    {
        if (text.Length > 0)
        {
            translations[TextField.Key(language, field)] = text;
        }
    }

    private DepartmentTexts GermanTexts() => new(DocumentHeader, Terms, DocumentFooter, PrintName, City, Remarks);

    private string Translation(LanguageCode language, string field) =>
        TextTranslations.TryGetValue(TextField.Key(language, field), out var text) ? text : string.Empty;

    private DepartmentBranch FindActiveBranch(DepartmentBranchId branchId) =>
        _branches.FirstOrDefault(branch => branch.Id == branchId && !branch.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "systemadmin.department.branch_not_found",
            "Die Sparte wurde nicht gefunden oder ist bereits gelöscht.");

    private DepartmentLocation FindActiveLocation(DepartmentLocationId locationId) =>
        _locations.FirstOrDefault(location => location.Id == locationId && !location.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "systemadmin.department.location_not_found",
            "Der Standort wurde nicht gefunden oder ist bereits gelöscht.");

    /// <summary>Namen der Textfelder in den Schlüsseln von <see cref="TextTranslations"/>.</summary>
    private static class TextField
    {
        public const string DocumentHeader = "documentHeader";
        public const string Terms = "terms";
        public const string DocumentFooter = "documentFooter";
        public const string PrintName = "printName";
        public const string City = "city";
        public const string Remarks = "remarks";

        public static string Key(LanguageCode language, string field) => $"{language.Value}.{field}";
    }
}
