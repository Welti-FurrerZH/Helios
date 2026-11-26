namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Wird geworfen, wenn Geldbeträge unterschiedlicher Währungen verrechnet
/// oder verglichen werden sollen.
/// </summary>
public sealed class CurrencyMismatchException : DomainException
{
    /// <summary>Fehlercode dieser Ausnahme.</summary>
    public const string ErrorCode = "helios.domain.currency_mismatch";

    /// <summary>Erzeugt die Ausnahme.</summary>
    /// <param name="expectedCurrency">Erwarteter Währungscode.</param>
    /// <param name="actualCurrency">Tatsächlich übergebener Währungscode.</param>
    public CurrencyMismatchException(string expectedCurrency, string actualCurrency)
        : base(
            ErrorCode,
            $"Operationen sind nur mit identischen Währungen erlaubt. Erwartet: '{expectedCurrency}', erhalten: '{actualCurrency}'.")
    {
        ExpectedCurrency = expectedCurrency;
        ActualCurrency = actualCurrency;
    }

    /// <summary>Erwarteter Währungscode.</summary>
    public string ExpectedCurrency { get; }

    /// <summary>Tatsächlich übergebener Währungscode.</summary>
    public string ActualCurrency { get; }
}
