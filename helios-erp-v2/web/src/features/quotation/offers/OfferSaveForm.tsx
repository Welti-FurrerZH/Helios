import type { ReactNode } from 'react'

/** Wie die Maske speichert: «Speichern» der Werkzeugleiste, hier auch Enter in einem Feld. */
export interface OfferSaving {
  onSave: () => void
  canSave: boolean
}

/**
 * Formular um eigene Felder der Maske «Offerte»: Enter in einem Feld speichert über die verborgene
 * Absende-Schaltfläche wie in allen Masken. Die Teile der anderen Pakete stehen bewusst ausserhalb
 * dieser Formulare (sie haben eigene), damit Formulare nie ineinander liegen.
 */
export function OfferSaveForm(props: { saving: OfferSaving; label: string; className?: string; children: ReactNode }) {
  return (
    <form
      aria-label={props.label}
      className={props.className}
      onSubmit={(event) => {
        event.preventDefault()
        props.saving.onSave()
      }}
    >
      {props.children}
      {/* Die sichtbare Schaltfläche dazu steht in der Werkzeugleiste. */}
      <button type="submit" hidden disabled={!props.saving.canSave} />
    </form>
  )
}
