using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Ergebnis der Übernahme der Adressen. Der Bericht nennt nur Schlüssel des Altsystems, keine
/// Namen und keine Inhalte.
/// </summary>
public sealed class AddressImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Zeilen übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    /// <summary>Zeilen in <c>tblAddress.json</c>.</summary>
    public int SourceAddresses { get; init; }

    /// <summary>Zeilen in <c>tblAddressContact.json</c>.</summary>
    public int SourceContacts { get; init; }

    public int AddressesImported { get; set; }

    public int AddressesImportedAsDeleted { get; set; }

    /// <summary>Adressen, die bei einem früheren Lauf übernommen wurden.</summary>
    public int AddressesSkipped { get; set; }

    public int ContactsImported { get; set; }

    public int ContactsImportedAsDeleted { get; set; }

    /// <summary>Kontaktpersonen, die bei einem früheren Lauf übernommen wurden.</summary>
    public int ContactsSkipped { get; set; }

    /// <summary>Kontaktpersonen, deren Adresse es in den Quelldaten der Firma nicht gibt; sie werden nicht übernommen.</summary>
    public int ContactsWithoutAddress { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems (Adressen und Kontaktpersonen); sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    /// <summary>Gespeicherte Stapel.</summary>
    public int Batches { get; set; }

    public int Failed { get; set; }

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblAddress: {SourceAddresses} Quellzeilen, {AddressesImported} übernommen (davon {AddressesImportedAsDeleted} als gelöscht), " +
        $"{AddressesSkipped} übersprungen (bereits vorhanden); tblAddressContact: {SourceContacts} Quellzeilen, {ContactsImported} übernommen " +
        $"(davon {ContactsImportedAsDeleted} als gelöscht), {ContactsSkipped} übersprungen (bereits vorhanden), " +
        $"{ContactsWithoutAddress} ohne Adresse ausgelassen; {SkippedOtherCompany} Zeilen anderer Firmen ausgelassen " +
        $"(übernommen wird Firma {LegacyCompanyId}), {Batches} Stapel, {Failed} fehlgeschlagen" +
        $"{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Zeile aus <c>tblAddress.json</c> (Export: <c>exports/addresses.tblAddress.sql</c>).</summary>
public sealed record LegacyAddressRow
{
    public int Id { get; init; }

    public int? Number { get; init; }

    public int? SalutationId { get; init; }

    /// <summary><c>intLanguageID</c>; 0 oder leer = keine Sprache.</summary>
    public int? LanguageId { get; init; }

    /// <summary>Sprachcode aus <c>xst_Language</c>, z. B. «de-DE».</summary>
    public string? LanguageCode { get; init; }

    public string? ShortName { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? Title { get; init; }

    public string? Address1 { get; init; }

    public string? Address2 { get; init; }

    public string? Address3 { get; init; }

    public string? Address4 { get; init; }

    public string? Address5 { get; init; }

    public string? Street { get; init; }

    public string? HouseNumber { get; init; }

    public int? CountryId { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public string? Phone1 { get; init; }

    public string? Phone2 { get; init; }

    public string? Fax { get; init; }

    /// <summary><c>strTelex</c>; die Maske beschriftet das Feld «Mobil».</summary>
    public string? Telex { get; init; }

    public string? Email { get; init; }

    public string? Web { get; init; }

    public string? Remarks { get; init; }

    public bool IsTransfer { get; init; }

    public bool IsAgent { get; init; }

    public bool IsCleaning { get; init; }

    public bool IsShipper { get; init; }

    public bool IsAirline { get; init; }

    public bool IsActive { get; init; }

    public bool IsBusiness { get; init; }

    public bool IsCreditor { get; init; }

    public bool IsAddressCorrected { get; init; }

    /// <summary>Ids der Filterbegriffe der Gruppe 1 in der Form <c>;12;34;</c>.</summary>
    public string? Category { get; init; }

    /// <summary>Ids der Filterbegriffe der Gruppe 2 in der Form <c>;12;34;</c>.</summary>
    public string? LineOfBusiness { get; init; }

    public int? UserId { get; init; }

    public int? DepartmentId { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public static LegacyAddressRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intAddrID"),
            Number = LegacyJson.ReadInt(row, "intAddrNo"),
            SalutationId = LegacyJson.ReadInt(row, "intSalutationID"),
            LanguageId = LegacyJson.ReadInt(row, "intLanguageID"),
            LanguageCode = LegacyJson.ReadText(row, "strLangCode"),
            ShortName = LegacyJson.ReadText(row, "strShortName"),
            Name = LegacyJson.ReadText(row, "strName"),
            FirstName = LegacyJson.ReadText(row, "strFirstName"),
            Title = LegacyJson.ReadText(row, "strTitle"),
            Address1 = LegacyJson.ReadText(row, "strAddress1"),
            Address2 = LegacyJson.ReadText(row, "strAddress2"),
            Address3 = LegacyJson.ReadText(row, "strAddress3"),
            Address4 = LegacyJson.ReadText(row, "strAddress4"),
            Address5 = LegacyJson.ReadText(row, "strAddress5"),
            Street = LegacyJson.ReadText(row, "strStreet"),
            HouseNumber = LegacyJson.ReadText(row, "strHouseNumber"),
            CountryId = LegacyJson.ReadInt(row, "intCountryID"),
            Zip = LegacyJson.ReadText(row, "strZip"),
            City = LegacyJson.ReadText(row, "strCity"),
            Phone1 = LegacyJson.ReadText(row, "strPhone1"),
            Phone2 = LegacyJson.ReadText(row, "strPhone2"),
            Fax = LegacyJson.ReadText(row, "strFax"),
            Telex = LegacyJson.ReadText(row, "strTelex"),
            Email = LegacyJson.ReadText(row, "strEMail"),
            Web = LegacyJson.ReadText(row, "strWeb"),
            Remarks = LegacyJson.ReadText(row, "strRemarks"),
            IsTransfer = LegacyJson.ReadFlag(row, "IsTransfer"),
            IsAgent = LegacyJson.ReadFlag(row, "IsAgent"),
            IsCleaning = LegacyJson.ReadFlag(row, "IsCleaning"),
            IsShipper = LegacyJson.ReadFlag(row, "IsShipper"),
            IsAirline = LegacyJson.ReadFlag(row, "IsAirline"),
            IsActive = LegacyJson.ReadFlag(row, "IsActive"),
            IsBusiness = LegacyJson.ReadFlag(row, "IsBusiness"),
            IsCreditor = LegacyJson.ReadFlag(row, "IsCreditor"),
            IsAddressCorrected = LegacyJson.ReadFlag(row, "IsAddressCorrected"),
            Category = LegacyJson.ReadText(row, "strCategory"),
            LineOfBusiness = LegacyJson.ReadText(row, "strLineOfBusiness"),
            UserId = LegacyJson.ReadInt(row, "intUser"),
            DepartmentId = LegacyJson.ReadInt(row, "intCompDepID"),
            CompanyId = LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>Zeile aus <c>tblAddressContact.json</c> (Export: <c>exports/addresses.tblAddressContact.sql</c>).</summary>
public sealed record LegacyAddressContactRow
{
    public int Id { get; init; }

    /// <summary><c>intAddrID</c>: die Adresse, zu der die Kontaktperson gehört.</summary>
    public int? AddressId { get; init; }

    public int? ContactNumber { get; init; }

    public int? SalutationId { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? Title { get; init; }

    public string? Phone1 { get; init; }

    public string? Phone2 { get; init; }

    public string? Fax { get; init; }

    public string? Email { get; init; }

    public string? Department { get; init; }

    /// <summary><c>strInitials</c>: Ids der Filterbegriffe der Gruppe 1 in der Form <c>;12;34;</c>.</summary>
    public string? Initials { get; init; }

    /// <summary><c>strRemarks</c>; die Maske beschriftet das Feld «Funktion».</summary>
    public string? Remarks { get; init; }

    public bool IsActive { get; init; }

    public bool IsMainContactPerson { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public static LegacyAddressContactRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intAddrDID"),
            AddressId = LegacyJson.ReadInt(row, "intAddrID"),
            ContactNumber = LegacyJson.ReadInt(row, "intContactNo"),
            SalutationId = LegacyJson.ReadInt(row, "intSalutationID"),
            Name = LegacyJson.ReadText(row, "strName"),
            FirstName = LegacyJson.ReadText(row, "strFirstName"),
            Title = LegacyJson.ReadText(row, "strTitle"),
            Phone1 = LegacyJson.ReadText(row, "strPhone1"),
            Phone2 = LegacyJson.ReadText(row, "strPhone2"),
            Fax = LegacyJson.ReadText(row, "strFax"),
            Email = LegacyJson.ReadText(row, "strEMail"),
            Department = LegacyJson.ReadText(row, "strDepartment"),
            Initials = LegacyJson.ReadText(row, "strInitials"),
            Remarks = LegacyJson.ReadText(row, "strRemarks"),
            IsActive = LegacyJson.ReadFlag(row, "IsActive"),
            IsMainContactPerson = LegacyJson.ReadFlag(row, "IsMainContactPerson"),
            CompanyId = LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>
/// Ids des neuen Systems je Schlüssel des Altsystems für alles, worauf eine Adresse verweist.
/// </summary>
public sealed record AddressImportLookups(
    IReadOnlyDictionary<int, Guid> Salutations,
    IReadOnlyDictionary<int, Guid> Countries,
    IReadOnlyDictionary<int, Guid> CategoryTerms,
    IReadOnlyDictionary<int, Guid> LineOfBusinessTerms,
    IReadOnlyDictionary<int, Guid> Departments,
    IReadOnlyDictionary<int, Guid> Users);

/// <summary>
/// Übernimmt Adressen und ihre Kontaktpersonen aus <c>tblAddress</c> und <c>tblAddressContact</c>
/// (Befehl <c>addresses</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen werden <c>&lt;Export-Ordner&gt;/tblAddress.json</c> und <c>tblAddressContact.json</c>, nie eine Datenbank des Altsystems.</item>
/// <item>Die Tabellen sind gross: Die Dateien werden Zeile für Zeile gelesen, gespeichert wird in Stapeln.</item>
/// <item>
/// Wiederholbar: Bereits übernommene Adressen (erkannt an <c>intAddrID</c>) und Kontaktpersonen
/// (<c>intAddrDID</c>) werden übersprungen. Fehlt zu einer bereits übernommenen Adresse eine
/// Kontaktperson, wird sie nachgetragen.
/// </item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma, deren Schlüssel des Altsystems an der
/// Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Vorher auszuführen: «salutations», «countries», «filter-terms», «departments» und
/// «identity». Ein Verweis, den es im neuen System nicht gibt, wird nicht geraten: Das Feld
/// bleibt leer und der Bericht nennt die betroffenen Adressen.
/// </item>
/// <item>
/// Die Adressnummer wird nie verändert (sie geht an die Buchhaltung). Tragen mehrere aktive
/// Adressen dieselbe Nummer, behält sie die Adresse mit der kleinsten alten Id; die übrigen
/// werden ohne Nummer übernommen und im Bericht genannt.
/// </item>
/// <item>
/// <c>strAddress2</c> (frühere Schreibweise der Strasse) bleibt zum Vergleich erhalten;
/// massgebend sind <c>strStreet</c> und <c>strHouseNumber</c>.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Texte, die länger sind als das neue Feld, werden gekürzt; der Bericht nennt Feld und alte Ids.</item>
/// </list>
/// </remarks>
public static class AddressImport
{
    public const string Command = "addresses";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string AddressSourceFile = "tblAddress.json";

    public const string ContactSourceFile = "tblAddressContact.json";

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Anzahl Adressen, die gemeinsam gespeichert werden.</summary>
    public const int DefaultBatchSize = 500;

    /// <summary>So viele alte Ids nennt eine Zeile des Berichts höchstens.</summary>
    private const int MaxIdsPerIssue = 40;

    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        AddressImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var directory = Path.GetFullPath(exportDirectory);
            var addressPath = Path.Combine(directory, AddressSourceFile);
            var contactPath = Path.Combine(directory, ContactSourceFile);
            foreach (var path in new[] { addressPath, contactPath })
            {
                if (!File.Exists(path))
                {
                    throw new InvalidDataException($"Die Datei '{path}' fehlt.");
                }
            }

            var addresses = await ReadRowsAsync(addressPath, LegacyAddressRow.Parse, cancellationToken);
            var contacts = await ReadRowsAsync(contactPath, LegacyAddressContactRow.Parse, cancellationToken);

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var context = services.GetRequiredService<AddressDbContext>();

            var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
            var company = await systemAdmin.Companies
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
            var legacyCompanyId = company?.LegacyId ?? DefaultLegacyCompanyId;

            var lookups = await LoadLookupsAsync(context, systemAdmin, tenantId, cancellationToken);

            report = await ImportAsync(
                context, addresses, contacts, tenantId, legacyCompanyId, lookups, dryRun, DefaultBatchSize, cancellationToken);

            if (company?.LegacyId is null)
            {
                report.Issues.Insert(0, $"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wurde Firma {DefaultLegacyCompanyId}.");
            }
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return 1;
        }

        Console.WriteLine(report.Summary());
        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is not null)
        {
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>
    /// Liest eine Export-Datei Zeile für Zeile, ohne sie als Ganzes im Speicher zu halten.
    /// </summary>
    public static async Task<IReadOnlyList<TRow>> ReadRowsAsync<TRow>(
        string path,
        Func<JsonElement, TRow> parse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parse);

        var rows = new List<TRow>();
        try
        {
            await using var stream = File.OpenRead(path);
            await foreach (var row in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: cancellationToken))
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("Eine Zeile ist kein Objekt.");
                }

                rows.Add(parse(row));
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar (Zeile {rows.Count + 1}): {exception.Message}", exception);
        }

        return rows;
    }

    /// <summary>Sammelt die Ids des neuen Systems für Anreden, Länder, Filterbegriffe, Bereiche und Benutzer.</summary>
    public static async Task<AddressImportLookups> LoadLookupsAsync(
        AddressDbContext context,
        SystemAdminDbContext systemAdmin,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(systemAdmin);

        // Jeweils einschliesslich gelöschter Einträge: Eine Adresse behält ihren Verweis.
        var salutations = await context.Set<Salutation>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(salutation => salutation.TenantId == tenantId && salutation.LegacyId != null)
            .Select(salutation => new { salutation.Id, LegacyId = salutation.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var countries = await context.Set<Country>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(country => country.TenantId == tenantId && country.LegacyId != null)
            .Select(country => new { country.Id, LegacyId = country.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var groups = await context.Set<FilterTermGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var departments = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        // Benutzer gehören zu keiner Firma; ihre alte Id ist in der ganzen Datenbank eindeutig.
        var users = await systemAdmin.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.LegacyId != null)
            .Select(user => new { user.Id, LegacyId = user.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var userIds = new Dictionary<int, Guid>();
        foreach (var user in users)
        {
            userIds.TryAdd(user.LegacyId, user.Id.Value);
        }

        return new AddressImportLookups(
            salutations.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            countries.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            TermsOf(groups, FilterTermGroup.CategoryNumber),
            TermsOf(groups, FilterTermGroup.LineOfBusinessNumber),
            departments.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            userIds);
    }

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert in Stapeln, ausser im Probelauf.</summary>
    /// <param name="legacyCompanyId">Firma des Altsystems, deren Zeilen übernommen werden.</param>
    /// <param name="batchSize">Anzahl Adressen je Stapel.</param>
    public static async Task<AddressImportReport> ImportAsync(
        AddressDbContext context,
        IReadOnlyList<LegacyAddressRow> addressRows,
        IReadOnlyList<LegacyAddressContactRow> contactRows,
        Guid tenantId,
        int legacyCompanyId,
        AddressImportLookups lookups,
        bool dryRun,
        int batchSize = DefaultBatchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(addressRows);
        ArgumentNullException.ThrowIfNull(contactRows);
        ArgumentNullException.ThrowIfNull(lookups);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        EnsureUnique(addressRows.Select(row => row.Id), "intAddrID");
        EnsureUnique(contactRows.Select(row => row.Id), "intAddrDID");

        var report = new AddressImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceAddresses = addressRows.Count,
            SourceContacts = contactRows.Count,
        };
        var notes = new ImportNotes();

        var ownAddresses = addressRows.Where(row => row.CompanyId == legacyCompanyId).OrderBy(row => row.Id).ToList();
        var ownContacts = contactRows.Where(row => row.CompanyId == legacyCompanyId).OrderBy(row => row.Id).ToList();
        report.SkippedOtherCompany = (addressRows.Count - ownAddresses.Count) + (contactRows.Count - ownContacts.Count);

        // ---- Was es im neuen System schon gibt -----------------------------------------
        var importedAddressIds = (await context.Set<AddressEntry>()
                .IgnoreQueryFilters()
                .Where(address => address.TenantId == tenantId && address.LegacyId != null)
                .Select(address => address.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var importedContactIds = (await context.Set<AddressContact>()
                .IgnoreQueryFilters()
                .Where(contact => contact.TenantId == tenantId && contact.LegacyId != null)
                .Select(contact => contact.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Adressnummern der aktiven Adressen: Jede kommt nur einmal vor.
        var usedNumbers = (await context.Set<AddressEntry>()
                .IgnoreQueryFilters()
                .Where(address => address.TenantId == tenantId && !address.IsDeleted && address.Number > 0)
                .Select(address => address.Number)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var sourceAddressIds = ownAddresses.Select(row => row.Id).ToHashSet();
        var contactsByAddress = new Dictionary<int, List<LegacyAddressContactRow>>();
        foreach (var contact in ownContacts)
        {
            if (contact.AddressId is not { } addressId || !sourceAddressIds.Contains(addressId))
            {
                report.ContactsWithoutAddress++;
                notes.Add("Kontaktpersonen, deren Adresse in den Quelldaten der Firma fehlt; nicht übernommen (intAddrDID)", contact.Id);
                continue;
            }

            if (!contactsByAddress.TryGetValue(addressId, out var list))
            {
                list = [];
                contactsByAddress[addressId] = list;
            }

            list.Add(contact);
        }

        // Kontaktpersonen, die schon vor diesem Lauf übernommen waren.
        report.ContactsSkipped = contactsByAddress.Values.Sum(list => list.Count(contact => importedContactIds.Contains(contact.Id)));

        // ---- Neue Adressen mit ihren Kontaktpersonen, in Stapeln -----------------------
        var batch = new List<(AddressEntry Address, int LegacyId, int Contacts, int DeletedContacts)>();
        foreach (var row in ownAddresses)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (importedAddressIds.Contains(row.Id))
            {
                report.AddressesSkipped++;
                continue;
            }

            AddressEntry address;
            var newContactIds = new List<int>();
            var deletedContactCount = 0;
            try
            {
                address = CreateAddress(row, tenantId, lookups, usedNumbers, notes);

                foreach (var contactRow in contactsByAddress.GetValueOrDefault(row.Id) ?? [])
                {
                    if (importedContactIds.Contains(contactRow.Id))
                    {
                        continue;
                    }

                    AddContact(address, contactRow, lookups, notes);
                    newContactIds.Add(contactRow.Id);
                    if (contactRow.IsDeleted)
                    {
                        deletedContactCount++;
                    }
                }
            }
            catch (DomainException exception)
            {
                // Die Kontaktpersonen dieser Adresse bleiben offen und werden unten als fehlgeschlagen gezählt.
                report.Failed++;
                report.Issues.Add($"Adresse {row.Id}: nicht übernommen ({Describe(exception)}).");
                continue;
            }

            importedAddressIds.Add(row.Id);
            importedContactIds.UnionWith(newContactIds);
            batch.Add((address, row.Id, newContactIds.Count, deletedContactCount));

            if (batch.Count >= batchSize)
            {
                await SaveBatchAsync(context, batch, report, dryRun, cancellationToken);
            }
        }

        await SaveBatchAsync(context, batch, report, dryRun, cancellationToken);

        // ---- Kontaktpersonen, die zu einer früher übernommenen Adresse fehlen -----------
        var missing = ownContacts
            .Where(contact => contact.AddressId is { } addressId
                && sourceAddressIds.Contains(addressId)
                && !importedContactIds.Contains(contact.Id))
            .GroupBy(contact => contact.AddressId!.Value)
            .ToList();

        foreach (var chunk in missing.Chunk(batchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var legacyIds = chunk.Select(group => group.Key).ToList();
            var parents = await context.Set<AddressEntry>()
                .IgnoreQueryFilters()
                .Include(address => address.Contacts)
                .Where(address => address.TenantId == tenantId && address.LegacyId != null && legacyIds.Contains(address.LegacyId.Value))
                .ToListAsync(cancellationToken);
            var parentByLegacyId = parents.ToDictionary(address => address.LegacyId!.Value);

            var added = 0;
            var addedDeleted = 0;
            foreach (var group in chunk)
            {
                if (!parentByLegacyId.TryGetValue(group.Key, out var parent))
                {
                    // Die Adresse ist in diesem Lauf fehlgeschlagen; ihre Kontaktpersonen bleiben aus.
                    report.Failed += group.Count();
                    notes.Add("Kontaktpersonen, deren Adresse nicht übernommen werden konnte (intAddrDID)", group.Select(contact => contact.Id));
                    continue;
                }

                foreach (var contactRow in group)
                {
                    try
                    {
                        var contact = AddContact(parent, contactRow, lookups, notes);

                        // Die Adresse ist bereits gespeichert und wird verfolgt: Die neue
                        // Kontaktperson wird ausdrücklich als neu angemeldet.
                        context.Set<AddressContact>().Add(contact);
                        added++;
                        if (contactRow.IsDeleted)
                        {
                            addedDeleted++;
                        }
                    }
                    catch (DomainException exception)
                    {
                        report.Failed++;
                        report.Issues.Add($"Kontaktperson {contactRow.Id} der Adresse {group.Key}: nicht übernommen ({Describe(exception)}).");
                    }
                }
            }

            if (await TrySaveAsync(context, dryRun, cancellationToken) is { } failure)
            {
                report.Failed += added;
                report.Issues.Add(
                    $"Stapel mit nachgetragenen Kontaktpersonen der Adressen {legacyIds[0]} bis {legacyIds[^1]}: nicht gespeichert ({failure}).");
            }
            else
            {
                report.ContactsImported += added;
                report.ContactsImportedAsDeleted += addedDeleted;
                report.Batches++;
            }
        }

        report.Issues.AddRange(notes.ToIssues(MaxIdsPerIssue));
        return report;
    }

    private static AddressEntry CreateAddress(
        LegacyAddressRow row,
        Guid tenantId,
        AddressImportLookups lookups,
        HashSet<int> usedNumbers,
        ImportNotes notes)
    {
        // Die Adressnummer wird nicht verändert; doppelte unter aktiven Adressen bleiben nur einmal.
        var number = row.Number is { } legacyNumber && legacyNumber > 0 ? legacyNumber : 0;
        if (number == 0 && !row.IsDeleted)
        {
            notes.Add("Aktive Adressen ohne Adressnummer; ohne Nummer übernommen (intAddrID)", row.Id);
        }
        else if (number > 0 && !row.IsDeleted && !usedNumbers.Add(number))
        {
            notes.Add("Aktive Adressen, deren Adressnummer bereits eine andere aktive Adresse trägt; ohne Nummer übernommen (intAddrID)", row.Id);
            number = 0;
        }

        var data = new AddressData
        {
            SalutationId = Find(lookups.Salutations, row.SalutationId, "Anrede (intSalutationID)", row.Id, notes) is { } salutationId
                ? SalutationId.From(salutationId)
                : null,
            Title = Fit(row.Title, AddressEntry.TitleMaxLength, "strTitle", row.Id, notes),
            Name = Fit(row.Name, AddressEntry.NameMaxLength, "strName", row.Id, notes),
            FirstName = Fit(row.FirstName, AddressEntry.FirstNameMaxLength, "strFirstName", row.Id, notes),
            ShortName = Fit(row.ShortName, AddressEntry.ShortNameMaxLength, "strShortName", row.Id, notes),
            AddressLine1 = Fit(row.Address1, AddressEntry.LineMaxLength, "strAddress1", row.Id, notes),
            AddressLine2 = Fit(row.Address3, AddressEntry.LineMaxLength, "strAddress3", row.Id, notes),
            Street = Fit(row.Street, AddressEntry.LineMaxLength, "strStreet", row.Id, notes),
            HouseNumber = Fit(row.HouseNumber, AddressEntry.HouseNumberMaxLength, "strHouseNumber", row.Id, notes),
            PostBox = Fit(row.Address4, AddressEntry.LineMaxLength, "strAddress4", row.Id, notes),
            AddressLine5 = Fit(row.Address5, AddressEntry.LineMaxLength, "strAddress5", row.Id, notes),
            Zip = Fit(row.Zip, AddressEntry.ZipMaxLength, "strZip", row.Id, notes),
            City = Fit(row.City, AddressEntry.CityMaxLength, "strCity", row.Id, notes),
            CountryId = Find(lookups.Countries, row.CountryId, "Land (intCountryID)", row.Id, notes) is { } countryId
                ? CountryId.From(countryId)
                : null,
            Language = MapLanguage(row, notes),
            Phone1 = Fit(row.Phone1, AddressEntry.PhoneMaxLength, "strPhone1", row.Id, notes),
            Phone2 = Fit(row.Phone2, AddressEntry.PhoneMaxLength, "strPhone2", row.Id, notes),
            Fax = Fit(row.Fax, AddressEntry.PhoneMaxLength, "strFax", row.Id, notes),
            Mobile = Fit(row.Telex, AddressEntry.PhoneMaxLength, "strTelex", row.Id, notes),
            Email = Fit(row.Email, AddressEntry.EmailMaxLength, "strEMail", row.Id, notes),
            Web = Fit(row.Web, AddressEntry.WebMaxLength, "strWeb", row.Id, notes),
            Remarks = Fit(row.Remarks, AddressEntry.RemarksMaxLength, "strRemarks", row.Id, notes),
            IsActive = row.IsActive,
            IsBusiness = row.IsBusiness,
            IsCreditor = row.IsCreditor,
            IsAgent = row.IsAgent,
            IsCleaningCompany = row.IsCleaning,
            IsShippingCompany = row.IsShipper,
            IsAirline = row.IsAirline,
            IsExcludedFromTransfer = row.IsTransfer,
            IsAddressCorrected = row.IsAddressCorrected,
            CategoryTermIds = MapTerms(row.Category, lookups.CategoryTerms, "Kategorie (strCategory)", "intAddrID", row.Id, notes),
            LineOfBusinessTermIds = MapTerms(row.LineOfBusiness, lookups.LineOfBusinessTerms, "Branche (strLineOfBusiness)", "intAddrID", row.Id, notes),
            ResponsibleUserId = Find(lookups.Users, row.UserId, "Verantwortlich (intUser)", row.Id, notes),
            DepartmentId = Find(lookups.Departments, row.DepartmentId, "Bereich (intCompDepID)", row.Id, notes),
        };

        var address = AddressEntry.Create(
            AddressEntryId.New(),
            number,
            data,
            row.Id,
            Fit(row.Address2, AddressEntry.LineMaxLength, "strAddress2", row.Id, notes));

        // Zuerst der Mandant: Kontaktpersonen übernehmen ihn von der Adresse.
        address.SetTenant(tenantId);
        address.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
        if (row.Stamp.UpdatedAt is not null)
        {
            address.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
        }

        if (row.IsDeleted)
        {
            address.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
        }

        return address;
    }

    private static AddressContact AddContact(
        AddressEntry address,
        LegacyAddressContactRow row,
        AddressImportLookups lookups,
        ImportNotes notes)
    {
        const string Key = "intAddrDID";

        var data = new AddressContactData
        {
            SalutationId = FindForContact(lookups.Salutations, row.SalutationId, row.Id, notes) is { } salutationId
                ? SalutationId.From(salutationId)
                : null,
            Title = FitContact(row.Title, AddressContact.TitleMaxLength, "strTitle", row.Id, notes),
            Name = FitContact(row.Name, AddressContact.NameMaxLength, "strName", row.Id, notes),
            FirstName = FitContact(row.FirstName, AddressContact.FirstNameMaxLength, "strFirstName", row.Id, notes),
            Phone = FitContact(row.Phone1, AddressContact.PhoneMaxLength, "strPhone1", row.Id, notes),
            Mobile = FitContact(row.Phone2, AddressContact.PhoneMaxLength, "strPhone2", row.Id, notes),
            Fax = FitContact(row.Fax, AddressContact.PhoneMaxLength, "strFax", row.Id, notes),
            Email = FitContact(row.Email, AddressContact.EmailMaxLength, "strEMail", row.Id, notes),
            Department = FitContact(row.Department, AddressContact.DepartmentMaxLength, "strDepartment", row.Id, notes),
            Function = FitContact(row.Remarks, AddressContact.FunctionMaxLength, "strRemarks", row.Id, notes),
            CategoryTermIds = MapTerms(row.Initials, lookups.CategoryTerms, "Kategorie der Kontaktperson (strInitials)", Key, row.Id, notes),
            IsActive = row.IsActive,
            IsMainContact = row.IsMainContactPerson,
        };

        // Die Kontaktnummer bleibt, wie sie ist; fehlt sie, vergibt die Adresse die nächste.
        int? number = row.ContactNumber is > 0 ? row.ContactNumber : null;

        var contact = row.IsDeleted
            ? address.AddRemovedContact(
                AddressContactId.New(),
                data,
                row.Id,
                number,
                ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt),
                Limit(row.Stamp.UpdatedBy))
            : address.AddContact(AddressContactId.New(), data, row.Id, number);

        contact.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
        if (row.Stamp.UpdatedAt is not null)
        {
            contact.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
        }

        return contact;
    }

    /// <summary>Speichert den Stapel und leert ihn. Schlägt das Speichern fehl, gelten alle seine Adressen als fehlgeschlagen.</summary>
    private static async Task SaveBatchAsync(
        AddressDbContext context,
        List<(AddressEntry Address, int LegacyId, int Contacts, int DeletedContacts)> batch,
        AddressImportReport report,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        if (!dryRun)
        {
            await context.Set<AddressEntry>().AddRangeAsync(batch.Select(entry => entry.Address), cancellationToken);
        }

        if (await TrySaveAsync(context, dryRun, cancellationToken) is { } failure)
        {
            report.Failed += batch.Count;
            report.Issues.Add(
                $"Stapel mit den Adressen {batch[0].LegacyId} bis {batch[^1].LegacyId} ({batch.Count} Adressen): nicht gespeichert ({failure}). " +
                "Nach der Bereinigung den Befehl wiederholen; bereits gespeicherte Stapel werden übersprungen.");
        }
        else
        {
            report.AddressesImported += batch.Count;
            report.AddressesImportedAsDeleted += batch.Count(entry => entry.Address.IsDeleted);
            report.ContactsImported += batch.Sum(entry => entry.Contacts);
            report.ContactsImportedAsDeleted += batch.Sum(entry => entry.DeletedContacts);
            report.Batches++;
        }

        batch.Clear();
    }

    /// <summary>
    /// Speichert (ausser im Probelauf) und gibt den Kontext frei. Rückgabe: <c>null</c>, wenn es
    /// gelungen ist, sonst die Art des Fehlers ohne Inhalte der Daten.
    /// </summary>
    private static async Task<string?> TrySaveAsync(AddressDbContext context, bool dryRun, CancellationToken cancellationToken)
    {
        try
        {
            if (!dryRun)
            {
                await context.SaveChangesAsync(cancellationToken);
            }

            return null;
        }
        catch (Exception exception) when (exception is DbUpdateException or DomainException)
        {
            return exception is DomainException domain
                ? $"Konflikt mit einem eindeutigen Wert, Code {domain.Code}"
                : exception.InnerException is Npgsql.PostgresException postgres
                    // Nur Fehlercode, Regel und Spalte; die Einzelheiten der Datenbank könnten Inhalte nennen.
                    ? $"Fehler der Datenbank beim Speichern (Code {postgres.SqlState}, Regel {postgres.ConstraintName ?? "–"}, Spalte {postgres.ColumnName ?? "–"}: {postgres.MessageText})"
                    : "Fehler der Datenbank beim Speichern";
        }
        finally
        {
            // Der Kontext soll nicht alle Adressen des Laufs im Speicher halten.
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Die Id des neuen Systems zu einem Schlüssel des Altsystems; 0 und leer heissen «kein Verweis».</summary>
    private static Guid? Find(IReadOnlyDictionary<int, Guid> lookup, int? legacyId, string what, int addressId, ImportNotes notes)
    {
        if (legacyId is not { } id || id <= 0)
        {
            return null;
        }

        if (lookup.TryGetValue(id, out var found))
        {
            return found;
        }

        notes.Add($"{what} {id}: im neuen System unbekannt; die Adressen wurden ohne diesen Verweis übernommen (intAddrID)", addressId);
        return null;
    }

    private static Guid? FindForContact(IReadOnlyDictionary<int, Guid> lookup, int? legacyId, int contactId, ImportNotes notes)
    {
        if (legacyId is not { } id || id <= 0)
        {
            return null;
        }

        if (lookup.TryGetValue(id, out var found))
        {
            return found;
        }

        notes.Add($"Anrede (intSalutationID) {id}: im neuen System unbekannt; die Kontaktpersonen wurden ohne Anrede übernommen (intAddrDID)", contactId);
        return null;
    }

    /// <summary>
    /// Löst die Liste <c>;12;34;</c> in die Ids der Filterbegriffe auf. Begriffe, die es im neuen
    /// System nicht gibt oder die zu einer anderen Gruppe gehören, entfallen und werden genannt.
    /// </summary>
    private static List<Guid> MapTerms(
        string? list,
        IReadOnlyDictionary<int, Guid> terms,
        string what,
        string keyName,
        int rowId,
        ImportNotes notes)
    {
        var result = new List<Guid>();
        foreach (var part in (list ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var legacyTermId))
            {
                notes.Add($"{what}: Eintrag ist keine Id eines Filterbegriffs und entfällt ({keyName})", rowId);
                continue;
            }

            if (legacyTermId <= 0)
            {
                continue;
            }

            if (terms.TryGetValue(legacyTermId, out var termId))
            {
                if (!result.Contains(termId))
                {
                    result.Add(termId);
                }
            }
            else
            {
                notes.Add($"{what}: Filterbegriff {legacyTermId} gibt es in dieser Gruppe im neuen System nicht; er entfällt ({keyName})", rowId);
            }
        }

        return result;
    }

    /// <summary>Sprache aus dem Code in <c>xst_Language</c> («de-DE» → «de»); unbekannt oder leer gilt als Deutsch.</summary>
    private static string MapLanguage(LegacyAddressRow row, ImportNotes notes)
    {
        var code = (row.LanguageCode ?? string.Empty).Trim();
        if (code.Length >= 2 && LanguageCode.IsSupported(code[..2]))
        {
            return code[..2].ToLowerInvariant();
        }

        if (row.LanguageId is > 0)
        {
            notes.Add($"Sprache (intLanguageID) {row.LanguageId}: keine der vier Sprachen; die Adressen wurden mit Deutsch übernommen (intAddrID)", row.Id);
        }

        return LanguageCode.Default.Value;
    }

    private static string Fit(string? value, int maxLength, string column, int addressId, ImportNotes notes) =>
        Cut(value, maxLength, $"tblAddress.{column}: länger als {maxLength} Zeichen, gekürzt (intAddrID)", addressId, notes);

    private static string FitContact(string? value, int maxLength, string column, int contactId, ImportNotes notes) =>
        Cut(value, maxLength, $"tblAddressContact.{column}: länger als {maxLength} Zeichen, gekürzt (intAddrDID)", contactId, notes);

    private static string Cut(string? value, int maxLength, string note, int rowId, ImportNotes notes)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length <= maxLength)
        {
            return text;
        }

        notes.Add(note, rowId);
        return text[..maxLength].TrimEnd();
    }

    private static Dictionary<int, Guid> TermsOf(IReadOnlyList<FilterTermGroup> groups, int groupNumber)
    {
        var result = new Dictionary<int, Guid>();
        foreach (var term in groups.Where(group => group.Number == groupNumber).SelectMany(group => group.Terms))
        {
            if (term.LegacyId is { } legacyId)
            {
                result.TryAdd(legacyId, term.Id.Value);
            }
        }

        return result;
    }

    private static void EnsureUnique(IEnumerable<int> ids, string column)
    {
        var seen = new HashSet<int>();
        var duplicates = ids.Where(id => !seen.Add(id)).Distinct().Order().Take(MaxIdsPerIssue).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält {column} mehrfach: {JoinIds(duplicates)}.");
        }
    }

    /// <summary>Grund einer Ablehnung ohne Texte aus den Daten: Der Bericht nennt nur alte Nummern.</summary>
    private static string Describe(DomainException exception) =>
        exception is BusinessRuleViolationException violation ? $"Regel {violation.Rule}" : $"Code {exception.Code}";

    private static string JoinIds(IEnumerable<int> ids) =>
        string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];

    /// <summary>
    /// Sammelt Hinweise je Sachverhalt, damit der Bericht bei vielen Zeilen kurz bleibt: eine
    /// Zeile je Sachverhalt mit der Anzahl und den ersten alten Ids.
    /// </summary>
    private sealed class ImportNotes
    {
        private readonly Dictionary<string, List<int>> _idsByNote = new(StringComparer.Ordinal);
        private readonly List<string> _order = [];

        public void Add(string note, int legacyId)
        {
            if (!_idsByNote.TryGetValue(note, out var ids))
            {
                ids = [];
                _idsByNote[note] = ids;
                _order.Add(note);
            }

            ids.Add(legacyId);
        }

        public void Add(string note, IEnumerable<int> legacyIds)
        {
            foreach (var legacyId in legacyIds)
            {
                Add(note, legacyId);
            }
        }

        public IEnumerable<string> ToIssues(int maxIds) =>
            _order.Select(note =>
            {
                var ids = _idsByNote[note].Distinct().Order().ToList();
                var shown = JoinIds(ids.Take(maxIds));
                var more = ids.Count > maxIds ? $" und {ids.Count - maxIds} weitere" : string.Empty;
                return $"{note}: {ids.Count} Zeilen – {shown}{more}.";
            });
    }
}
