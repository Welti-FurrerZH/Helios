using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Outbound;

namespace Helios.Modules.Tablet.Tests.Fakes;

/// <summary>
/// Ordner der Schnittstelle im Arbeitsspeicher (Entwurf 8.2) für die Tests der Pakete X3 und X4.
/// Verhält sich wie <c>FileSystemTabletFolder</c>: nie überschreiben, fehlende Datei beim Löschen ist
/// kein Fehler, «ruhend» erst nach <see cref="StableAfter"/>. Die Zeit stellt der Test über <see cref="Now"/>.
/// </summary>
public sealed class InMemoryTabletFolder : ITabletFolder
{
    private readonly Dictionary<(TabletFolderKind Folder, string Name), (byte[] Content, DateTime WrittenAt)> _files = new(new NameComparer());
    private readonly HashSet<(TabletFolderKind Folder, string Name)> _locked = new(new NameComparer());

    /// <summary>Wartezeit bis eine Datei als ruhend gilt.</summary>
    public TimeSpan StableAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Jetzt (UTC) für Schreibzeit und Ruhe.</summary>
    public DateTime Now { get; set; } = new(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc);

    /// <summary>Lässt den nächsten Aufruf scheitern (Abbruch nach einem Schritt, V6).</summary>
    public Exception? FailNext { get; set; }

    /// <summary>
    /// Ordner, die fehlen bzw. nicht erreichbar sind: Jeder Zugriff scheitert wie bei
    /// <c>FileSystemTabletFolder</c> für einen fremden Ordner mit <see cref="DirectoryNotFoundException"/>.
    /// </summary>
    public HashSet<TabletFolderKind> Missing { get; } = [];

    /// <summary>Legt eine Datei an, als hätte ein anderer sie geschrieben (z. B. XOR eine Rückdatei).</summary>
    public void Put(TabletFolderKind folder, string name, byte[] content, DateTime? writtenAt = null) =>
        _files[(folder, name)] = (content, writtenAt ?? Now);

    /// <summary>Hält eine Datei offen (XOR schreibt noch).</summary>
    public void Lock(TabletFolderKind folder, string name) => _locked.Add((folder, name));

    /// <summary>Gibt eine offene Datei frei.</summary>
    public void Unlock(TabletFolderKind folder, string name) => _locked.Remove((folder, name));

    /// <summary><c>true</c>, wenn die Datei im Ordner liegt.</summary>
    public bool Contains(TabletFolderKind folder, string name) => _files.ContainsKey((folder, name));

    /// <summary>Inhalt einer Datei oder <c>null</c>.</summary>
    public byte[]? Get(TabletFolderKind folder, string name) => _files.TryGetValue((folder, name), out var file) ? file.Content : null;

    /// <summary>Namen aller Dateien eines Ordners.</summary>
    public IReadOnlyList<string> Names(TabletFolderKind folder) =>
        _files.Keys.Where(key => key.Folder == folder).Select(key => key.Name).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<IReadOnlyList<TabletFolderEntry>> ListAsync(TabletFolderKind folder, CancellationToken cancellationToken)
    {
        ThrowIfFailing(folder);
        IReadOnlyList<TabletFolderEntry> entries = _files
            .Where(file => file.Key.Folder == folder && !file.Key.Name.Contains('/', StringComparison.Ordinal))
            .Select(file => new TabletFolderEntry(file.Key.Name, file.Value.WrittenAt, file.Value.Content.Length))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Task.FromResult(entries);
    }

    public Task WriteAtomicAsync(TabletFolderKind folder, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ThrowIfFailing(folder);
        if (_files.ContainsKey((folder, fileName)))
        {
            throw new IOException($"Die Datei {fileName} liegt bereits im Ordner.");
        }

        _files[(folder, fileName)] = (content.ToArray(), Now);
        return Task.CompletedTask;
    }

    public Task<byte[]?> TryReadStableAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken)
    {
        ThrowIfFailing(folder);
        if (!_files.TryGetValue((folder, fileName), out var file) || _locked.Contains((folder, fileName)) || Now - file.WrittenAt < StableAfter)
        {
            return Task.FromResult<byte[]?>(null);
        }

        return Task.FromResult<byte[]?>(file.Content.ToArray());
    }

    public Task MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken)
    {
        ThrowIfFailing(from, to);
        if (!_files.TryGetValue((from, fileName), out var file))
        {
            throw new FileNotFoundException("Die Datei fehlt.", fileName);
        }

        var target = targetName.Replace('\\', '/');
        if (_files.ContainsKey((to, target)))
        {
            throw new IOException($"Die Datei {targetName} liegt bereits im Ziel.");
        }

        _files.Remove((from, fileName));
        _files[(to, target)] = file;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken)
    {
        ThrowIfFailing(folder);
        _files.Remove((folder, fileName));
        return Task.CompletedTask;
    }

    private void ThrowIfFailing(params TabletFolderKind[] folders)
    {
        if (FailNext is { } failure)
        {
            FailNext = null;
            throw failure;
        }

        foreach (var folder in folders.Where(Missing.Contains))
        {
            throw new DirectoryNotFoundException($"Der Ordner {folder} fehlt (Test).");
        }
    }

    private sealed class NameComparer : IEqualityComparer<(TabletFolderKind Folder, string Name)>
    {
        public bool Equals((TabletFolderKind Folder, string Name) x, (TabletFolderKind Folder, string Name) y) =>
            x.Folder == y.Folder && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((TabletFolderKind Folder, string Name) obj) =>
            HashCode.Combine(obj.Folder, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
    }
}
