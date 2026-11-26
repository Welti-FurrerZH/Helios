using FluentResults;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.MailTexts;

/// <summary>
/// Alle Mailtexte des Mandanten mit ihren Textblöcken, sortiert nach Sortierung und Name
/// (Altsystem: <c>usp_COMM_InitMailText</c>; es lieferte alle Mailtexte der Firma, nicht nur die
/// des eigenen Bereichs).
/// </summary>
public sealed record ListMailTexts : IQuery<IReadOnlyList<MailTextDto>>;

public sealed class ListMailTextsHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListMailTexts, IReadOnlyList<MailTextDto>>
{
    public async Task<Result<IReadOnlyList<MailTextDto>>> Handle(ListMailTexts query, CancellationToken cancellationToken)
    {
        var permission = MailTextSupport.EnsurePermission(currentUser, MailTextPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var mailTexts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<MailTextDto> result = mailTexts
            .OrderBy(mailText => mailText.SortOrder)
            .ThenBy(mailText => mailText.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(mailText => mailText.Id.Value)
            .Select(mailText => mailText.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Mailtext mit seinen Textblöcken.</summary>
public sealed record GetMailText(Guid Id) : IQuery<MailTextDto>;

public sealed class GetMailTextHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetMailText, MailTextDto>
{
    public async Task<Result<MailTextDto>> Handle(GetMailText query, CancellationToken cancellationToken)
    {
        var permission = MailTextSupport.EnsurePermission(currentUser, MailTextPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var mailText = await repository.GetByIdAsync(MailTextId.From(query.Id), cancellationToken);
        return mailText is null
            ? Result.Fail<MailTextDto>(MailTextSupport.MailTextNotFound(query.Id))
            : Result.Ok(mailText.ToDto());
    }
}

/// <summary>
/// Die Platzhalter, die der Mailversand ersetzt, für die Hilfe in der Maske. Verlangt nur eine
/// Anmeldung.
/// </summary>
public sealed record ListMailTextPlaceholders : IQuery<IReadOnlyList<MailTextPlaceholderDto>>;

public sealed class ListMailTextPlaceholdersHandler(ICurrentUser currentUser)
    : IQueryHandler<ListMailTextPlaceholders, IReadOnlyList<MailTextPlaceholderDto>>
{
    public Task<Result<IReadOnlyList<MailTextPlaceholderDto>>> Handle(ListMailTextPlaceholders query, CancellationToken cancellationToken)
    {
        var signedIn = MailTextSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return Task.FromResult<Result<IReadOnlyList<MailTextPlaceholderDto>>>(signedIn);
        }

        IReadOnlyList<MailTextPlaceholderDto> result = MailTextPlaceholders.Known
            .Select(placeholder => placeholder.ToDto())
            .ToList();

        return Task.FromResult(Result.Ok(result));
    }
}

/// <summary>
/// Auswahlliste der Textblöcke für andere Masken (Druckvorlage, Mailversand der Offerte,
/// Nachfass-Mail). Verlangt nur eine Anmeldung. Der Text kommt zweimal: formatiert
/// (<c>Body</c>) und als reiner Text (<c>BodyPlain</c>).
/// </summary>
/// <param name="DepartmentId">
/// Nur Mailtexte dieses Bereichs und solche ohne Bereich; <c>null</c> = alle (so füllte das
/// Altsystem die Auswahl der Druckvorlage).
/// </param>
/// <param name="Language">
/// Sprache der gelieferten Texte (<c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>); <c>null</c> = Deutsch.
/// Fehlt ein Text in der Sprache, wird der deutsche geliefert.
/// </param>
public sealed record ListMailTextOptions(Guid? DepartmentId = null, string? Language = null)
    : IQuery<IReadOnlyList<MailTextOptionDto>>;

public sealed class ListMailTextOptionsHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListMailTextOptions, IReadOnlyList<MailTextOptionDto>>
{
    public async Task<Result<IReadOnlyList<MailTextOptionDto>>> Handle(ListMailTextOptions query, CancellationToken cancellationToken)
    {
        var signedIn = MailTextSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var language = LanguageCode.Default;
        if (!string.IsNullOrWhiteSpace(query.Language) && !LanguageCode.TryParse(query.Language, out language))
        {
            return Result.Fail<IReadOnlyList<MailTextOptionDto>>(
                new ValidationError(nameof(query.Language), "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en).", query.Language));
        }

        var mailTexts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<MailTextOptionDto> result = mailTexts
            .Where(mailText => query.DepartmentId is null
                || mailText.DepartmentId is null
                || mailText.DepartmentId == query.DepartmentId)
            .OrderBy(mailText => mailText.SortOrder)
            .ThenBy(mailText => mailText.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(mailText => mailText.Id.Value)
            .SelectMany(mailText => mailText.ActiveBlocks.Select(block => block.ToOption(mailText, language)))
            .ToList();

        return Result.Ok(result);
    }
}
