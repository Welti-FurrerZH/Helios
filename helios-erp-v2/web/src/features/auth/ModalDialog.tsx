import type { ReactNode } from 'react'
import { Dialog } from '../../components/ui'

interface ModalDialogProps {
  labelledBy: string
  /** Escape schliesst den Dialog nur, solange das erlaubt ist (z. B. nicht während eines laufenden Aufrufs). */
  dismissible?: boolean
  /** Wird gerufen, wenn der Benutzer den Dialog schliessen will. Fehlt die Angabe, lässt er sich nicht schliessen. */
  onClose?: () => void
  /** Deckt die Anwendung dahinter vollständig ab, statt sie nur abzudunkeln. */
  cover?: boolean
  children: ReactNode
}

/**
 * Modaler Dialog der Anmeldung. Verhalten und Aussehen stammen vom Baustein `Dialog`
 * (`components/ui`): Der Browser hält den Fokus im Dialog und sperrt alles dahinter; nach dem
 * Schliessen steht der Fokus wieder dort, wo er vor dem Öffnen stand. Die Überschrift steht im
 * Inhalt (`DialogTitle`) und trägt die `id` aus `labelledBy`.
 */
export function ModalDialog({ labelledBy, dismissible = true, onClose, cover = false, children }: ModalDialogProps) {
  return (
    <Dialog labelledBy={labelledBy} dismissible={dismissible} onClose={onClose} cover={cover}>
      {children}
    </Dialog>
  )
}
