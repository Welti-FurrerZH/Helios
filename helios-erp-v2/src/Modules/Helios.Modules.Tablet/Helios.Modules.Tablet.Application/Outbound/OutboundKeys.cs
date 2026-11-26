using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Keys;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>Löst die Schlüssel der Dateien auf (XR-15).</summary>
public interface IOutboundKeyResolver
{
    /// <summary>Schlüssel je Sache einer Art.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ResolveAsync(int kind, IReadOnlyList<OutboundKeyRequest> requests, CancellationToken cancellationToken);
}

/// <summary>
/// Schlüssel aus <c>tablet.external_keys</c>; fehlt einer, wird er angelegt (alter Schlüssel, sonst
/// Zähler) und mit dem nächsten Speichern geschrieben (5.2 Schritt 4).
/// </summary>
public sealed class StoredOutboundKeyResolver(IExternalKeys keys) : IOutboundKeyResolver
{
    /// <summary>Höchstzahl Sachen je Aufruf von <see cref="IExternalKeys.ResolveManyAsync"/>.</summary>
    public const int ChunkSize = 200;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, int>> ResolveAsync(int kind, IReadOnlyList<OutboundKeyRequest> requests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var result = new Dictionary<Guid, int>();
        foreach (var chunk in requests.Where(request => request.EntityId != Guid.Empty).DistinctBy(request => request.EntityId).Chunk(ChunkSize))
        {
            var resolved = await keys.ResolveManyAsync(kind, chunk.Select(request => (request.EntityId, request.LegacyId)).ToList(), cancellationToken);
            foreach (var (entityId, key) in resolved)
            {
                result[entityId] = key;
            }
        }

        return result;
    }
}

/// <summary>Liest gespeicherte Schlüssel, ohne etwas anzulegen (Probelauf).</summary>
public interface IExternalKeyLookup
{
    /// <summary>Die gespeicherten Schlüssel der Sachen einer Art (höchstens 200 je Aufruf); Sachen ohne Eintrag fehlen.</summary>
    Task<IReadOnlyDictionary<Guid, int>> FindKeysAsync(int kind, IReadOnlyList<Guid> entityIds, CancellationToken cancellationToken);
}

/// <summary>
/// Nur lesend, für den Probelauf: der gespeicherte Schlüssel, sonst der alte, sonst ein vorläufiger
/// Wert ab dem Stand des Zählers. Legt nichts an und zählt keinen Zähler weiter: Sonst vergäbe der
/// Probelauf vor dem Stichtag dauerhafte Schlüssel im Bereich, den XS:Dispo bis dahin weiter vergibt.
/// Ohne Zähler bzw. ausserhalb des Bereichs scheitert er wie <see cref="StoredOutboundKeyResolver"/>,
/// damit der Probelauf dieselben Ablehnungen zeigt. Vorläufige Werte gelten je Instanz (ein Scope).
/// </summary>
public sealed class PreviewOutboundKeyResolver(IExternalKeys keys, IExternalKeyLookup lookup) : IOutboundKeyResolver
{
    private readonly Dictionary<(int Kind, Guid EntityId), int> _provisional = [];
    private readonly Dictionary<int, int> _next = [];
    private IReadOnlyDictionary<int, int>? _counters;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, int>> ResolveAsync(int kind, IReadOnlyList<OutboundKeyRequest> requests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var result = new Dictionary<Guid, int>();
        foreach (var chunk in requests.Where(request => request.EntityId != Guid.Empty).DistinctBy(request => request.EntityId).Chunk(StoredOutboundKeyResolver.ChunkSize))
        {
            var stored = await lookup.FindKeysAsync(kind, chunk.Select(request => request.EntityId).ToList(), cancellationToken);
            foreach (var request in chunk)
            {
                result[request.EntityId] = stored.TryGetValue(request.EntityId, out var key)
                    ? key
                    : await ProvisionalAsync(kind, request, cancellationToken);
            }
        }

        return result;
    }

    private async Task<int> ProvisionalAsync(int kind, OutboundKeyRequest request, CancellationToken cancellationToken)
    {
        if (_provisional.TryGetValue((kind, request.EntityId), out var known))
        {
            return known;
        }

        int value;
        if (request.LegacyId is > 0)
        {
            value = request.LegacyId.Value;
        }
        else
        {
            _counters ??= await keys.GetCountersAsync(cancellationToken);
            if (!_next.TryGetValue(kind, out value) && !_counters.TryGetValue(kind, out value))
            {
                throw new InvalidOperationException($"{TabletRules.KeysCounterMissing}: Für die Schlüsselart {kind} ist kein Zähler eingerichtet (InitializeExternalKeys).");
            }

            _next[kind] = value + 1;
        }

        if (!ExternalKeyRules.IsValidKey(kind, value))
        {
            throw new InvalidOperationException($"{TabletRules.KeysVehicleRange}: Der Schlüssel passt nicht zur Art {kind} (Fahrzeuge unter 100000).");
        }

        _provisional[(kind, request.EntityId)] = value;
        return value;
    }
}

/// <summary>
/// Nur lesend, für den Vergleich (7.3): der alte Schlüssel, sonst 0. Legt nichts an und verbraucht
/// keine Zählerwerte; die abgelegten Originaldateien enthalten nur alte Schlüssel.
/// </summary>
public sealed class LegacyOutboundKeyResolver : IOutboundKeyResolver
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, int>> ResolveAsync(int kind, IReadOnlyList<OutboundKeyRequest> requests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        IReadOnlyDictionary<Guid, int> result = requests
            .Where(request => request.EntityId != Guid.Empty)
            .DistinctBy(request => request.EntityId)
            .ToDictionary(request => request.EntityId, request => request.LegacyId is > 0 ? request.LegacyId.Value : 0);
        return Task.FromResult(result);
    }
}

/// <summary>Hilfen zu Schlüsseln und zum Lesen eigener Dateien.</summary>
public static class OutboundKeys
{
    /// <summary>Alle Schlüssel einer Auftragsdatei.</summary>
    public static async Task<OrderFileKeys> ResolveAsync(IOutboundKeyResolver resolver, OrderKeyRequests requests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(requests);
        var assignments = await resolver.ResolveAsync(ExternalKeyKinds.Assignment, requests.Assignments, cancellationToken);
        var vehicles = await resolver.ResolveAsync(ExternalKeyKinds.Vehicle, requests.Vehicles, cancellationToken);
        var agencyVehicles = await resolver.ResolveAsync(ExternalKeyKinds.AgencyVehicle, requests.AgencyVehicles, cancellationToken);
        var items = await resolver.ResolveAsync(ExternalKeyKinds.Item, requests.Items, cancellationToken);
        return new OrderFileKeys(assignments, vehicles, agencyVehicles, items);
    }

    /// <summary>
    /// Regelname einer Ausnahme des Schlüsselspeichers (<c>tablet.keys.counter_missing</c>,
    /// <c>tablet.keys.vehicle_range</c>); <c>null</c> für andere Ausnahmen.
    /// </summary>
    public static string? RuleOf(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is not InvalidOperationException)
        {
            return null;
        }

        if (exception.Message.StartsWith(TabletRules.KeysCounterMissing, StringComparison.Ordinal))
        {
            return TabletRules.KeysCounterMissing;
        }

        return exception.Message.StartsWith(TabletRules.KeysVehicleRange, StringComparison.Ordinal) ? TabletRules.KeysVehicleRange : null;
    }
}

/// <summary>
/// Liest XML des Ausgangs sicher (ohne DTD, ohne externe Entitäten): eigene Hindateien (Kennungen,
/// Personalnummern) und die Originaldateien des Vergleichs. Werte daraus erscheinen nie in einem
/// Protokoll.
/// </summary>
public static class OutboundXml
{
    /// <summary>Grösste gelesene Datei (wie <c>ExportXmlReader.MaxFileBytes</c> grosszügig: 64 MB).</summary>
    public const int MaxBytes = 64 * 1024 * 1024;

    /// <summary>Lädt ein Dokument; <c>null</c>, wenn es nicht lesbar ist.</summary>
    public static XDocument? TryLoad(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.IsEmpty || bytes.Length > MaxBytes)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                CloseInput = false,
            });
            return XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>Die Kennungen <c>ORDER_ID</c> aller <c>ORDER</c> einer Auftragsdatei, in ihrer Reihenfolge.</summary>
    public static IReadOnlyList<string> OrderIds(XDocument? document)
    {
        if (document?.Root is not { } root)
        {
            return [];
        }

        return root.Elements()
            .Where(element => element.Name.LocalName == "ORDER")
            .Select(element => (string?)element.Attribute("ORDER_ID") ?? string.Empty)
            .Where(id => id.Length > 0)
            .ToList();
    }

    /// <summary>Die Nummern <c>USER_ID</c> einer Mitarbeiterliste.</summary>
    public static IReadOnlyList<int> UserNumbers(XDocument? document)
    {
        if (document?.Root is not { } root)
        {
            return [];
        }

        return root.Elements()
            .Where(element => element.Name.LocalName == "USER")
            .Select(element => int.TryParse((string?)element.Attribute("USER_ID"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0)
            .Where(number => number > 0)
            .ToList();
    }
}
