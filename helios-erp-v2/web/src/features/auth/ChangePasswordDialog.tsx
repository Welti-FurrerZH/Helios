import { type FormEvent, type Ref, useId, useRef, useState } from 'react'
import { Banner, Button, DialogActions, DialogTitle, FieldError, FieldHint, Label, TextInput } from '../../components/ui'
import { ApiError } from '../../lib/api'
import { AuthFrame } from './AuthFrame'
import { authApi } from './authApi'
import { useAuth } from './authContext'
import { ModalDialog } from './ModalDialog'

// «Passwort ändern». Zwei Erscheinungsformen:
// - frei aufgerufen aus dem Benutzermenü: Dialog über der Anwendung, schliessbar;
// - erzwungen (`forced`), wenn die Sitzung `mustChangePassword` meldet: eigene Seite ohne den
//   Rest der Anwendung, nicht schliessbar; als einzige Alternative gibt es «Abmelden».
//   Stehen dahinter bereits geöffnete Masken (die Pflicht kam nach einer erneuten Anmeldung),
//   erscheint dasselbe als Dialog über dem gesperrten Rahmen (`overlay`), damit sie erhalten bleiben.

interface FieldErrors {
  current?: string
  next?: string
  repeat?: string
}

interface ChangePasswordDialogProps {
  forced?: boolean
  /** Nur mit `forced`: als Dialog über dem bestehenden Rahmen statt als eigene Seite. */
  overlay?: boolean
  onClose?: () => void
  /** Nur mit `forced`: fragt vor «Abmelden» nach, wenn dabei Eingaben verloren gingen; `false` bricht ab. */
  confirmSignOut?: () => boolean
}

export function ChangePasswordDialog({ forced = false, overlay = false, onClose, confirmSignOut }: ChangePasswordDialogProps) {
  const { session, signOut, refreshSession } = useAuth()
  const minLength = session?.passwordMinLength ?? 0

  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  // Das Passwort ist geändert, aber die Sitzung liess sich danach nicht neu lesen.
  const [sessionUnconfirmed, setSessionUnconfirmed] = useState(false)

  const currentRef = useRef<HTMLInputElement>(null)
  const newRef = useRef<HTMLInputElement>(null)
  const repeatRef = useRef<HTMLInputElement>(null)
  const titleId = useId()

  const onSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) {
      return
    }

    // Prüfungen der Oberfläche; die API prüft dasselbe und mehr noch einmal.
    const errors: FieldErrors = {}
    if (currentPassword === '') {
      errors.current = 'Bitte das alte Passwort eingeben.'
    }
    if (newPassword === '') {
      errors.next = 'Bitte ein neues Passwort eingeben.'
    } else if (newPassword.length < minLength) {
      errors.next = `Das neue Passwort muss mindestens ${minLength} Zeichen lang sein.`
    } else if (newPassword !== repeat) {
      errors.repeat = 'Die Wiederholung stimmt nicht mit dem neuen Passwort überein.'
    }
    setFieldErrors(errors)
    setMessage(null)
    if (errors.current ?? errors.next ?? errors.repeat) {
      const target = errors.current ? currentRef : errors.next ? newRef : repeatRef
      target.current?.focus()
      return
    }

    setBusy(true)
    try {
      await authApi.changePassword(currentPassword, newPassword)
    } catch (failure) {
      setBusy(false)
      if (!(failure instanceof ApiError)) {
        setMessage('Das Passwort konnte nicht geändert werden.')
        return
      }
      const current = failure.messageFor('CurrentPassword')
      const next = failure.messageFor('NewPassword')
      setFieldErrors({ current, next })
      if (!current && !next) {
        setMessage(failure.message)
      }
      if (current) {
        setCurrentPassword('')
        currentRef.current?.focus()
      } else if (next) {
        newRef.current?.focus()
      }
      return
    }

    setCurrentPassword('')
    setNewPassword('')
    setRepeat('')
    if (forced) {
      await confirmSession()
    } else {
      setBusy(false)
      setDone(true)
    }
  }

  // Nach der erzwungenen Änderung meldet die Sitzung kein `mustChangePassword` mehr; die Anwendung
  // erscheint. Lässt sich die Sitzung nicht lesen, darf nicht wieder das leere Formular dastehen:
  // Das Passwort IST geändert, und das alte noch einmal einzugeben, zählte als Fehlversuch.
  const confirmSession = async () => {
    setBusy(true)
    const confirmed = await refreshSession()
    setBusy(false)
    setSessionUnconfirmed(!confirmed)
  }

  const onSignOut = () => {
    if (confirmSignOut && !confirmSignOut()) {
      return
    }
    setMessage(null)
    signOut().catch((failure: unknown) => {
      setMessage(`Die Abmeldung ist fehlgeschlagen: ${failure instanceof Error ? failure.message : String(failure)}`)
    })
  }

  const form = sessionUnconfirmed ? (
    <div className="flex flex-col gap-3.5">
      <Banner tone="warning" role="alert" card>
        Das Passwort wurde geändert. Bitte die Seite neu laden.
      </Banner>
      <DialogActions>
        <Button onClick={() => void confirmSession()} disabled={busy}>
          {busy ? 'Prüft …' : 'Erneut prüfen'}
        </Button>
        <Button variant="primary" autoFocus onClick={() => window.location.reload()} disabled={busy}>
          Seite neu laden
        </Button>
      </DialogActions>
    </div>
  ) : (
    <form onSubmit={(event) => void onSubmit(event)} noValidate className="flex flex-col gap-3.5">
      {forced && <p className="text-ink-muted">Das Passwort muss geändert werden, bevor weitergearbeitet werden kann.</p>}

      {message && (
        <Banner tone="error" role="alert" card>
          {message}
        </Banner>
      )}

      {/* Für Passwortverwaltungen: zu welchem Benutzer das neue Passwort gehört. */}
      <input type="text" name="username" autoComplete="username" value={session?.userName ?? ''} readOnly hidden />

      <PasswordField
        id="pw-current"
        label="Altes Passwort"
        autoComplete="current-password"
        autoFocus
        inputRef={currentRef}
        value={currentPassword}
        onChange={setCurrentPassword}
        error={fieldErrors.current}
      />
      <PasswordField
        id="pw-new"
        label="Neues Passwort"
        autoComplete="new-password"
        inputRef={newRef}
        value={newPassword}
        onChange={setNewPassword}
        error={fieldErrors.next}
        hint={minLength > 0 ? `Mindestens ${minLength} Zeichen.` : undefined}
      />
      <PasswordField
        id="pw-repeat"
        label="Neues Passwort wiederholen"
        autoComplete="new-password"
        inputRef={repeatRef}
        value={repeat}
        onChange={setRepeat}
        error={fieldErrors.repeat}
      />

      <DialogActions>
        {forced ? (
          <Button onClick={onSignOut} disabled={busy}>
            Abmelden
          </Button>
        ) : (
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
        )}
        <Button type="submit" variant="primary" disabled={busy}>
          {busy ? 'Speichert …' : 'Passwort ändern'}
        </Button>
      </DialogActions>
    </form>
  )

  if (forced && !overlay) {
    return <AuthFrame title="Passwort ändern">{form}</AuthFrame>
  }

  if (forced) {
    return (
      <ModalDialog labelledBy={titleId} cover>
        <DialogTitle id={titleId}>Passwort ändern</DialogTitle>
        {form}
      </ModalDialog>
    )
  }

  // Solange die Änderung läuft, lässt sich der Dialog nicht schliessen (auch nicht mit Escape):
  // Ihr Ausgang muss sichtbar bleiben.
  return (
    <ModalDialog labelledBy={titleId} dismissible={!busy} onClose={onClose}>
      <DialogTitle id={titleId}>Passwort ändern</DialogTitle>
      {done ? (
        <div className="flex flex-col gap-3.5">
          <p role="status">Das Passwort wurde geändert.</p>
          <DialogActions>
            <Button variant="primary" autoFocus onClick={onClose}>
              Schliessen
            </Button>
          </DialogActions>
        </div>
      ) : (
        form
      )}
    </ModalDialog>
  )
}

function PasswordField(props: {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  autoComplete: 'current-password' | 'new-password'
  inputRef: Ref<HTMLInputElement>
  autoFocus?: boolean
  error?: string
  hint?: string
}) {
  const describedBy = props.error ? `${props.id}-error` : props.hint ? `${props.id}-hint` : undefined
  return (
    <div>
      <Label htmlFor={props.id} stacked>
        {props.label}
      </Label>
      <TextInput
        id={props.id}
        ref={props.inputRef}
        type="password"
        autoComplete={props.autoComplete}
        autoFocus={props.autoFocus}
        aria-invalid={props.error ? true : undefined}
        aria-describedby={describedBy}
        value={props.value}
        onChange={(event) => props.onChange(event.target.value)}
      />
      {props.error ? (
        <FieldError id={`${props.id}-error`} role="alert">
          {props.error}
        </FieldError>
      ) : (
        props.hint && <FieldHint id={`${props.id}-hint`}>{props.hint}</FieldHint>
      )}
    </div>
  )
}
