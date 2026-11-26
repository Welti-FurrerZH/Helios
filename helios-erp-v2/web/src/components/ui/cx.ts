/** Fügt Klassen zusammen; `false`, `null` und `undefined` fallen weg. */
export function cx(...parts: ReadonlyArray<string | false | null | undefined>): string {
  return parts.filter((part): part is string => typeof part === 'string' && part !== '').join(' ')
}

/**
 * Ob die übergebenen Klassen bereits eine Klasse mit einem der Präfixe enthalten (z. B. `w-`).
 * Damit lässt ein Baustein seinen Vorgabewert weg, statt sich auf die Reihenfolge im CSS zu verlassen.
 */
export function hasClass(className: string | undefined, ...prefixes: readonly string[]): boolean {
  if (!className) {
    return false
  }
  return className.split(/\s+/).some((entry) => {
    // Varianten wie `lg:w-96` zählen nicht: Sie gelten nur unter ihrer Bedingung.
    return prefixes.some((prefix) => entry.startsWith(prefix))
  })
}
