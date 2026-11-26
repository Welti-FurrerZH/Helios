using Helios.Shared.Application.Printing;
using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace Helios.Shared.Printing.Fonts;

/// <summary>
/// Verzeichnis der Schriften für den Druck und zugleich die Auskunft für die PDF-Bibliothek,
/// welche Datei zu einer Schrift gehört.
/// </summary>
/// <remarks>
/// <para>
/// Quellen, in dieser Rangfolge: die Schriftordner aus der Einstellung
/// <c>Helios:Printing:FontDirectory</c> (mit Unterordnern), unter Windows die Systemschriften
/// (<c>%WINDIR%\Fonts</c> und die Schriften des Benutzers), auf anderen Systemen die üblichen
/// Schriftordner. Gelesen werden TrueType-Dateien; die Ordner werden beim ersten Druck einmal
/// durchsucht.
/// </para>
/// <para>
/// Eine unbekannte Schrift fällt auf die Vorgabe zurück (<see cref="DefaultFamily"/>, sonst die
/// erste vorhandene aus <see cref="FallbackFamilies"/>, sonst irgendeine vorhandene), statt den
/// Druck abzubrechen. Fehlt einer Familie der fette oder kursive Schnitt, wird er aus dem
/// vorhandenen Schnitt nachgebildet.
/// </para>
/// </remarks>
internal sealed class PrintFontCatalog : IFontResolver
{
    /// <summary>Die Vorgabe der Druckgrundlage.</summary>
    public const string DefaultFamily = "Arial";

    /// <summary>Ersatz, wenn auch die Vorgabe fehlt (etwa unter Linux): zuerst die metrisch gleichen Schriften.</summary>
    internal static readonly string[] FallbackFamilies =
    [
        DefaultFamily, "Liberation Sans", "Arimo", "Helvetica", "Nimbus Sans", "DejaVu Sans", "Noto Sans",
        "Segoe UI", "Calibri", "Verdana", "Tahoma",
    ];

    private const int MaxFilesPerDirectory = 20_000;
    private const int MaxDirectoryDepth = 6;

    private static readonly Lock InstallGate = new();

    private readonly Lock _gate = new();
    private readonly bool _includeSystemFonts;
    private readonly List<string> _directories = [];
    private volatile Dictionary<string, FontFamilyFaces>? _families;

    /// <summary>Verzeichnis mit eigenen Ordnern; für Tests.</summary>
    /// <param name="includeSystemFonts">Auch die Schriften des Betriebssystems lesen.</param>
    /// <param name="directories">Zusätzliche Schriftordner.</param>
    internal PrintFontCatalog(bool includeSystemFonts, params string[] directories)
    {
        _includeSystemFonts = includeSystemFonts;
        foreach (var directory in directories)
        {
            AddDirectory(directory);
        }
    }

    /// <summary>Das eine Verzeichnis der Anwendung; die PDF-Bibliothek kennt genau eine Auskunft je Prozess.</summary>
    public static PrintFontCatalog Shared { get; } = new(includeSystemFonts: true);

    /// <summary>
    /// Meldet <see cref="Shared"/> bei der PDF-Bibliothek an. Mehrfacher Aufruf ist erlaubt. Hat
    /// die Anwendung bereits eine andere Auskunft gesetzt, bleibt diese bestehen.
    /// </summary>
    public static void Install()
    {
        if (ReferenceEquals(GlobalFontSettings.FontResolver, Shared))
        {
            return;
        }

        lock (InstallGate)
        {
            if (GlobalFontSettings.FontResolver is null)
            {
                GlobalFontSettings.FontResolver = Shared;
            }
        }
    }

    /// <summary>Nimmt einen Schriftordner auf (mit Unterordnern). Ein leerer oder fehlender Ordner wird übergangen.</summary>
    public void AddDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        string full;
        try
        {
            full = Path.GetFullPath(directory.Trim());
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return;
        }

        lock (_gate)
        {
            if (_directories.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            _directories.Add(full);
            _families = null;
        }
    }

    /// <summary>Die bekannten Familien, nach Name geordnet.</summary>
    public IReadOnlyList<string> Families =>
        Load().Values.Select(family => family.Name).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Wahr, wenn die Familie vorhanden ist (Gross- und Kleinschreibung zählen nicht).</summary>
    public bool Contains(string? family) =>
        !string.IsNullOrWhiteSpace(family) && Load().ContainsKey(family.Trim());

    /// <summary>
    /// Die Familie, mit der gedruckt wird: die gewünschte, wenn sie vorhanden ist, sonst der Ersatz.
    /// </summary>
    /// <exception cref="PrintDocumentException">Es ist gar keine Schrift vorhanden.</exception>
    public string ResolveFamily(string? requested)
    {
        var families = Load();
        if (!string.IsNullOrWhiteSpace(requested) && families.TryGetValue(requested.Trim(), out var wanted))
        {
            return wanted.Name;
        }

        return Fallback(families)?.Name
            ?? throw new PrintDocumentException(
                "Für den Druck ist keine Schrift vorhanden. Unter Windows werden die Systemschriften benutzt; "
                + "auf anderen Systemen muss die Einstellung «Helios:Printing:FontDirectory» auf einen Ordner mit "
                + "Schriftdateien (.ttf) zeigen, zum Beispiel Arial oder Liberation Sans.");
    }

    /// <inheritdoc />
    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        var families = Load();
        if (string.IsNullOrWhiteSpace(familyName) || !families.TryGetValue(familyName.Trim(), out var family))
        {
            family = Fallback(families);
        }

        if (family is null)
        {
            return null;
        }

        var face = family.Pick(bold, italic, out var simulateBold, out var simulateItalic);
        var simulations = (simulateBold, simulateItalic) switch
        {
            (true, true) => XStyleSimulations.BoldItalicSimulation,
            (true, false) => XStyleSimulations.BoldSimulation,
            (false, true) => XStyleSimulations.ItalicSimulation,
            _ => XStyleSimulations.None,
        };
        return new FontResolverInfo(face.Path, simulations);
    }

    /// <inheritdoc />
    public byte[]? GetFont(string faceName)
    {
        try
        {
            return File.ReadAllBytes(faceName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static FontFamilyFaces? Fallback(Dictionary<string, FontFamilyFaces> families)
    {
        foreach (var name in FallbackFamilies)
        {
            if (families.TryGetValue(name, out var family))
            {
                return family;
            }
        }

        // Irgendeine, aber immer dieselbe: die erste nach Name, die einen normalen Schnitt hat.
        return families.Values
            .OrderBy(family => family.Regular is null ? 1 : 0)
            .ThenBy(family => family.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private Dictionary<string, FontFamilyFaces> Load()
    {
        var families = _families;
        if (families is not null)
        {
            return families;
        }

        lock (_gate)
        {
            if (_families is not null)
            {
                return _families;
            }

            families = new Dictionary<string, FontFamilyFaces>(StringComparer.OrdinalIgnoreCase);
            foreach (var directory in _directories)
            {
                Scan(directory, recursive: true, families);
            }

            if (_includeSystemFonts)
            {
                foreach (var (directory, recursive) in SystemFontDirectories())
                {
                    Scan(directory, recursive, families);
                }
            }

            _families = families;
            return families;
        }
    }

    private static IEnumerable<(string Directory, bool Recursive)> SystemFontDirectories()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return (Environment.GetFolderPath(Environment.SpecialFolder.Fonts), false);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                yield return (Path.Combine(local, "Microsoft", "Windows", "Fonts"), false);
            }

            yield break;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            yield return ("/Library/Fonts", true);
            yield return ("/System/Library/Fonts", true);
            if (!string.IsNullOrEmpty(home))
            {
                yield return (Path.Combine(home, "Library", "Fonts"), true);
            }

            yield break;
        }

        yield return ("/usr/share/fonts", true);
        yield return ("/usr/local/share/fonts", true);
        if (!string.IsNullOrEmpty(home))
        {
            yield return (Path.Combine(home, ".fonts"), true);
            yield return (Path.Combine(home, ".local", "share", "fonts"), true);
        }
    }

    /// <summary>Liest die Schriften eines Ordners. Was bereits bekannt ist, bleibt: Frühere Ordner haben Vorrang.</summary>
    private static void Scan(string directory, bool recursive, Dictionary<string, FontFamilyFaces> families)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = recursive,
            MaxRecursionDepth = MaxDirectoryDepth,
            ReturnSpecialDirectories = false,
        };

        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            // Feste Reihenfolge, damit bei doppelten Schnitten immer dieselbe Datei gewinnt.
            var files = Directory.EnumerateFiles(directory, "*", options)
                .Where(static file => file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                .Take(MaxFilesPerDirectory)
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var face = FontFileReader.TryRead(file);
                if (face is null)
                {
                    continue;
                }

                if (!families.TryGetValue(face.Family, out var family))
                {
                    family = new FontFamilyFaces(face.Family);
                    families.Add(face.Family, family);
                }

                family.Add(face);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Ein Ordner, der sich nicht lesen lässt, trägt keine Schriften bei.
        }
    }

    /// <summary>Die bis zu vier Schnitte einer Familie.</summary>
    private sealed class FontFamilyFaces(string name)
    {
        public string Name { get; } = name;

        public FontFace? Regular { get; private set; }

        public FontFace? Bold { get; private set; }

        public FontFace? Italic { get; private set; }

        public FontFace? BoldItalic { get; private set; }

        public void Add(FontFace face)
        {
            switch (face.Bold, face.Italic)
            {
                case (false, false):
                    Regular ??= face;
                    break;
                case (true, false):
                    Bold ??= face;
                    break;
                case (false, true):
                    Italic ??= face;
                    break;
                default:
                    BoldItalic ??= face;
                    break;
            }
        }

        /// <summary>Der passende Schnitt; fehlt er, der nächstliegende, und was nachzubilden ist.</summary>
        public FontFace Pick(bool bold, bool italic, out bool simulateBold, out bool simulateItalic)
        {
            simulateBold = false;
            simulateItalic = false;
            var exact = (bold, italic) switch
            {
                (false, false) => Regular,
                (true, false) => Bold,
                (false, true) => Italic,
                _ => BoldItalic,
            };
            if (exact is not null)
            {
                return exact;
            }

            if (bold && italic)
            {
                if (Bold is not null)
                {
                    simulateItalic = true;
                    return Bold;
                }

                if (Italic is not null)
                {
                    simulateBold = true;
                    return Italic;
                }
            }

            if (Regular is not null)
            {
                simulateBold = bold;
                simulateItalic = italic;
                return Regular;
            }

            // Kein normaler Schnitt: nehmen, was da ist, ohne etwas nachzubilden.
            return Bold ?? Italic ?? BoldItalic!;
        }
    }
}
