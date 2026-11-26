import { type HTMLAttributes, type ReactNode, useEffect, useId, useLayoutEffect, useRef } from 'react'
import { cx } from './cx'

// Modaler Dialog: Karte mit Schatten über abgedunkeltem Grund.
//
//   <Dialog title="Passwort setzen" dismissible={!busy} onClose={onClose}>
//     <p>…</p>
//     <DialogActions>
//       <Button onClick={onClose}>Abbrechen</Button>
//       <Button variant="primary" type="submit">Passwort setzen</Button>
//     </DialogActions>
//   </Dialog>

export interface DialogProps {
  /** Titel des Dialogs; er wird als Überschrift gezeigt und benennt den Dialog für Vorlesehilfen. */
  title?: ReactNode
  /** Statt `title`: `id` einer Überschrift im Inhalt (`DialogTitle`), die den Dialog benennt. */
  labelledBy?: string
  /** Escape schliesst den Dialog nur, solange das erlaubt ist (z. B. nicht während eines laufenden Aufrufs). */
  dismissible?: boolean
  /** Wird gerufen, wenn der Benutzer den Dialog schliessen will. Fehlt die Angabe, lässt er sich nicht schliessen. */
  onClose?: () => void
  /** Deckt die Anwendung dahinter vollständig ab, statt sie nur abzudunkeln. */
  cover?: boolean
  /** Breite: `sm` 24rem (Vorgabe), `md` 32rem, `lg` 48rem, `xl` 64rem (Suchdialoge mit zwei Spalten Kriterien). */
  size?: 'sm' | 'md' | 'lg' | 'xl'
  children: ReactNode
}

const sizes = { sm: 'max-w-sm', md: 'max-w-lg', lg: 'max-w-3xl', xl: 'max-w-5xl' } as const

/**
 * Modaler Dialog auf Basis von `<dialog>`: Der Browser hält den Fokus im Dialog und sperrt alles
 * dahinter. Nach dem Schliessen steht der Fokus wieder dort, wo er vor dem Öffnen stand.
 * Der Dialog ist offen, solange er eingehängt ist; geschlossen wird er, indem die Maske ihn nicht mehr ausgibt.
 */
export function Dialog({ title, labelledBy, dismissible = true, onClose, cover = false, size = 'sm', children }: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null)
  const focusBefore = useRef<Element | null>(null)
  const titleId = useId()
  const mayClose = dismissible && onClose !== undefined

  useLayoutEffect(() => {
    const dialog = ref.current
    if (!dialog) {
      return undefined
    }
    focusBefore.current = document.activeElement
    if (!dialog.open) {
      dialog.showModal()
    }
    return () => dialog.close()
  }, [])

  // Erst nach dem Abbau des Dialogs ist die Anwendung dahinter wieder bedienbar und nimmt den Fokus an.
  useEffect(
    () => () => {
      const target = focusBefore.current
      if (target instanceof HTMLElement && target.isConnected) {
        target.focus()
      }
    },
    [],
  )

  return (
    <dialog
      ref={ref}
      aria-labelledby={labelledBy ?? (title !== undefined ? titleId : undefined)}
      onCancel={(event) => {
        event.preventDefault()
        if (mayClose) {
          onClose()
        }
      }}
      onClose={() => {
        // Der Browser kann den Dialog auch selbst schliessen (z. B. zweimal Escape kurz nacheinander).
        // Dann muss die Anwendung nachziehen, sonst gälte er für sie weiter als offen – oder ihn
        // wieder öffnen, wenn er gerade nicht geschlossen werden darf.
        const dialog = ref.current
        if (!dialog || dialog.open) {
          return
        }
        if (mayClose) {
          onClose()
        } else if (dialog.isConnected) {
          dialog.showModal()
        }
      }}
      className={cx(
        'm-auto w-full rounded-card border border-line bg-surface-raised p-6 text-sm text-ink shadow-dialog',
        sizes[size],
        cover ? 'backdrop:bg-canvas' : 'backdrop:bg-scrim',
      )}
    >
      <div className="flex flex-col gap-4">
        {title !== undefined && <DialogTitle id={titleId}>{title}</DialogTitle>}
        {children}
      </div>
    </dialog>
  )
}

/** Überschrift eines Dialogs (`h2`). Nur nötig, wenn der Dialog seinen Titel nicht über `title` erhält. */
export function DialogTitle({ className, ...rest }: HTMLAttributes<HTMLHeadingElement>) {
  return <h2 className={cx('text-base font-semibold tracking-tight text-ink', className)} {...rest} />
}

/** Zeile der Schaltflächen am Fuss eines Dialogs: rechtsbündig, Hauptaktion zuletzt. */
export function DialogActions({ className, ...rest }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cx('mt-2 flex flex-wrap justify-end gap-2', className)} {...rest} />
}
