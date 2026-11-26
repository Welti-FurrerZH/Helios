using System.Text;
using FluentResults;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Application.Companies;

// ---------------------------------------------------------------------------
// Firma und Benutzer für die Rechnung (Entwurf Rechnung 6.3, VR-2)
// ---------------------------------------------------------------------------
//
// Zahlteil, Zahlungsreferenz und Druck der Rechnung brauchen Angaben der Firma; `GetCompany` verlangt
// dafür das Leserecht der Maske «Firma». Diese Abfragen verlangen nur eine Anmeldung und tragen nur,
// was die Rechnung druckt oder prüft:
//
//   var company = await sender.Send(new GetCompanyInvoiceProfile(), cancellationToken);
//   var user    = await sender.Send(new GetUserInvoiceFlags(), cancellationToken);      // der angemeldete Benutzer
//   var remarks = await sender.Send(new ListDepartmentInvoiceRemarks(), cancellationToken);

/// <summary>
/// Angaben der Firma für die Rechnung. Die Textform nennt nur den Namen: Kontoangaben gehören nicht
/// in Protokolle.
/// </summary>
/// <param name="Name">Name der Firma.</param>
/// <param name="Street">Strasse.</param>
/// <param name="HouseNumber">Hausnummer.</param>
/// <param name="PostalCode">Postleitzahl.</param>
/// <param name="City">Ort.</param>
/// <param name="Phone">Telefon (Adresszeile des Briefkopfs).</param>
/// <param name="VatNumber">MwSt.-Nummer.</param>
/// <param name="QrIban">QR-IBAN der Firma; gilt ersatzweise, wenn die Bank keine führt.</param>
/// <param name="PostAccountNumber">Postkonto-Nummer; <c>null</c> ohne.</param>
/// <param name="PaymentReferencePrefix">Vorsatz des Kundenteils der Zahlungsreferenz.</param>
/// <param name="OmitCustomerInPaymentReference">Zahlungsreferenz ohne Kundennummer.</param>
/// <param name="AdvertisementText">Werbetext der Firma (formatierter Text).</param>
/// <param name="IsInvoiceValueDateEditable">«Valutadatum (Rechnung) mutierbar» der Firma.</param>
/// <param name="CurrencyId">Hauswährung der Firma; <c>null</c>, wenn keine gewählt ist.</param>
public sealed record CompanyInvoiceProfileDto(
    string Name,
    string Street,
    string HouseNumber,
    string PostalCode,
    string City,
    string Phone,
    string VatNumber,
    string QrIban,
    int? PostAccountNumber,
    string PaymentReferencePrefix,
    bool OmitCustomerInPaymentReference,
    string AdvertisementText,
    bool IsInvoiceValueDateEditable,
    Guid? CurrencyId)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Name = ").Append(Name);
        return true;
    }
}

/// <summary>Die Angaben der Firma der Sitzung für die Rechnung (VR-2). Verlangt nur eine Anmeldung.</summary>
public sealed record GetCompanyInvoiceProfile : IQuery<CompanyInvoiceProfileDto>;

public sealed class GetCompanyInvoiceProfileHandler(ICompanyRepository companies, ICurrentUser currentUser)
    : IQueryHandler<GetCompanyInvoiceProfile, CompanyInvoiceProfileDto>
{
    public async Task<Result<CompanyInvoiceProfileDto>> Handle(GetCompanyInvoiceProfile query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.TenantId is not { IsEmpty: false } companyId)
        {
            return Result.Fail<CompanyInvoiceProfileDto>(new UnauthorizedError());
        }

        var company = await companies.GetAsync(companyId, cancellationToken);
        if (company is null)
        {
            return Result.Fail<CompanyInvoiceProfileDto>(CompanySupport.CompanyNotFound(companyId.Value));
        }

        var profile = company.ToProfile();
        return Result.Ok(new CompanyInvoiceProfileDto(
            Text(profile.Name),
            Text(profile.Street),
            Text(profile.HouseNumber),
            Text(profile.PostalCode),
            Text(profile.City),
            Text(profile.Phone),
            Text(profile.VatNumber),
            Text(profile.QrIban),
            profile.PostAccountNumber is > 0 ? profile.PostAccountNumber : null,
            Text(profile.PaymentReferencePrefix),
            profile.OmitCustomerInPaymentReference,
            profile.AdvertisementText ?? string.Empty,
            profile.IsInvoiceValueDateEditable,
            profile.CurrencyId is { } currencyId && currencyId != Guid.Empty ? currencyId : null));
    }

    private static string Text(string? value) => (value ?? string.Empty).Trim();
}

/// <summary>Ein Benutzer aus Sicht der Rechnung.</summary>
/// <param name="UserId">Der Benutzer.</param>
/// <param name="DepartmentId">Bereich seiner Zuordnung zur Firma der Sitzung; <c>null</c> ohne.</param>
/// <param name="IsAdministrator">
/// Recht «Administrator». Bekannt nur für den angemeldeten Benutzer; für jeden anderen <c>false</c>.
/// </param>
/// <param name="CanEditInvoiceValueDate">Kennzeichen «Valutadatum (Rechnung) mutierbar» des Benutzers.</param>
/// <param name="AbacusNumber">Mitarbeiter-Nummer in der Buchhaltung; <c>null</c> ohne.</param>
public sealed record UserInvoiceFlagsDto(Guid UserId, Guid? DepartmentId, bool IsAdministrator, bool CanEditInvoiceValueDate, int? AbacusNumber);

/// <summary>
/// Bereich und Kennzeichen eines Benutzers für die Rechnung (VR-2; R-77). Ohne
/// <paramref name="UserId"/> der angemeldete Benutzer. Verlangt nur eine Anmeldung.
/// </summary>
/// <remarks>
/// Der Systembenutzer eines Hintergrunddienstes (leere Id) ist kein Benutzer der Systemverwaltung:
/// Für ihn meldet die Abfrage <c>NotFoundError</c> wie für einen unbekannten Benutzer.
/// </remarks>
public sealed record GetUserInvoiceFlags(Guid? UserId = null) : IQuery<UserInvoiceFlagsDto>;

public sealed class GetUserInvoiceFlagsHandler(IUserAdminRepository users, ICurrentUser currentUser)
    : IQueryHandler<GetUserInvoiceFlags, UserInvoiceFlagsDto>
{
    public async Task<Result<UserInvoiceFlagsDto>> Handle(GetUserInvoiceFlags query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<UserInvoiceFlagsDto>(new UnauthorizedError());
        }

        var own = currentUser.Id is { } signedIn ? signedIn.Value : Guid.Empty;
        var wanted = query.UserId is { } id && id != Guid.Empty ? id : own;
        if (wanted == Guid.Empty)
        {
            // Systembenutzer eines Hintergrunddienstes: angemeldet, aber kein Benutzer der Verwaltung.
            return Result.Fail<UserInvoiceFlagsDto>(UserAdminSupport.UserNotFound(Guid.Empty));
        }

        var company = currentUser.TenantId is { IsEmpty: false } companyId ? companyId : TenantId.Empty;
        var rows = await users.ListOptionRowsByIdsAsync([UserId.From(wanted)], company, cancellationToken);
        var row = rows.FirstOrDefault(candidate => candidate.User.Id.Value == wanted);
        if (row is null)
        {
            return Result.Fail<UserInvoiceFlagsDto>(UserAdminSupport.UserNotFound(wanted));
        }

        return Result.Ok(new UserInvoiceFlagsDto(
            wanted,
            row.DepartmentId?.Value,
            wanted == own && currentUser.HasPermission(SystemAdminPermissions.Administrator),
            row.User.CanEditInvoiceValueDate,
            row.User.AbacusNumber));
    }
}

/// <summary>
/// Bereich, Kennzeichen und Nummer in der Buchhaltung mehrerer Benutzer, gebündelt nach Ids
/// (höchstens <see cref="MaxIds"/>; unbekannte fehlen). «Administrator» ist nur für den angemeldeten
/// Benutzer bekannt. Verlangt nur eine Anmeldung.
/// </summary>
public sealed record ListUserInvoiceFlagsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<UserInvoiceFlagsDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = ListUserOptionsByIds.MaxIds;
}

public sealed class ListUserInvoiceFlagsByIdsHandler(IUserAdminRepository users, ICurrentUser currentUser)
    : IQueryHandler<ListUserInvoiceFlagsByIds, IReadOnlyList<UserInvoiceFlagsDto>>
{
    public async Task<Result<IReadOnlyList<UserInvoiceFlagsDto>>> Handle(ListUserInvoiceFlagsByIds query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<UserInvoiceFlagsDto>>(new UnauthorizedError());
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListUserInvoiceFlagsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<UserInvoiceFlagsDto>>(new ValidationError(
                nameof(ListUserInvoiceFlagsByIds.Ids),
                $"Es sind höchstens {ListUserInvoiceFlagsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<UserInvoiceFlagsDto>>([]);
        }

        var own = currentUser.Id is { } signedIn ? signedIn.Value : Guid.Empty;
        var isAdministrator = currentUser.HasPermission(SystemAdminPermissions.Administrator);
        var company = currentUser.TenantId is { IsEmpty: false } companyId ? companyId : TenantId.Empty;
        var rows = (await users.ListOptionRowsByIdsAsync(wanted.Select(UserId.From).ToList(), company, cancellationToken))
            .GroupBy(row => row.User.Id.Value)
            .ToDictionary(group => group.Key, group => group.First());

        IReadOnlyList<UserInvoiceFlagsDto> result = wanted
            .Where(rows.ContainsKey)
            .Select(id => new UserInvoiceFlagsDto(
                id,
                rows[id].DepartmentId?.Value,
                id == own && isAdministrator,
                rows[id].User.CanEditInvoiceValueDate,
                rows[id].User.AbacusNumber))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Bemerkung eines Bereichs, die eine Rechnung druckt, je Sprache.</summary>
/// <param name="DepartmentId">Der Bereich.</param>
/// <param name="Remarks">
/// Je Sprache (de, fr, it, en) die Bemerkungen des Bereichs, ersatzweise sein Zusatztext für grosse
/// Offerten (wie das Altsystem); fehlt ein Text in der Sprache, der deutsche. Leere Einträge fehlen.
/// </param>
public sealed record DepartmentInvoiceRemarksDto(Guid DepartmentId, IReadOnlyDictionary<string, string> Remarks);

/// <summary>
/// Die Bemerkungen aller Bereiche der Firma für den Druck der Rechnung, in einem Aufruf (statt
/// <c>GetDepartment</c> je Bereich), auch gelöschter Bereiche: Eine alte Rechnung druckt den Text
/// ihres Bereichs weiter. Verlangt nur eine Anmeldung.
/// </summary>
public sealed record ListDepartmentInvoiceRemarks : IQuery<IReadOnlyList<DepartmentInvoiceRemarksDto>>;

public sealed class ListDepartmentInvoiceRemarksHandler(IDepartmentRepository departments, ICurrentUser currentUser)
    : IQueryHandler<ListDepartmentInvoiceRemarks, IReadOnlyList<DepartmentInvoiceRemarksDto>>
{
    public async Task<Result<IReadOnlyList<DepartmentInvoiceRemarksDto>>> Handle(ListDepartmentInvoiceRemarks query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<DepartmentInvoiceRemarksDto>>(new UnauthorizedError());
        }

        var all = await departments.ListAsync(includeDeleted: true, cancellationToken);
        IReadOnlyList<DepartmentInvoiceRemarksDto> result = all
            .Select(department =>
            {
                var remarks = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var language in LanguageCode.All)
                {
                    var text = department.InvoiceRemarksIn(language);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        remarks[language.Value] = text;
                    }
                }

                return new DepartmentInvoiceRemarksDto(department.Id.Value, remarks);
            })
            .ToList();
        return Result.Ok(result);
    }
}
