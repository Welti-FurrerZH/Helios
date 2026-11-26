namespace Helios.Modules.Project.Domain.Dossiers;

/// <summary>Die drei Zuständigen eines Dossiers.</summary>
public enum DossierResponsibleRole
{
    /// <summary>Sachbearbeiter.</summary>
    Responsible,

    /// <summary>Berater/Vermittler.</summary>
    Consultant,

    /// <summary>Verkäufer.</summary>
    Sales,
}

/// <summary>Ein Benutzer, der als Zuständiger gewählt ist, mit den Kennzeichen, die R-03 prüft.</summary>
/// <param name="UserId">Id des Benutzers.</param>
/// <param name="IsFieldStaff">«Aussendienst».</param>
/// <param name="IsMiddleman">«Vermittler».</param>
/// <param name="IsSelectable">
/// Der Benutzer steht zur Auswahl: der Firma zugeordnet, nicht gesperrt und nicht gelöscht.
/// </param>
public sealed record DossierResponsibleCandidate(Guid UserId, bool IsFieldStaff, bool IsMiddleman, bool IsSelectable);

/// <summary>Ein Verstoss gegen R-03.</summary>
/// <param name="Role">Die betroffene Rolle.</param>
/// <param name="Rule">Regelname für die Oberfläche.</param>
/// <param name="Message">Meldung für den Benutzer.</param>
public sealed record DossierResponsibilityProblem(DossierResponsibleRole Role, string Rule, string Message);

/// <summary>
/// Wer welche Rolle im Dossier übernehmen darf (R-03; Original: Auswahllisten der Maske
/// <c>Project.resolved.xml:832-839</c>). Der Nachbau prüft neue Eingaben auf dem Server
/// (Abweichung A-Dos-13); bestehende Dossiers behalten ihre Zuständigen.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Sachbearbeiter: Benutzer ohne «Vermittler».</item>
/// <item>Berater/Vermittler: «Aussendienst» oder «Vermittler».</item>
/// <item>Verkäufer: «Aussendienst» und nicht «Vermittler».</item>
/// </list>
/// </remarks>
public static class DossierResponsibilityRules
{
    public const string UserUnknownRule = "project.dossier.responsible_user_unknown";
    public const string UserNotSelectableRule = "project.dossier.responsible_user_not_selectable";
    public const string RoleNotAllowedRule = "project.dossier.responsible_role_not_allowed";

    /// <summary>Darf ein Benutzer mit diesen Kennzeichen die Rolle übernehmen?</summary>
    public static bool IsEligible(DossierResponsibleRole role, bool isFieldStaff, bool isMiddleman) => role switch
    {
        DossierResponsibleRole.Responsible => !isMiddleman,
        DossierResponsibleRole.Consultant => isFieldStaff || isMiddleman,
        DossierResponsibleRole.Sales => isFieldStaff && !isMiddleman,
        _ => false,
    };

    /// <summary>
    /// Prüft die drei Zuständigen. <c>null</c> heisst: den Benutzer gibt es in der Firma nicht.
    /// </summary>
    /// <returns>Die Verstösse in der Reihenfolge Sachbearbeiter, Berater/Vermittler, Verkäufer; leer, wenn alles passt.</returns>
    public static IReadOnlyList<DossierResponsibilityProblem> Check(
        DossierResponsibleCandidate? responsible,
        DossierResponsibleCandidate? consultant,
        DossierResponsibleCandidate? sales)
    {
        var problems = new List<DossierResponsibilityProblem>(3);
        foreach (var (role, candidate) in new[]
        {
            (DossierResponsibleRole.Responsible, responsible),
            (DossierResponsibleRole.Consultant, consultant),
            (DossierResponsibleRole.Sales, sales),
        })
        {
            if (CheckRole(role, candidate) is { } problem)
            {
                problems.Add(problem);
            }
        }

        return problems;
    }

    /// <summary>Prüft einen Zuständigen; <c>null</c> heisst: den Benutzer gibt es in der Firma nicht.</summary>
    /// <returns>Der Verstoss; <c>null</c>, wenn der Benutzer die Rolle übernehmen darf.</returns>
    public static DossierResponsibilityProblem? CheckRole(DossierResponsibleRole role, DossierResponsibleCandidate? candidate)
    {
        var label = Label(role);
        if (candidate is null)
        {
            return new(role, UserUnknownRule, $"{label}: Den gewählten Benutzer gibt es in dieser Firma nicht.");
        }

        if (!candidate.IsSelectable)
        {
            return new(role, UserNotSelectableRule, $"{label}: Der gewählte Benutzer ist gesperrt, gelöscht oder nicht mehr in dieser Firma.");
        }

        if (IsEligible(role, candidate.IsFieldStaff, candidate.IsMiddleman))
        {
            return null;
        }

        return new(role, RoleNotAllowedRule, role switch
        {
            DossierResponsibleRole.Responsible => $"{label}: Ein Vermittler kann nicht Sachbearbeiter sein.",
            DossierResponsibleRole.Consultant => $"{label}: Wählbar sind nur Benutzer mit «Aussendienst» oder «Vermittler».",
            _ => $"{label}: Wählbar sind nur Benutzer mit «Aussendienst», die nicht «Vermittler» sind.",
        });
    }

    /// <summary>Bezeichnung der Rolle, wie die Maske sie beschriftet.</summary>
    public static string Label(DossierResponsibleRole role) => role switch
    {
        DossierResponsibleRole.Responsible => "Sachbearbeiter",
        DossierResponsibleRole.Consultant => "Berater/Vermittler",
        DossierResponsibleRole.Sales => "Verkäufer",
        _ => role.ToString(),
    };
}
