import { type FormEvent, useId, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, DialogTitle, FieldError, FieldHint, Label, TextInput } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { devicePinApi } from '../devices/devicesApi'
import type { User } from './usersApi'

// «PIN setzen» der Maske «Benutzer» (neu, C-095): Start-PIN für die Anmeldung an Handgeräten mit
// Personal-Nr. und PIN. Der Benutzer muss sie bei der ersten Anmeldung am Gerät durch eine eigene
// ersetzen; wer sie setzt, kennt die endgültige PIN also nie. Die PIN wird nie angezeigt.

const pinLength = 6

interface FieldErrors {
  next?: string
  repeat?: string
}

export function SetDevicePinDialog(props: {
  user: User
  /** Die PIN wurde gesetzt; die Maske liest den Stand der PIN neu. */
  onChanged: () => void
  onClose: () => void
}) {
  const { user, onChanged, onClose } = props

  const [pin, setPin] = useState('')
  const [repeat, setRepeat] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)

  const pinRef = useRef<HTMLInputElement>(null)
  const repeatRef = useRef<HTMLInputElement>(null)
  const titleId = useId()
  const hintId = useId()

  const onSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) {
      return
    }

    // Prüfungen der Oberfläche; die API prüft dieselben Regeln und mehr (Folgen, Personal-Nr.) noch einmal.
    const errors: FieldErrors = {}
    if (!new RegExp(`^\\d{${pinLength}}$`).test(pin)) {
      errors.next = `Die PIN muss aus genau ${pinLength} Ziffern bestehen.`
    } else if (pin !== repeat) {
      errors.repeat = 'Die Wiederholung stimmt nicht mit der PIN überein.'
    }
    setFieldErrors(errors)
    setMessage(null)
    if (errors.next ?? errors.repeat) {
      ;(errors.next ? pinRef : repeatRef).current?.focus()
      return
    }

    setBusy(true)
    try {
      await devicePinApi.set(user.id, pin)
    } catch (failure) {
      setBusy(false)
      const next = failure instanceof ApiError ? failure.messageFor('NewPin') : undefined
      if (next) {
        setFieldErrors({ next })
        pinRef.current?.focus()
      } else {
        setMessage(failure instanceof Error ? failure.message : 'Die PIN konnte nicht gesetzt werden.')
      }
      return
    }

    setPin('')
    setRepeat('')
    setBusy(false)
    setDone(true)
    onChanged()
  }

  const digitsOnly = (value: string) => value.replace(/\D/g, '').slice(0, pinLength)

  return (
    <Dialog labelledBy={titleId} onClose={onClose} dismissible={!busy}>
      <div>
        <DialogTitle id={titleId}>PIN setzen</DialogTitle>
        <p className="mt-1 text-ink-muted">
          für {user.displayName} ({user.userName}
          {user.abacusNumber !== null ? `, Personal-Nr. ${user.abacusNumber}` : ''})
        </p>
      </div>

      {done ? (
        <div className="flex flex-col gap-3.5">
          <p role="status">Die PIN wurde gesetzt. Der Benutzer muss sie bei der ersten Anmeldung am Handgerät durch eine eigene ersetzen.</p>
          <DialogActions>
            <Button variant="primary" autoFocus onClick={onClose}>
              Schliessen
            </Button>
          </DialogActions>
        </div>
      ) : (
        <form onSubmit={(event) => void onSubmit(event)} noValidate className="flex flex-col gap-3.5">
          <p id={hintId} className="text-ink-muted">
            Die PIN gilt 7 Tage und nur für die erste Anmeldung am Handgerät. Laufende Sitzungen des Benutzers an Handgeräten werden
            beendet.
          </p>

          {message && (
            <Banner tone="error" role="alert" card>
              {message}
            </Banner>
          )}

          <div>
            <Label htmlFor={`${titleId}-pin`} stacked>
              Start-PIN
            </Label>
            <TextInput
              id={`${titleId}-pin`}
              ref={pinRef}
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={pinLength}
              autoFocus
              mono
              className="w-32"
              aria-invalid={fieldErrors.next ? true : undefined}
              aria-describedby={hintId}
              value={pin}
              onChange={(event) => setPin(digitsOnly(event.target.value))}
            />
            {fieldErrors.next ? (
              <FieldError role="alert">{fieldErrors.next}</FieldError>
            ) : (
              <FieldHint>{pinLength} Ziffern, keine Folge wie 1 2 3 …, nicht lauter gleiche Ziffern, nicht die Personal-Nr.</FieldHint>
            )}
          </div>

          <div>
            <Label htmlFor={`${titleId}-repeat`} stacked>
              PIN wiederholen
            </Label>
            <TextInput
              id={`${titleId}-repeat`}
              ref={repeatRef}
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={pinLength}
              mono
              className="w-32"
              aria-invalid={fieldErrors.repeat ? true : undefined}
              value={repeat}
              onChange={(event) => setRepeat(digitsOnly(event.target.value))}
            />
            {fieldErrors.repeat && <FieldError role="alert">{fieldErrors.repeat}</FieldError>}
          </div>

          <DialogActions>
            <Button onClick={onClose} disabled={busy}>
              Abbrechen
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Speichert …' : 'PIN setzen'}
            </Button>
          </DialogActions>
        </form>
      )}
    </Dialog>
  )
}
