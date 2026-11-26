namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Basisklasse aller fachlichen Ausnahmen der Domain-Schicht. Jede Ausnahme
/// trägt einen stabilen, maschinenlesbaren <see cref="Code"/>.
/// </summary>
public abstract class DomainException : Exception
{
    /// <summary>Erzeugt eine Domänen-Ausnahme.</summary>
    /// <param name="code">Stabiler Fehlercode (z. B. <c>helios.domain.invalid_value</c>).</param>
    /// <param name="message">Menschenlesbare Beschreibung.</param>
    protected DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Erzeugt eine Domänen-Ausnahme mit innerer Ausnahme.</summary>
    /// <param name="code">Stabiler Fehlercode.</param>
    /// <param name="message">Menschenlesbare Beschreibung.</param>
    /// <param name="innerException">Ursprüngliche Ausnahme.</param>
    protected DomainException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>Stabiler, maschinenlesbarer Fehlercode.</summary>
    public string Code { get; }
}
