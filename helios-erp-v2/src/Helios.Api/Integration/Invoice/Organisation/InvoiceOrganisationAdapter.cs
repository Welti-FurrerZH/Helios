using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Invoice.Organisation;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceOrganisation"/> (P-R7, Rechnung → Systemverwaltung; Entwurf
/// Rechnung 6.1): Firma (<see cref="GetCompanyInvoiceProfile"/>; VR-2), Bereiche mit Sparten und
/// Bemerkung (<see cref="ListDepartmentOptions"/>, <see cref="ListDepartmentInvoiceRemarks"/>),
/// Benutzer (<see cref="ListUserContactsByIds"/>, <see cref="ListUserInvoiceFlagsByIds"/>,
/// <see cref="GetUserInvoiceFlags"/>) und die Texte der Typen (<see cref="ListTypeValues"/>). Eine
/// Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Listen in einem Aufruf, über 200 Ids aufgeteilt (Vertrag K-2, K-6). Was es nicht gibt (Firma oder
/// Benutzer der Sitzung unbekannt), ist <c>null</c> bzw. der leere Benutzer der Ersatz-Umsetzung.
/// Jeder andere Fehler ist unerwartet und bricht mit einer Ausnahme ab, weil der Port kein
/// <c>Result</c> kennt.
/// </remarks>
internal sealed class InvoiceOrganisationAdapter(ISender sender) : IInvoiceOrganisation
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<InvoiceCompanyProfile?> GetCompanyProfileAsync(CancellationToken cancellationToken)
    {
        var profile = await sender.Send(new GetCompanyInvoiceProfile(), cancellationToken);
        if (profile.IsSuccess)
        {
            var company = profile.Value;
            return new InvoiceCompanyProfile(
                company.Name,
                company.Street,
                company.HouseNumber,
                company.PostalCode,
                company.City,
                company.VatNumber,
                company.QrIban,
                company.PostAccountNumber,
                company.PaymentReferencePrefix,
                company.OmitCustomerInPaymentReference,
                company.AdvertisementText,
                company.IsInvoiceValueDateEditable);
        }

        return profile.HasError<NotFoundError>()
            ? null
            : throw InvoiceIntegrationFailure.Of(nameof(GetCompanyInvoiceProfile), profile);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken)
    {
        var departments = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (departments.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListDepartmentOptions), departments);
        }

        var remarks = await sender.Send(new ListDepartmentInvoiceRemarks(), cancellationToken);
        if (remarks.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListDepartmentInvoiceRemarks), remarks);
        }

        var remarksByDepartment = new Dictionary<Guid, IReadOnlyDictionary<string, string>>();
        foreach (var entry in remarks.Value)
        {
            remarksByDepartment.TryAdd(entry.DepartmentId, entry.Remarks);
        }

        return departments.Value
            .Select(department => new InvoiceDepartment(
                department.Id,
                department.Number,
                department.Name,
                department.IsDeleted,
                department.Branches.Select(branch => new InvoiceBranch(branch.Id, branch.Number, branch.Name)).ToList(),
                remarksByDepartment.TryGetValue(department.Id, out var texts) ? texts : new Dictionary<string, string>()))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceUserContact>> GetUserContactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new List<InvoiceUserContact>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(ids))
        {
            var contacts = await sender.Send(new ListUserContactsByIds(chunk), cancellationToken);
            if (contacts.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListUserContactsByIds), contacts);
            }

            var flags = await sender.Send(new ListUserInvoiceFlagsByIds(chunk), cancellationToken);
            if (flags.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListUserInvoiceFlagsByIds), flags);
            }

            var numberByUser = new Dictionary<Guid, int?>();
            foreach (var flag in flags.Value)
            {
                numberByUser.TryAdd(flag.UserId, flag.AbacusNumber);
            }

            result.AddRange(contacts.Value.Select(user => new InvoiceUserContact(
                user.Id,
                user.DisplayName,
                user.JobFunction,
                user.Phone,
                user.Email,
                user.IsDeleted,
                numberByUser.GetValueOrDefault(user.Id))));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<InvoiceUser> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var flags = await sender.Send(new GetUserInvoiceFlags(), cancellationToken);
        if (flags.IsSuccess)
        {
            var user = flags.Value;
            return new InvoiceUser(user.UserId, user.DepartmentId, user.IsAdministrator, user.CanEditInvoiceValueDate);
        }

        // Ein Systembenutzer eines Hintergrunddienstes hat keinen Eintrag in der Benutzerverwaltung.
        return flags.HasError<NotFoundError>()
            ? new InvoiceUser(Guid.Empty, null, false, false)
            : throw InvoiceIntegrationFailure.Of(nameof(GetUserInvoiceFlags), flags);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, string>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken)
    {
        var values = await sender.Send(new ListTypeValues(groupKey, language, TypeValueOrder.Number, IncludeDeleted: true), cancellationToken);
        if (values.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListTypeValues), values);
        }

        // Ein nicht gelöschter Wert geht einem gelöschten mit derselben Nummer vor.
        var texts = new Dictionary<int, string>();
        foreach (var value in values.Value.OrderBy(value => value.IsDeleted))
        {
            texts.TryAdd(value.Number, value.Name);
        }

        return texts;
    }
}
