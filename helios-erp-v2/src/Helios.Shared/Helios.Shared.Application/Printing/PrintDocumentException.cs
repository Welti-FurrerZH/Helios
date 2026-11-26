namespace Helios.Shared.Application.Printing;

/// <summary>
/// Das Druckdokument lässt sich nicht darstellen: ungültige Masse, ungültiges Bild oder eine
/// überschrittene Grenze. Die Meldung ist deutsch und für die Anzeige gedacht.
/// </summary>
public sealed class PrintDocumentException(string message) : Exception(message);
