namespace Helios.Shared.Application.Errors;

/// <summary>
/// Zentrale Sammlung aller Fehlercodes. Format: <c>helios.&lt;bereich&gt;.&lt;fehler&gt;</c>.
/// Die Codes sind Teil des öffentlichen API-Vertrags und dürfen nachträglich
/// nicht mehr verändert werden.
/// </summary>
public static class ErrorCodes
{
    /// <summary>Fehlercodes der Eingabevalidierung.</summary>
    public static class Validation
    {
        /// <summary>Sammelfehler einer fehlgeschlagenen Validierung.</summary>
        public const string Failed = "helios.validation.failed";

        /// <summary>Pflichtfeld fehlt.</summary>
        public const string Required = "helios.validation.required";

        /// <summary>Wert entspricht nicht dem erwarteten Format.</summary>
        public const string InvalidFormat = "helios.validation.invalid_format";

        /// <summary>Wert liegt aussserhalb des zulässigen Bereichs.</summary>
        public const string OutOfRange = "helios.validation.out_of_range";

        /// <summary>Zeichenkette ist zu lang.</summary>
        public const string TooLong = "helios.validation.too_long";

        /// <summary>Zeichenkette ist zu kurz.</summary>
        public const string TooShort = "helios.validation.too_short";
    }

    /// <summary>Allgemeine Ressourcen-Fehlercodes.</summary>
    public static class Resource
    {
        /// <summary>Ressource wurde nicht gefunden.</summary>
        public const string NotFound = "helios.resource.not_found";

        /// <summary>Ressource existiert bereits.</summary>
        public const string AlreadyExists = "helios.resource.already_exists";

        /// <summary>Ressource wurde zwischenzeitlich geändert.</summary>
        public const string Conflict = "helios.resource.conflict";

        /// <summary>Ressource ist gesperrt.</summary>
        public const string Locked = "helios.resource.locked";
    }

    /// <summary>Fehlercodes zu Authentifizierung und Autorisierung.</summary>
    public static class Security
    {
        /// <summary>Kein oder ungültiges Zugriffstoken.</summary>
        public const string Unauthorized = "helios.security.unauthorized";

        /// <summary>Zugriff durch fehlende Berechtigung verweigert.</summary>
        public const string Forbidden = "helios.security.forbidden";

        /// <summary>Mandantenkontext fehlt oder ist ungültig.</summary>
        public const string TenantMissing = "helios.security.tenant_missing";
    }

    /// <summary>Fehlercodes verletzter Geschäftsregeln.</summary>
    public static class BusinessRule
    {
        /// <summary>Allgemeine Verletzung einer Geschäftsregel.</summary>
        public const string Violated = "helios.business_rule.violated";

        /// <summary>Statusübergang ist nicht erlaubt.</summary>
        public const string InvalidStateTransition = "helios.business_rule.invalid_state_transition";

        /// <summary>Beträge unterschiedlicher Währungen können nicht verrechnet werden.</summary>
        public const string CurrencyMismatch = "helios.business_rule.currency_mismatch";

        /// <summary>Ressource ist im gewünschten Zeitraum nicht verfügbar.</summary>
        public const string ResourceUnavailable = "helios.business_rule.resource_unavailable";
    }

    /// <summary>Technische Fehlercodes.</summary>
    public static class Technical
    {
        /// <summary>Unerwarteter interner Fehler.</summary>
        public const string Unexpected = "helios.technical.unexpected";

        /// <summary>Ein externer Dienst ist nicht erreichbar.</summary>
        public const string ExternalServiceUnavailable = "helios.technical.external_service_unavailable";

        /// <summary>Die Operation wurde abgebrochen.</summary>
        public const string Cancelled = "helios.technical.cancelled";
    }
}
