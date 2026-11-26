import { type FormEvent, useId, useRef, useState } from 'react'
import { Banner, Button, DialogActions, DialogTitle, Label, TextInput } from '../../components/ui'
import { useAuth } from './authContext'
import { describeLoginFailure, type LoginFailure } from './loginFailure'
import { ModalDialog } from './ModalDialog'

// Erneute Anmeldung nach einem Sitzungsverlust. Der Rahmen mit den geöffneten Masken bleibt
// dahinter bestehen; darum wird derselbe Benutzer an derselben Firma verlangt und nur das
// Passwort gefragt. Wer sich als jemand anderes anmelden will, gibt die Masken ausdrücklich auf.

interface ReloginDialogProps {
  /**
   * Fragt nach, bevor die geöffneten Masken aufgegeben werden; `false` bricht ab. Der Rahmen weiss,
   * welche Masken nicht gespeicherte Eingaben enthalten.
   */
  confirmDiscard: () => boolean
}

export function ReloginDialog({ confirmDiscard }: ReloginDialogProps) {
  const { session, reauthenticate, discardSession } = useAuth()

  const [password, setPassword] = useState('')
  const [failure, setFailure] = useState<LoginFailure | null>(null)
  const [busy, setBusy] = useState(false)
  const passwordRef = useRef<HTMLInputElement>(null)
  const titleId = useId()

  const onSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) {
      return
    }
    if (password === '') {
      setFailure({ message: 'Bitte das Passwort eingeben.', details: [] })
      passwordRef.current?.focus()
      return
    }

    setBusy(true)
    setFailure(null)
    try {
      // Erfolg: Der Dialog verschwindet, die Masken dahinter sind wieder bedienbar.
      await reauthenticate(password)
    } catch (caught) {
      setPassword('')
      setFailure(describeLoginFailure(caught))
      setBusy(false)
      passwordRef.current?.focus()
    }
  }

  const onOtherUser = () => {
    if (confirmDiscard()) {
      discardSession()
    }
  }

  return (
    <ModalDialog labelledBy={titleId} cover>
      <DialogTitle id={titleId}>Erneut anmelden</DialogTitle>
      <form onSubmit={(event) => void onSubmit(event)} noValidate className="flex flex-col gap-3.5">
        <p className="text-ink-muted">
          Die Sitzung ist abgelaufen oder wurde beendet. Die geöffneten Masken und ihre Eingaben bleiben erhalten, wenn Sie sich als derselbe Benutzer wieder
          anmelden.
        </p>

        {failure && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{failure.message}</p>
            {failure.details.length > 0 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {failure.details.map((detail) => (
                  <li key={detail}>{detail}</li>
                ))}
              </ul>
            )}
          </Banner>
        )}

        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5">
          <dt className="text-ink-subtle">Firma</dt>
          <dd>{session?.companyName}</dd>
          <dt className="text-ink-subtle">Benutzer</dt>
          <dd>{session?.userName}</dd>
        </dl>

        {/* Für Passwortverwaltungen: zu welchem Benutzer das Passwort gehört. */}
        <input type="text" name="username" autoComplete="username" value={session?.userName ?? ''} readOnly hidden />

        <div>
          <Label htmlFor="relogin-password" stacked>
            Passwort
          </Label>
          <TextInput
            id="relogin-password"
            ref={passwordRef}
            type="password"
            autoComplete="current-password"
            autoFocus
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </div>

        <DialogActions>
          <Button onClick={onOtherUser} disabled={busy}>
            Als anderer Benutzer anmelden
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Anmeldung läuft …' : 'Anmelden'}
          </Button>
        </DialogActions>
      </form>
    </ModalDialog>
  )
}
