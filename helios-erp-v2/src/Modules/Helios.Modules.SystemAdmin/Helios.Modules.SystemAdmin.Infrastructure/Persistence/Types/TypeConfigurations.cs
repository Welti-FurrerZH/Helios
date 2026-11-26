using System.Text.Json;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Types;

internal sealed class TypeGroupConfiguration : IEntityTypeConfiguration<TypeGroup>
{
    public void Configure(EntityTypeBuilder<TypeGroup> builder)
    {
        builder.ToTable("type_groups");

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        builder.Property(group => group.Name).HasMaxLength(TypeGroup.NameMaxLength).IsRequired();

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.ActiveValues);
        builder.Ignore(group => group.DomainEvents);

        builder.HasMany(group => group.Values)
            .WithOne()
            .HasForeignKey(TypeValueConfiguration.GroupIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Werte gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten:
        // ihre Nummern bleiben belegt und alte Datensätze verweisen noch darauf.
        builder.Navigation(group => group.Values)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Der feste Schlüssel ist je Firma eindeutig, auch unter gelöschten Typen: andere Masken
        // beziehen sich darauf, er wird nie ein zweites Mal vergeben.
        builder.HasIndex(group => new { group.TenantId, group.Key }).IsUnique();

        // Eine Beschreibung kommt unter den nicht gelöschten Typen einer Firma nur einmal vor.
        builder.HasIndex(group => new { group.TenantId, group.Name })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class TypeValueConfiguration : IEntityTypeConfiguration<TypeValue>
{
    /// <summary>Fremdschlüssel auf den Typ; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string GroupIdProperty = "TypeGroupId";

    public void Configure(EntityTypeBuilder<TypeValue> builder)
    {
        builder.ToTable("type_values", table =>
            table.HasCheckConstraint("ck_type_values_number", "number >= 0"));

        builder.HasKey(value => value.Id);
        builder.Property(value => value.Id).IsGuidId();
        builder.Property<TypeGroupId>(GroupIdProperty).HasConversion(new GuidIdConverter<TypeGroupId>());
        builder.Property(value => value.Version).IsRowVersionToken();

        builder.Property(value => value.Name).HasMaxLength(TypeValue.NameMaxLength).IsRequired();
        builder.Property(value => value.Abbreviation).HasMaxLength(TypeValue.AbbreviationMaxLength).IsRequired();

        // Texte weiterer Sprachen als JSON-Objekt { "Sprachcode": "Text" }.
        builder.Property(value => value.Translations)
            .HasConversion(new TranslationsConverter(), new TranslationsComparer())
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(value => value.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(value => value.ModifiedBy).HasMaxLength(100);
        builder.Property(value => value.DeletedBy).HasMaxLength(100);

        builder.Ignore(value => value.DomainEvents);

        // Bewusst kein Löschfilter: gelöschte Werte werden mit ihrem Typ geladen.

        // Eine Nummer wird in einem Typ nur einmal vergeben, auch nicht erneut nach dem Löschen.
        builder.HasIndex(GroupIdProperty, nameof(TypeValue.Number)).IsUnique();

        builder.HasIndex(value => value.LegacyId).HasFilter("legacy_id IS NOT NULL");
    }
}

/// <summary>Speichert die Texte weiterer Sprachen als JSON; die Schlüssel sind alphabetisch geordnet.</summary>
internal sealed class TranslationsConverter() : ValueConverter<IReadOnlyDictionary<string, string>, string>(
    translations => TranslationsJson.Write(translations),
    json => TranslationsJson.Read(json));

/// <summary>Vergleicht zwei Verzeichnisse von Texten nach Inhalt, ohne auf die Reihenfolge zu achten.</summary>
internal sealed class TranslationsComparer() : ValueComparer<IReadOnlyDictionary<string, string>>(
    (left, right) => TranslationsJson.Same(left, right),
    translations => TranslationsJson.Hash(translations),
    translations => TranslationsJson.Copy(translations));

internal static class TranslationsJson
{
    public static string Write(IReadOnlyDictionary<string, string> translations)
    {
        var ordered = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (language, text) in translations)
        {
            ordered[language] = text;
        }

        return JsonSerializer.Serialize(ordered);
    }

    public static IReadOnlyDictionary<string, string> Read(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json))
        {
            return result;
        }

        var stored = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        if (stored is not null)
        {
            foreach (var (language, text) in stored)
            {
                result[language] = text;
            }
        }

        return result;
    }

    public static bool Same(IReadOnlyDictionary<string, string>? left, IReadOnlyDictionary<string, string>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var (language, text) in left)
        {
            if (!right.TryGetValue(language, out var other) || !string.Equals(text, other, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public static int Hash(IReadOnlyDictionary<string, string> translations)
    {
        // Unabhängig von der Reihenfolge der Einträge.
        var hash = translations.Count;
        foreach (var (language, text) in translations)
        {
            hash ^= HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(language), StringComparer.Ordinal.GetHashCode(text));
        }

        return hash;
    }

    public static IReadOnlyDictionary<string, string> Copy(IReadOnlyDictionary<string, string> translations) =>
        new Dictionary<string, string>(translations, StringComparer.OrdinalIgnoreCase);
}
