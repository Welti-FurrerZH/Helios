using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Helios.Modules.Tablet.Application.Common;

namespace Helios.Modules.Tablet.Infrastructure.Share;

/// <summary>
/// Verbindung zur Netzablage mit dem Dienstkonto der Firma (Reg. C-072). Ist in
/// <see cref="TabletOptions.ShareUserName"/> ein Konto gesetzt, verbindet sich Helios vor jedem
/// Zugriff auf einen UNC-Pfad mit diesem Konto; ohne Konto oder bei einem lokalen Pfad hat der Aufruf
/// keine Wirkung (dann gilt das Konto des Prozesses). Tests ersetzen die Schnittstelle; sie laufen
/// ohne Netz.
/// </summary>
public interface IShareConnector
{
    /// <summary><c>true</c>, wenn ein Dienstkonto gesetzt ist.</summary>
    bool HasAccount { get; }

    /// <summary>
    /// Verbindet die Freigabe von <paramref name="path"/> (z. B. <c>\\server\transfer</c>) mit dem
    /// Dienstkonto. Die Verbindung gilt bis zum <c>DisposeAsync</c> der Rückgabe.
    /// </summary>
    /// <exception cref="TabletShareException">Windows lehnt die Verbindung ab; die Meldung nennt nur den Fehlercode, nie Konto oder Passwort.</exception>
    Task<IAsyncDisposable> ConnectAsync(string path, CancellationToken cancellationToken);
}

/// <summary>Die Verbindung zur Ablage ist gescheitert.</summary>
public sealed class TabletShareException : IOException
{
    /// <summary>Erzeugt die Ausnahme mit dem Windows-Fehlercode.</summary>
    public TabletShareException(int errorCode, string message)
        : base(message)
    {
        NativeErrorCode = errorCode;
    }

    /// <summary>Erzeugt die Ausnahme.</summary>
    public TabletShareException()
    {
    }

    /// <summary>Erzeugt die Ausnahme mit Meldung.</summary>
    public TabletShareException(string message)
        : base(message)
    {
    }

    /// <summary>Erzeugt die Ausnahme mit Meldung und innerer Ausnahme.</summary>
    public TabletShareException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Fehlercode von <c>WNetAddConnection2</c>.</summary>
    public int NativeErrorCode { get; }
}

/// <summary>Aufrufe der Windows-Netzwerkfunktionen (in Tests ersetzt).</summary>
internal interface IWindowsNetworkApi
{
    /// <summary><c>WNetAddConnection2</c> ohne Laufwerksbuchstaben; Rückgabe: Fehlercode, 0 bei Erfolg.</summary>
    int AddConnection(string remoteName, string userName, string password);

    /// <summary><c>WNetCancelConnection2</c>; Rückgabe: Fehlercode, 0 bei Erfolg.</summary>
    int CancelConnection(string remoteName);
}

/// <summary>
/// Umsetzung über <c>WNetAddConnection2</c> und <c>WNetCancelConnection2</c> (<c>mpr.dll</c>, P/Invoke,
/// ohne zusätzliches Paket). Die Verbindungen werden je Freigabe gezählt: Die erste Nutzung verbindet,
/// die letzte Freigabe trennt. Konto und Passwort erscheinen in keiner Meldung.
/// </summary>
internal sealed class WindowsShareConnector : IShareConnector, IDisposable
{
    private readonly TabletOptions _options;
    private readonly IWindowsNetworkApi? _api;
    private readonly Dictionary<string, int> _uses = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WindowsShareConnector(TabletOptions options)
        : this(options, CreateApi())
    {
    }

    internal WindowsShareConnector(TabletOptions options, IWindowsNetworkApi? api)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _api = api;
    }

    public bool HasAccount => _options.HasShareAccount;

    public async Task<IAsyncDisposable> ConnectAsync(string path, CancellationToken cancellationToken)
    {
        if (!HasAccount || !TryGetShareRoot(path, out var root))
        {
            return NoConnection.Instance;
        }

        if (_api is null)
        {
            throw new PlatformNotSupportedException("Das Dienstkonto für die Ablage wird nur unter Windows unterstützt.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Dieselbe Freigabe in anderer Schreibweise nutzt die bestehende Verbindung.
            root = _uses.Keys.FirstOrDefault(key => string.Equals(key, root, StringComparison.OrdinalIgnoreCase)) ?? root;
            if (_uses.TryGetValue(root, out var count) && count > 0)
            {
                _uses[root] = count + 1;
            }
            else
            {
                var code = _api.AddConnection(root, _options.ShareUserName, _options.SharePassword);
                if (code != 0)
                {
                    throw new TabletShareException(code, Describe(code));
                }

                _uses[root] = 1;
            }
        }
        finally
        {
            _gate.Release();
        }

        return new Connection(this, root);
    }

    public void Dispose()
    {
        if (_api is not null)
        {
            foreach (var root in _uses.Keys.ToList())
            {
                _ = _api.CancelConnection(root);
            }
        }

        _uses.Clear();
        _gate.Dispose();
    }

    /// <summary>
    /// Die Freigabe eines UNC-Pfads: <c>\\server\freigabe</c>. Lokale Pfade und Geräte-Pfade
    /// (<c>\\?\</c>, <c>\\.\</c>) haben keine.
    /// </summary>
    internal static bool TryGetShareRoot(string? path, out string root)
    {
        root = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var normalized = path.Trim().Replace('/', '\\');
        if (!normalized.StartsWith(@"\\", StringComparison.Ordinal)
            || normalized.StartsWith(@"\\?\", StringComparison.Ordinal)
            || normalized.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = normalized[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        root = string.Concat(@"\\", parts[0], @"\", parts[1]);
        return true;
    }

    /// <summary>Meldung zu einem Fehlercode, ohne Konto und Passwort.</summary>
    internal static string Describe(int code)
    {
        var reason = code switch
        {
            5 => "Zugriff verweigert",
            53 => "Netzwerkpfad nicht gefunden",
            67 => "Freigabe nicht gefunden",
            86 => "Passwort falsch",
            1219 => "die Ablage ist bereits mit einem anderen Konto verbunden",
            1311 => "kein Anmeldeserver erreichbar",
            1326 => "Anmeldung abgelehnt (Konto oder Passwort)",
            1909 => "Konto gesperrt",
            2202 => "Benutzername ungültig",
            _ => "unbekannter Grund",
        };
        return $"Die Verbindung zur Ablage ist gescheitert: {reason} (Windows-Fehler {code}).";
    }

    private static IWindowsNetworkApi? CreateApi()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsNetworkApi();
        }

        return null;
    }

    private async ValueTask ReleaseAsync(string root)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_uses.TryGetValue(root, out var count))
            {
                return;
            }

            if (count > 1)
            {
                _uses[root] = count - 1;
                return;
            }

            _uses.Remove(root);
            _ = _api?.CancelConnection(root);
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed class Connection(WindowsShareConnector owner, string root) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync() =>
            Interlocked.Exchange(ref _released, 1) == 0 ? owner.ReleaseAsync(root) : ValueTask.CompletedTask;
    }

    private sealed class NoConnection : IAsyncDisposable
    {
        public static NoConnection Instance { get; } = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Die Windows-Funktionen der Netzwerkverbindung.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsNetworkApi : IWindowsNetworkApi
{
    private const int ResourceTypeDisk = 1;

    public int AddConnection(string remoteName, string userName, string password)
    {
        var resource = new NativeMethods.NetResource { Type = ResourceTypeDisk, RemoteName = remoteName };
        return NativeMethods.WNetAddConnection2(resource, password, userName, 0);
    }

    public int CancelConnection(string remoteName) => NativeMethods.WNetCancelConnection2(remoteName, 0, false);

    private static class NativeMethods
    {
        [DllImport("mpr.dll", EntryPoint = "WNetAddConnection2W", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WNetAddConnection2(NetResource netResource, string? password, string? userName, int flags);

        [DllImport("mpr.dll", EntryPoint = "WNetCancelConnection2W", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WNetCancelConnection2(string name, int flags, [MarshalAs(UnmanagedType.Bool)] bool force);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal sealed class NetResource
        {
            public int Scope;
            public int Type;
            public int DisplayType;
            public int Usage;
            public string? LocalName;
            public string? RemoteName;
            public string? Comment;
            public string? Provider;
        }
    }
}
