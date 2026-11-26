using Helios.Shared.Application.Errors;

namespace Helios.Shared.Application.Business;

/// <summary>
/// Fehler der Ersatz-Umsetzungen «nicht verfügbar» von Ports zwischen Modulen
/// (Geschäftskern-Vertrag, Regeln M-5 und M-10).
/// </summary>
public static class IntegrationErrors
{
    /// <summary>
    /// Der Port hat noch kein Gegenstück: Das andere Modul ist nicht angeschlossen.
    /// </summary>
    /// <remarks>
    /// Code <see cref="ErrorCodes.BusinessRule.ResourceUnavailable"/> (HTTP 422), Regelname
    /// <c>integration.&lt;port&gt;.unavailable</c> im Metadatum
    /// <see cref="BusinessRuleError.RuleMetadataKey"/>. Am Regelnamen erkennt der Aufrufer, welcher
    /// Port fehlt; der Code allein sagt es nicht.
    /// </remarks>
    /// <param name="port">
    /// Kurzname des Ports in Kleinbuchstaben mit Unterstrichen, zum Beispiel
    /// <c>quotation_handover</c> für <c>IQuotationHandoverSource</c>.
    /// </param>
    /// <returns>Der Fehler; jeder Aufruf liefert ein neues Objekt.</returns>
    public static BusinessRuleError Unavailable(string port)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(port);

        var error = new BusinessRuleError(
            ErrorCodes.BusinessRule.ResourceUnavailable,
            "Diese Funktion steht noch nicht zur Verfügung: Der dafür nötige Teil von Helios ist nicht angeschlossen.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, $"integration.{port}.unavailable");
        return error;
    }
}
