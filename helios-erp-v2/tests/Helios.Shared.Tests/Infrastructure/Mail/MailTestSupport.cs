using System.Collections.Concurrent;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Infrastructure.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Helios.Shared.Tests.Infrastructure.Mail;

/// <summary>Beispielmails für die Tests des Mailversands.</summary>
internal static class TestMails
{
    public const string Sender = "offerten@firma.example";
    public const string Recipient = "kunde@kunde.example";
    public const string Subject = "Ihre Offerte Nr. 4711";
    public const string Body = "<p>Guten Tag Frau Muster</p>";

    public static MailOptions Options(params string[] allowedFrom) => new()
    {
        DefaultFrom = Sender,
        AllowedFrom = allowedFrom,
    };

    public static MailMessage Valid(
        string from = Sender,
        string? replyTo = null,
        IReadOnlyList<string>? to = null,
        string subject = Subject,
        string body = Body,
        IReadOnlyList<MailAttachment>? attachments = null) =>
        new(from, replyTo, to ?? [Recipient], subject, body, attachments ?? []);

    public static MailAttachment Pdf(string fileName = "Offerte 4711.pdf", int size = 16) =>
        new(fileName, "application/pdf", new byte[size]);
}

/// <summary>Konfiguration im Speicher (das Testprojekt kennt nur die Abstraktionen der Konfiguration).</summary>
internal sealed class TestConfiguration : IConfiguration
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    public TestConfiguration(params (string Key, string? Value)[] values)
    {
        foreach (var (key, value) in values)
        {
            _values[key] = value;
        }
    }

    public string? this[string key]
    {
        get => _values.GetValueOrDefault(key);
        set => _values[key] = value;
    }

    public IConfigurationSection GetSection(string key) => new Section(this, key);

    public IEnumerable<IConfigurationSection> GetChildren() => ChildrenOf(null);

    public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);

    private IEnumerable<IConfigurationSection> ChildrenOf(string? path)
    {
        var prefix = path is null ? string.Empty : path + ":";
        return _values.Keys
            .Where(key => key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(key => key[prefix.Length..].Split(':')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(child => (IConfigurationSection)new Section(this, prefix + child))
            .ToList();
    }

    private sealed class Section(TestConfiguration root, string path) : IConfigurationSection
    {
        public string Key => path.Split(':')[^1];

        public string Path => path;

        public string? Value
        {
            get => root[path];
            set => root[path] = value;
        }

        public string? this[string key]
        {
            get => root[path + ":" + key];
            set => root[path + ":" + key] = value;
        }

        public IConfigurationSection GetSection(string key) => new Section(root, path + ":" + key);

        public IEnumerable<IConfigurationSection> GetChildren() => root.ChildrenOf(path);

        public IChangeToken GetReloadToken() => root.GetReloadToken();
    }
}

/// <summary>Protokoll, das jede Zeile samt Ausnahme festhält.</summary>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<(LogLevel Level, string Text)> _entries = new();

    public IReadOnlyList<(LogLevel Level, string Text)> Entries => [.. _entries];

    public string AllText => string.Join("\n", _entries.Select(entry => entry.Text));

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        var text = formatter(state, exception);
        if (exception is not null)
        {
            text += " | " + exception;
        }

        _entries.Enqueue((logLevel, text));
    }
}
