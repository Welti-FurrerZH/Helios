using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Meldungen der Maske «Rechnung», wo möglich im Wortlaut des Originals (Entwurf R-71).</summary>
public static class InvoiceMessages
{
    public const string DossierInvalid = "Kein gültiges oder aktives Gutschrifts-Dossier!";
    public const string TargetDossierInvalid = "Kein gültiges oder aktives Belastungs-Dossier!";
    public const string TargetDossierRequired = "Bei einem internen Kunden ist das Belastungs-Dossier ein Pflichtfeld.";
    public const string TargetDossierNotAllowed = "Ein Belastungs-Dossier ist nur bei einem internen Kunden möglich.";
    public const string CustomerRequired = "Bitte einen Kunden wählen.";
    public const string CustomerBlocked = "Der Kunde ist gesperrt; für ihn wird keine neue Rechnung erstellt.";
    public const string ResponsibleRequired = "Bitte einen Sachbearbeiter wählen.";
    public const string PaymentTermRequired = "Bitte eine Zahlungskondition wählen.";
    public const string CurrencyRequired = "Bitte eine Währung wählen.";
    public const string BankRequired = "Bitte eine Bank wählen.";
    public const string VatCodeRequired = "Bitte die MwSt. wählen.";
    public const string DepartmentRequired = "Bitte einen Bereich wählen.";
    public const string BranchRequired = "Bitte eine Sparte wählen.";
    public const string OtherDepartment = "Rechnungen lassen sich nur im eigenen Bereich erfassen und suchen.";
    public const string NotEditable =
        "Die Rechnung ist definitiv und lässt sich nicht mehr ändern. Eine Berichtigung erfolgt über eine Gutschrift («Neue Kopie anlegen»).";
    public const string NotDeletable = "Nur ein Entwurf lässt sich löschen; eine definitive Rechnung wird über eine Gutschrift berichtigt.";
    public const string LegacyNotEditable = "Eine übernommene Rechnung lässt sich nicht ändern.";
    public const string NoLines = "Die Rechnung hat keine Positionen und lässt sich nicht abschliessen.";
    public const string LineWithoutAccount = "Mindestens eine Position hat kein Konto.";
    public const string LineWithoutVatCode = "Mindestens eine Position hat keinen MwSt.-Code.";
    public const string LineWithoutVatRate = "Für mindestens eine Position gilt am Stichtag kein MwSt.-Satz.";
    public const string CreditNoteSource = "Eine Gutschrift lässt sich nur aus einer definitiven Rechnung mit Nummer anlegen.";
    public const string AdvanceInvalid = "Eine gewählte Akontorechnung gehört nicht zu diesem Dossier und Kunden oder ist bereits ganz angerechnet.";
    public const string AdvanceNegative = "Das Akonto darf nicht negativ sein.";
    public const string CloseTasksOtherDossier = "Die Etappen gehören nicht zum Dossier der gewählten Rechnung.";
    public const string CloseTasksEmpty = "Bitte mindestens eine Etappe ankreuzen.";
    public const string SearchLimit = "Die Seitengrösse ist ungültig.";
    public const string TooManyIds = "Es sind höchstens 200 Ids je Aufruf erlaubt.";
    public const string ItemUnknown = "Mindestens ein Artikel einer Position ist nicht (mehr) vorhanden.";
    public const string FinanceUnavailable = "Währung, MwSt. und Bank sind nicht lesbar; die Rechnung lässt sich so nicht speichern.";
    public const string CompanyUnavailable = "Die Angaben der Firma sind nicht lesbar; die Rechnung lässt sich so nicht abschliessen.";
    public const string BankUnknown = "Die Bank der Rechnung ist nicht (mehr) vorhanden.";
    public const string BankCurrency = "Die Bank führt eine andere Währung als die Rechnung.";
    public const string AddressUnavailable = "Die Rechnungsadresse ist nicht lesbar; die Rechnung lässt sich so nicht abschliessen.";
    public const string ValueDateLocked = "Das Valutadatum darf nicht geändert werden.";
    public const string DossierNumberMissing = "Das Dossier hat keine Nummer; die Rechnung lässt sich so nicht abschliessen.";
    public const string PaymentSlipInvalid = "Der QR-Zahlteil liesse sich so nicht drucken; die Rechnung wird nicht abgeschlossen. ";
}

/// <summary>Namen der Regeln in Fehlermeldungen (<c>rule</c>) des Pakets «Einzelrechnung».</summary>
public static class InvoiceRuleNames
{
    public const string DossierInvalid = "invoice.invoice.dossier_invalid";
    public const string TargetDossierInvalid = "invoice.invoice.target_dossier_invalid";
    public const string TargetDossierRequired = "invoice.invoice.target_dossier_required";
    public const string TargetDossierNotAllowed = "invoice.invoice.target_dossier_not_allowed";
    public const string CustomerBlocked = "invoice.invoice.customer_blocked";
    public const string OtherDepartment = "invoice.invoice.other_department";
    public const string NotEditable = "invoice.invoice.not_editable";
    public const string NotDeletable = "invoice.invoice.not_deletable";
    public const string NoLines = "invoice.invoice.no_lines";
    public const string LineWithoutAccount = "invoice.invoice.line_without_account";
    public const string LineWithoutVatCode = "invoice.invoice.line_without_vat_code";
    public const string LineWithoutVatRate = "invoice.invoice.line_without_vat_rate";
    public const string CreditNoteSource = "invoice.invoice.credit_note_source_invalid";
    public const string AdvanceInvalid = "invoice.invoice.advance_deduction_invalid";
    public const string AdvanceNegative = "invoice.invoice.advance_negative";
    public const string CloseTasksOtherDossier = "invoice.invoice.close_tasks_other_dossier";
    public const string ItemUnknown = "invoice.invoice.item_unknown";
    public const string BankInvalid = "invoice.invoice.bank_invalid";
    public const string PaymentReferenceInvalid = "invoice.invoice.payment_reference_invalid";
    public const string PaymentSlipInvalid = "invoice.invoice.payment_slip_invalid";
    public const string SnapshotIncomplete = "invoice.invoice.snapshot_incomplete";
    public const string ValueDateLocked = "invoice.invoice.value_date_locked";
    public const string RequiredPrefix = "invoice.invoice.required.";
}

/// <summary>R-77: Das Valutadatum ist änderbar, wenn die Firma oder der Benutzer das Kennzeichen trägt.</summary>
internal static class InvoiceValueDate
{
    public static async Task<bool> CanEditAsync(Common.Ports.IInvoiceOrganisation organisation, CancellationToken cancellationToken)
    {
        var company = await organisation.GetCompanyProfileAsync(cancellationToken).ConfigureAwait(false);
        if (company is { IsInvoiceValueDateEditable: true })
        {
            return true;
        }

        var user = await organisation.GetCurrentUserAsync(cancellationToken).ConfigureAwait(false);
        return user.CanEditInvoiceValueDate;
    }
}

internal static class InvoiceSupport
{
    /// <summary>Höchstzahl Ids je gebündeltem Aufruf (Vertrag K-6).</summary>
    public const int MaxIds = 200;

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static bool IsAdministrator(ICurrentUser currentUser) => currentUser.HasPermission(InvoicePermissions.Administrator);

    public static NotFoundError InvoiceNotFound(Guid id) => new("Rechnung", id);

    public static NotFoundError DossierNotFound(Guid id) => new("Dossier", id);

    public static NotFoundError CustomerNotFound(Guid id) => new("Kunde", id);

    public static ConflictError InvoiceChanged() =>
        new("Die Rechnung wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    public static BusinessRuleError Required(string field, string message) =>
        Rule(InvoiceRuleNames.RequiredPrefix + field, message);

    public static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    public static int Page(int page) => Math.Max(1, page);

    public static int PageSize(int pageSize) =>
        pageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(pageSize, PagedQuery.MaxPageSize);

    /// <summary>Teilt eine Liste von Ids in Stücke von höchstens 200 (Vertrag K-6).</summary>
    public static IEnumerable<IReadOnlyCollection<Guid>> Chunks(IEnumerable<Guid> ids) =>
        ids.Where(id => id != Guid.Empty).Distinct().Chunk(MaxIds).Select(chunk => (IReadOnlyCollection<Guid>)chunk);

    public static IReadOnlyCollection<Guid> Ids(IEnumerable<Guid?> ids) =>
        [.. ids.Where(id => id is { } value && value != Guid.Empty).Select(id => id!.Value).Distinct()];
}
