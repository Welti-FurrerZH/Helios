import { type FormEvent, useId, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, DialogTitle, FieldError, FieldHint, Label, TextInput } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type User, usersApi } from './usersApi'

// «Passwort setzen» der Maske «Benutzer» (Original: Schaltfläche «Passwort»).
// Gesetzt wird ein Passwort für die erste Anmeldung; der Benutzer muss es danach durch ein
// eigenes ersetzen. Wer es setzt, kennt das endgültige Passwort also nie.

interface FieldErrors {
  next?: string
  repeat?: string
}

export function SetPasswordDialog(props: {
  user: User
  /** Das Passwort wurde gesetzt; die Maske lädt den Benutzer neu (Versionsmarke, «Passwort gesetzt»). */
  onChanged: () => void
  onClose: () => void
}) {
  const { user, onChanged, onClose } = props
  const { session } = useAuth()
  const minLength = session?.passwordMinLength ?? 0

  const [newPassword, setNewPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)

  const newRef = useRef<HTMLInputElement>(null)
  const repeatRef = useRef<HTMLInputElement>(null)
  const titleId = useId()
  const hintId = useId()

  const onSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) {
      return
    }

    // Prüfungen der Oberfläche; die API prüft dasselbe und mehr noch einmal.
    const errors: FieldErrors = {}
    if (newPassword === '') {
      errors.next = 'Bitte ein Passwort eingeben.'
    } else if (newPassword.length < minLength) {
      errors.next = `Das Passwort muss mindestens ${minLength} Zeichen lang sein.`
    } else if (newPassword !== repeat) {
      errors.repeat = 'Die Wiederholung stimmt nicht mit dem Passwort überein.'
    }
    setFieldErrors(errors)
    setMessage(null)
    if (errors.next ?? errors.repeat) {
      const target = errors.next ? newRef : repeatRef
      target.current?.focus()
      return
    }

    setBusy(true)
    try {
      await usersApi.setPassword(user.id, newPassword)
    } catch (failure) {
      setBusy(false)
      // Der Text der API sagt, woran es liegt (Regeln des Passworts, fehlendes Recht, andere Firma).
      const next = failure instanceof ApiError ? failure.messageFor('NewPassword') : undefined
      if (next) {
        setFieldErrors({ next })
        newRef.current?.focus()
      } else {
        setMessage(failure instanceof Error ? failure.message : 'Das Passwort konnte nicht gesetzt werden.')
      }
      return
    }

    setNewPassword('')
    setRepeat('')
    setBusy(false)
    setDone(true)
    onChanged()
  }

  return (
    <Dialog labelledBy={titleId} onClose={onClose}>
      <div>
        <DialogTitle id={titleId}>Passwort setzen</DialogTitle>
        <p className="mt-1 text-ink-muted">
          für {user.displayName} ({user.userName})
        </p>
      </div>

      {done ? (
        <div className="flex flex-col gap-3.5">
          <p role="status">
            Das Passwort wurde gesetzt. Der Benutzer muss es bei der ersten Anmeldung durch ein eigenes ersetzen.
          </p>
          <DialogActions>
            <Button variant="primary" autoFocus onClick={onClose}>
              Schliessen
            </Button>
          </DialogActions>
        </div>
      ) : (
        <form onSubmit={(event) => void onSubmit(event)} noValidate className="flex flex-col gap-3.5">
          <p id={hintId} className="text-ink-muted">
            Das Passwort gilt nur für die erste Anmeldung: Der Benutzer muss es danach durch ein eigenes ersetzen. Seine
            offenen Sitzungen werden beendet.
          </p>

          {message && (
            <Banner tone="error" role="alert" card>
              {message}
            </Banner>
          )}

          {/* Für Passwortverwaltungen: zu welchem Benutzer das neue Passwort gehört. */}
          <input type="text" name="username" autoComplete="username" value={user.userName} readOnly hidden />

          <div>
            <Label htmlFor={`${titleId}-new`} stacked>
              Neues Passwort
            </Label>
            <TextInput
              id={`${titleId}-new`}
              ref={newRef}
              type="password"
              autoComplete="new-password"
              autoFocus
              aria-invalid={fieldErrors.next ? true : undefined}
              aria-describedby={hintId}
              value={newPassword}
              onChange={(event) => setNewPassword(event.target.value)}
            />
            {fieldErrors.next ? (
              <FieldError role="alert">
                {fieldErrors.next}
              </FieldError>
            ) : (
              minLength > 0 && <FieldHint>Mindestens {minLength} Zeichen, ohne den Benutzernamen.</FieldHint>
            )}
          </div>

          <div>
            <Label htmlFor={`${titleId}-repeat`} stacked>
              Passwort wiederholen
            </Label>
            <TextInput
              id={`${titleId}-repeat`}
              ref={repeatRef}
              type="password"
              autoComplete="new-password"
              aria-invalid={fieldErrors.repeat ? true : undefined}
              value={repeat}
              onChange={(event) => setRepeat(event.target.value)}
            />
            {fieldErrors.repeat && (
              <FieldError role="alert">
                {fieldErrors.repeat}
              </FieldError>
            )}
          </div>

          <DialogActions>
            <Button onClick={onClose} disabled={busy}>
              Abbrechen
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Speichert …' : 'Passwort setzen'}
            </Button>
          </DialogActions>
        </form>
      )}
    </Dialog>
  )
}
