using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblUserReplacement</c>, wie sie der Export liefert.</summary>
/// <param name="UserId"><c>intUserID</c>: der Stellvertreter oder Gruppenleiter; 0, wenn leer.</param>
/// <param name="RepresentedUserId"><c>intReplacementUserID</c>: der vertretene Benutzer; 0, wenn leer.</param>
public sealed record LegacyUserReplacementRow(int Id, int UserId, int RepresentedUserId, bool IsDeleted, LegacyStamp Stamp);

/// <summary>Bericht der Übernahme der Stellvertretungen. Er nennt nur Alt-Schlüssel, nie Namen.</summary>
public sealed class ReplacementImportReport
{
    public string Table { get; init; } = ReplacementImport.Table;

    public bool DryRun { get; init; }

    /// <summary>Zeilen der Quelldatei.</summary>
    public int Read { get; set; }

    public int Imported { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen (erkannt am Alt-Schlüssel).</summary>
    public int AlreadyPresent { get; set; }

    public int Skipped => SkippedByReason.Values.Sum(list => list.Count);

    public int Failed { get; set; }

    /// <summary>Nicht übernommene Zeilen je Grund, mit den Alt-Schlüsseln aus <c>intUserReplacementID</c>.</summary>
    public SortedDictionary<string, LegacyIdList> SkippedByReason { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Übernommene Zeilen dieses Laufs, bei denen mindestens einer der beiden Benutzer keiner
    /// Firma (mehr) zugeordnet ist (früherer Benutzer), mit den Alt-Schlüsseln aus
    /// <c>intUserReplacementID</c>. In <see cref="Imported"/> mitgezählt.
    /// </summary>
    public LegacyIdList ImportedWithFormerUser { get; } = new();

    public List<string> Issues { get; } = [];

    public void Skip(string reason, int legacyId)
    {
        if (!SkippedByReason.TryGetValue(reason, out var list))
        {
            list = new LegacyIdList();
            SkippedByReason[reason] = list;
        }

        list.LegacyIds.Add(legacyId.ToString(CultureInfo.InvariantCulture));
    }

    public string Summary() =>
        $"{Table}: {Read} Quellzeilen, {Imported} übernommen (davon {ImportedWithFormerUser.Count} mit früherem Benutzer), " +
        $"{AlreadyPresent} bereits vorhanden, " +
        $"{Skipped} übersprungen, {Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>
/// Übernimmt die Stellvertretungen aus <c>tblUserReplacement</c> (Maske «Benutzer
/// Stellvertreter / Gruppenleiter»).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen wird die Datei <c>tblUserReplacement.json</c> aus dem Export-Ordner; sie entsteht
/// aus <c>exports/replacements.tblUserReplacement.sql</c>. Eine Altdatenbank wird nicht gelesen.
/// Vorher muss <c>identity</c> gelaufen sein: beide Benutzer einer Zeile werden über
/// <c>User.LegacyId</c> gefunden.
/// </para>
/// <para>
/// Der Lauf ist wiederholbar: eine Zeile, deren Alt-Schlüssel in der Firma schon vorhanden
/// ist (auch gelöscht), wird nicht noch einmal angelegt. Nicht übernommen und je Grund
/// gezählt werden: im Altsystem gelöschte Zeilen, Zeilen ohne Benutzer, Selbstverweise,
/// Zeilen, deren Benutzer nicht übernommen, im neuen System gelöscht oder nur einer anderen
/// Firma zugeordnet ist, und doppelte Paare (die Zeile mit dem kleinsten Alt-Schlüssel gewinnt).
/// </para>
/// <para>
/// Frühere Benutzer (Entscheid des Auftraggebers, C-014): Ein Benutzer, der keiner Firma (mehr)
/// zugeordnet ist, darf auf beiden Seiten stehen; die Vorgänge früherer Mitarbeitender bleiben
/// für ihre Stellvertreter sichtbar. Diese Zeilen werden übernommen und eigens gezählt. Hat ein
/// früherer Lauf sie ausgelassen, holt ein erneuter Lauf sie nach. In der Maske erscheinen sie
/// als «früherer Benutzer»; neu anlegen lässt sich eine Stellvertretung weiterhin nur für
/// Benutzer der Firma.
/// </para>
/// </remarks>
public static class ReplacementImport
{
    /// <summary>Name des Befehls auf der Kommandozeile.</summary>
    public const string Command = "replacements";

    public const string Table = "tblUserReplacement";

    public const string FileName = "tblUserReplacement.json";

    public const string DeletedInLegacy = "im Altsystem gelöscht (dbStatus = D)";
    public const string UserMissing = "ohne Benutzer (intUserID leer oder 0)";
    public const string RepresentedUserMissing = "ohne vertretenen Benutzer (intReplacementUserID leer oder 0)";
    public const string SelfReference = "Selbstverweis (Benutzer vertritt sich selbst)";
    public const string UserNotImported = "Benutzer nicht übernommen (im Altsystem gelöscht oder unbekannt)";
    public const string RepresentedUserNotImported = "vertretener Benutzer nicht übernommen (im Altsystem gelöscht oder unbekannt)";
    public const string UserDeletedHere = "Benutzer im neuen System gelöscht";
    public const string RepresentedUserDeletedHere = "vertretener Benutzer im neuen System gelöscht";
    public const string UserInOtherCompany = "Benutzer nur einer anderen Firma zugeordnet";
    public const string RepresentedUserInOtherCompany = "vertretener Benutzer nur einer anderen Firma zugeordnet";
    public const string DuplicatePair = "Paar doppelt (Zeile mit kleinerem Alt-Schlüssel gewinnt)";

    private const int AuditNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,

        // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>Führt die Übernahme aus und liefert den Exit-Code: 0 in Ordnung, 1 Abbruch, 2 Zeilen fehlgeschlagen.</summary>
    /// <param name="services">Dienste des laufenden Bereichs; aufgelöst wird <see cref="SystemAdminDbContext"/>.</param>
    /// <param name="exportDirectory">Ordner mit <c>tblUserReplacement.json</c>.</param>
    /// <param name="tenantId">Id der Firma im neuen System.</param>
    /// <param name="dryRun">Probelauf: alles prüfen und zählen, nichts speichern.</param>
    /// <param name="reportPath">Datei für den Bericht (JSON) oder <c>null</c>, wenn keiner geschrieben wird.</param>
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

        ReplacementImportReport report;
        try
        {
            var rows = ReadFile(Path.Combine(exportDirectory, FileName));
            var context = services.GetRequiredService<SystemAdminDbContext>();
            report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt oder ist unlesbar, Firma fehlt usw.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message).ConfigureAwait(false);
            return 1;
        }
        catch (DomainException exception)
        {
            // Beim Speichern abgelehnt (z. B. eindeutiger Index): nichts wurde übernommen.
            await Console.Error.WriteLineAsync("Abbruch beim Speichern: " + exception.Message).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine(report.Summary());
        foreach (var (reason, list) in report.SkippedByReason)
        {
            Console.WriteLine($"  - übersprungen, {reason}: {list.Count}");
        }

        if (report.ImportedWithFormerUser.Count > 0)
        {
            Console.WriteLine(
                $"  + übernommen mit früherem Benutzer (keiner Firma mehr zugeordnet): {report.ImportedWithFormerUser.Count} " +
                "(Alt-Schlüssel im Bericht)");
        }

        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is not null)
        {
            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, ReportJsonOptions), cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Liest die exportierte Datei: ein JSON-Array flacher Objekte.</summary>
    public static IReadOnlyList<LegacyUserReplacementRow> ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        var bytes = File.ReadAllBytes(path);
        ReadOnlyMemory<byte> json = bytes.AsSpan().StartsWith("﻿"u8) ? bytes.AsMemory(3) : bytes;
        return Parse(json);
    }

    /// <summary>Liest die Zeilen aus dem Inhalt der exportierten Datei (UTF-8, ohne Byte-Order-Mark).</summary>
    public static IReadOnlyList<LegacyUserReplacementRow> Parse(ReadOnlyMemory<byte> json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{FileName}' ist kein gültiges JSON: {exception.Message}", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Die Datei '{FileName}' muss ein JSON-Array enthalten.");
            }

            var rows = new List<LegacyUserReplacementRow>();
            var seen = new HashSet<int>();
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                index++;
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Die Datei '{FileName}', Eintrag {index}: erwartet wird ein Objekt.");
                }

                LegacyUserReplacementRow row;
                try
                {
                    row = new LegacyUserReplacementRow(
                        LegacyJson.ReadRequiredInt(element, "intUserReplacementID"),
                        LegacyJson.ReadInt(element, "intUserID") ?? 0,
                        LegacyJson.ReadInt(element, "intReplacementUserID") ?? 0,
                        LegacyJson.ReadIsDeleted(element),
                        LegacyJson.ReadStamp(element));
                }
                catch (FormatException exception)
                {
                    throw new InvalidDataException($"Die Datei '{FileName}', Eintrag {index}: {exception.Message}", exception);
                }

                if (!seen.Add(row.Id))
                {
                    throw new InvalidDataException($"Die Datei '{FileName}' enthält intUserReplacementID {row.Id} mehrfach.");
                }

                rows.Add(row);
            }

            return rows;
        }
    }

    /// <summary>Prüft und übernimmt die Zeilen. Gespeichert wird am Ende in einem Schritt, im Probelauf gar nicht.</summary>
    public static async Task<ReplacementImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyUserReplacementRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new ReplacementImportReport { DryRun = dryRun, Read = rows.Count };

        var companyIds = await context.Companies
            .IgnoreQueryFilters()
            .Where(company => !company.IsDeleted)
            .Select(company => company.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!companyIds.Any(id => id.Value == tenantId))
        {
            throw new InvalidDataException($"Die Firma mit der Id {tenantId} gibt es im neuen System nicht. Zuerst 'identity' ausführen.");
        }

        // Benutzer stehen über allen Firmen. Gelöschte werden mitgelesen, damit der Bericht den Grund nennen kann.
        var users = (await context.Users
                .IgnoreQueryFilters()
                .Where(user => user.LegacyId != null)
                .Select(user => new { user.Id, LegacyId = user.LegacyId!.Value, user.IsDeleted })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(user => user.LegacyId, user => (user.Id, user.IsDeleted));

        // Zur Firma gehört, wer eine nicht gelöschte Zuordnung hat. Benutzer anderer Firmen
        // derselben Altdatenbank dürfen in dieser Firma auf keiner Seite stehen. Wer gar keiner
        // Firma (mehr) zugeordnet ist, ist ein früherer Benutzer und wird übernommen.
        var memberships = await context.Memberships
            .IgnoreQueryFilters()
            .Where(membership => !membership.IsDeleted)
            .Select(membership => new { membership.UserId, membership.TenantId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var members = memberships.Where(entry => entry.TenantId == tenantId).Select(entry => entry.UserId).ToHashSet();
        var membersElsewhere = memberships
            .Where(entry => entry.TenantId != tenantId && !members.Contains(entry.UserId))
            .Select(entry => entry.UserId)
            .ToHashSet();

        // Alle Stellvertretungen der Firma, auch gelöschte: ihr Alt-Schlüssel bleibt vergeben.
        var existing = await context.Set<UserReplacement>()
            .IgnoreQueryFilters()
            .Where(replacement => replacement.TenantId == tenantId)
            .Select(replacement => new { replacement.LegacyId, replacement.UserId, replacement.RepresentedUserId, replacement.IsDeleted })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var knownLegacyIds = existing.Where(entry => entry.LegacyId is not null).Select(entry => entry.LegacyId!.Value).ToHashSet();

        // Dasselbe Paar kommt unter den nicht gelöschten Zeilen einer Firma nur einmal vor.
        var pairs = existing.Where(entry => !entry.IsDeleted).Select(entry => (entry.UserId, entry.RepresentedUserId)).ToHashSet();

        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (knownLegacyIds.Contains(row.Id))
            {
                report.AlreadyPresent++;
                continue;
            }

            if (Reject(row, users, membersElsewhere) is { } reason)
            {
                report.Skip(reason, row.Id);
                continue;
            }

            var userId = users[row.UserId].Id;
            var representedUserId = users[row.RepresentedUserId].Id;
            if (!pairs.Add((userId, representedUserId)))
            {
                report.Skip(DuplicatePair, row.Id);
                continue;
            }

            UserReplacement replacement;
            try
            {
                replacement = UserReplacement.Create(UserReplacementId.New(), userId, representedUserId, row.Id);
            }
            catch (DomainException exception)
            {
                pairs.Remove((userId, representedUserId));
                report.Failed++;
                report.Issues.Add($"Stellvertretung {row.Id}: {exception.Message}");
                continue;
            }

            replacement.SetTenant(tenantId);
            replacement.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                replacement.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            await context.Set<UserReplacement>().AddAsync(replacement, cancellationToken).ConfigureAwait(false);
            report.Imported++;

            // Mindestens eine Seite ist keiner Firma (mehr) zugeordnet: früherer Benutzer.
            if (!members.Contains(userId) || !members.Contains(representedUserId))
            {
                report.ImportedWithFormerUser.LegacyIds.Add(row.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return report;
    }

    /// <summary>Grund, aus dem die Zeile nicht übernommen wird, oder <c>null</c>.</summary>
    private static string? Reject(
        LegacyUserReplacementRow row,
        Dictionary<int, (UserId Id, bool IsDeleted)> users,
        HashSet<UserId> membersElsewhere)
    {
        if (row.IsDeleted)
        {
            return DeletedInLegacy;
        }

        if (row.UserId <= 0)
        {
            return UserMissing;
        }

        if (row.RepresentedUserId <= 0)
        {
            return RepresentedUserMissing;
        }

        if (row.UserId == row.RepresentedUserId)
        {
            return SelfReference;
        }

        if (!users.TryGetValue(row.UserId, out var user))
        {
            return UserNotImported;
        }

        if (!users.TryGetValue(row.RepresentedUserId, out var represented))
        {
            return RepresentedUserNotImported;
        }

        if (user.IsDeleted)
        {
            return UserDeletedHere;
        }

        if (represented.IsDeleted)
        {
            return RepresentedUserDeletedHere;
        }

        // Ohne Zuordnung zu irgendeiner Firma (früherer Benutzer) wird die Zeile übernommen;
        // abgelehnt wird nur, wer ausschliesslich einer anderen Firma zugeordnet ist.
        if (membersElsewhere.Contains(user.Id))
        {
            return UserInOtherCompany;
        }

        return membersElsewhere.Contains(represented.Id) ? RepresentedUserInOtherCompany : null;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
