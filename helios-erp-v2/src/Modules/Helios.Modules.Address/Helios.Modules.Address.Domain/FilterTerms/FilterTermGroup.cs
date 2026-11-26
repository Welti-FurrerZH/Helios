using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.FilterTerms;

/// <summary>
/// Gruppe von Filterbegriffen mit ihren Begriffen, z. B. «Branche» mit «Architekt», «Galerie».
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextFilterGroup</c> mit den Zeilen aus
/// <c>tblTextFilter</c>, die auf sie zeigen. Die Maske «Adressen Filterbegriffe» lädt und
/// speichert beide Tabellen gemeinsam; hier sind es ein Aggregat und seine Kind-Entitäten.
/// </para>
/// <para>
/// Die Maske «Adresse» bezieht sich fest auf die Gruppen 1 und 2: Gruppe 1 füllt das Feld
/// «Kategorie» (<c>tblAddress.strCategory</c>), Gruppe 2 das Feld «Branche»
/// (<c>strLineOfBusiness</c>). Diese Nummer ist <see cref="Number"/>; sie ändert sich nie.
/// Das Altsystem kennt keine Aktion, die eine Gruppe anlegt oder löscht; das bleibt so.
/// </para>
/// </remarks>
public sealed class FilterTermGroup : AuditableEntity<FilterTermGroupId>
{
    public const int NameMaxLength = 100;

    /// <summary>Nummer der Gruppe, deren Begriffe das Feld «Kategorie» der Adresse füllen.</summary>
    public const int CategoryNumber = 1;

    /// <summary>Nummer der Gruppe, deren Begriffe das Feld «Branche» der Adresse füllen.</summary>
    public const int LineOfBusinessNumber = 2;

    public const string GroupNameInvalidRule = "address.filterterm.group_name_invalid";
    public const string GroupNumberInvalidRule = "address.filterterm.group_number_invalid";
    public const string TermNameInvalidRule = "address.filterterm.term_name_invalid";
    public const string TermNameTakenRule = "address.filterterm.term_name_taken";
    public const string TermDuplicateRule = "address.filterterm.term_duplicate";
    public const string TermNotFoundRule = "address.filterterm.term_not_found";

    private readonly List<FilterTerm> _terms = [];

    private FilterTermGroup(FilterTermGroupId id)
        : base(id)
    {
        Name = string.Empty;
    }

    private FilterTermGroup()
    {
        Name = string.Empty;
    }

    /// <summary>Die Nummern der Gruppen, auf die sich die Maske «Adresse» fest bezieht.</summary>
    public static IReadOnlyList<int> StandardNumbers { get; } = [CategoryNumber, LineOfBusinessNumber];

    /// <summary>Feste Nummer der Gruppe; je Mandant eindeutig, auch unter gelöschten Gruppen.</summary>
    public int Number { get; private set; }

    /// <summary>Name der Gruppe, z. B. «Kategorie».</summary>
    public string Name { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTextFilterGroup.intTextFilterGroupID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Begriffe einschliesslich der gelöschten (Adressen verweisen weiter darauf).</summary>
    public IReadOnlyCollection<FilterTerm> Terms => _terms.AsReadOnly();

    /// <summary>Die nicht gelöschten Begriffe.</summary>
    public IEnumerable<FilterTerm> ActiveTerms => _terms.Where(term => !term.IsDeleted);

    /// <summary>
    /// Vorgabe für den Namen einer der beiden Gruppen der Maske «Adresse» (dort die
    /// Beschriftungen der Felder); für jede andere Nummer <c>null</c>.
    /// </summary>
    public static string? StandardNameOf(int number) => number switch
    {
        CategoryNumber => "Kategorie",
        LineOfBusinessNumber => "Branche",
        _ => null,
    };

    public static FilterTermGroup Create(FilterTermGroupId id, int number, string? name, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Gruppe darf nicht leer sein.", nameof(id));
        }

        if (number <= 0)
        {
            throw new BusinessRuleViolationException(
                GroupNumberInvalidRule,
                "Die Nummer der Gruppe muss grösser als 0 sein.");
        }

        var group = new FilterTermGroup(id) { Number = number, LegacyId = legacyId };
        group.Rename(name);
        return group;
    }

    /// <summary>Ändert den Namen. Die Nummer bleibt.</summary>
    public void Rename(string? name)
    {
        Name = FilterTermText.Required(name, NameMaxLength, GroupNameInvalidRule, "Der Name der Gruppe");
    }

    /// <summary>
    /// Der nicht gelöschte Begriff mit diesem Text; Gross- und Kleinschreibung sowie Leerraum am
    /// Rand zählen nicht. Die Maske «Adresse» findet damit einen eingetippten Begriff wieder,
    /// statt ihn ein zweites Mal anzulegen (Altsystem: <c>usp_SYST_SaveTextFilter</c>).
    /// </summary>
    public FilterTerm? FindActiveTermByName(string? name)
    {
        var wanted = (name ?? string.Empty).Trim();
        return wanted.Length == 0
            ? null
            : _terms.FirstOrDefault(term => !term.IsDeleted && string.Equals(term.Name, wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Fügt einen Begriff hinzu. Ein Text kommt unter den nicht gelöschten Begriffen der Gruppe
    /// nur einmal vor.
    /// </summary>
    public FilterTerm AddTerm(FilterTermId id, string? name, int? legacyId = null)
    {
        EnsureNewTermId(id);

        var term = new FilterTerm(id, name, legacyId);
        EnsureNameIsFree(term.Name, except: null);
        Attach(term);
        return term;
    }

    /// <summary>
    /// Nur für die Datenübernahme: fügt einen Begriff hinzu, der im Altsystem bereits gelöscht
    /// ist. Sein Text darf dem eines anderen Begriffs der Gruppe gleichen.
    /// </summary>
    public FilterTerm AddRemovedTerm(FilterTermId id, string? name, int? legacyId, DateTimeOffset removedAt, string removedBy)
    {
        EnsureNewTermId(id);

        var term = new FilterTerm(id, name, legacyId);
        term.MarkDeleted(removedAt, removedBy);
        Attach(term);
        return term;
    }

    /// <summary>
    /// Ändert den Text eines nicht gelöschten Begriffs. Seine Id bleibt; Adressen mit diesem
    /// Begriff zeigen danach den neuen Text.
    /// </summary>
    public void RenameTerm(FilterTermId termId, string? name)
    {
        var term = FindActiveTerm(termId);
        var wanted = FilterTermText.Required(name, FilterTerm.NameMaxLength, TermNameInvalidRule, "Der Filterbegriff");
        EnsureNameIsFree(wanted, except: term);
        term.Rename(wanted);
    }

    /// <summary>Löscht einen Begriff. Er bleibt als Historie erhalten und steht nicht mehr zur Auswahl.</summary>
    public void RemoveTerm(FilterTermId termId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveTerm(termId).MarkDeleted(removedAt, removedBy);
    }

    private void Attach(FilterTerm term)
    {
        // Der Begriff gehört zum Mandanten seiner Gruppe. Bei einer neuen Gruppe setzt der
        // Speicher-Interceptor den Mandanten an beiden.
        if (TenantId != Guid.Empty)
        {
            term.SetTenant(TenantId);
        }

        _terms.Add(term);
    }

    private void EnsureNewTermId(FilterTermId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Filterbegriffs darf nicht leer sein.", nameof(id));
        }

        if (_terms.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(TermDuplicateRule, "Dieser Filterbegriff ist bereits vorhanden.");
        }
    }

    private void EnsureNameIsFree(string name, FilterTerm? except)
    {
        var taken = FindActiveTermByName(name);
        if (taken is not null && !ReferenceEquals(taken, except))
        {
            throw new BusinessRuleViolationException(
                TermNameTakenRule,
                $"Den Filterbegriff «{taken.Name}» gibt es in der Gruppe «{Name}» bereits.");
        }
    }

    private FilterTerm FindActiveTerm(FilterTermId termId) =>
        _terms.FirstOrDefault(term => term.Id == termId && !term.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            TermNotFoundRule,
            "Der Filterbegriff wurde nicht gefunden oder ist bereits gelöscht.");
}
