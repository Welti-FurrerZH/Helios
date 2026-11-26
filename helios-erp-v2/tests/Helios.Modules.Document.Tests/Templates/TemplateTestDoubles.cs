using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Tests.Templates;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class TemplateUser : ICurrentUser
{
    public const string Name = "anna";

    private TemplateUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
    {
        IsAuthenticated = isAuthenticated;
        Permissions = permissions;
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? Name : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; }

    public IReadOnlyCollection<string> Permissions { get; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public static TemplateUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und darin löschen.</summary>
    public static TemplateUser Editor() =>
        With(TemplatePermissions.View, TemplatePermissions.Edit, TemplatePermissions.Delete);

    public static TemplateUser Anonymous() => new(false, []);
}

/// <summary>Repository im Speicher. Gelöschte Vorlagen bleiben wie in der Datenbank erhalten.</summary>
internal sealed class InMemoryTemplateRepository : ITemplateRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<Template> _items = [];

    /// <summary>Alle Vorlagen einschliesslich der gelöschten.</summary>
    public IReadOnlyList<Template> All => _items;

    public int Updates { get; private set; }

    /// <summary>Legt eine Vorlage unmittelbar ab.</summary>
    public Template Seed(TemplateSettings settings, int? legacyId = null)
    {
        var template = Template.Create(TemplateId.New(), settings, legacyId);
        _items.Add(template);
        return template;
    }

    public Task<Template?> GetByIdAsync(TemplateId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(template => template.Id == id && !template.IsDeleted));

    public Task AddAsync(Template entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Template entity) => Updates++;

    public void Remove(Template entity) => entity.MarkDeleted(DeletedAt, TemplateUser.Name);

    public Task<bool> ExistsAsync(TemplateId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(template => template.Id == id && !template.IsDeleted));

    public Task<IReadOnlyList<Template>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Template>>(_items.Where(template => !template.IsDeleted).ToList());
}

/// <summary>Angaben einer Vorlage für die Tests; jede Angabe lässt sich einzeln überschreiben.</summary>
internal static class TemplateSamples
{
    public static TemplateSettings Settings(
        string? name = "Offerte Standard",
        TemplateUsage usage = TemplateUsage.Quotation,
        Guid? departmentId = null,
        string? fileName = "Offerte.lst",
        Guid? contractId = null,
        Guid? contractBlockId = null,
        Guid? mailTextId = null,
        Guid? mailTextBlockId = null,
        Guid? textDocumentId = null,
        TemplateTexts body = default,
        TemplateTexts advertisement = default,
        TemplateTexts footer = default,
        TemplateTexts closing = default) =>
        new(
            departmentId,
            name,
            usage,
            fileName,
            contractId,
            contractBlockId,
            mailTextId,
            mailTextBlockId,
            textDocumentId,
            body,
            advertisement,
            footer,
            closing);
}
