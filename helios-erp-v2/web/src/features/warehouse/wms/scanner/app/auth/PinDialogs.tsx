import { type FormEvent, useState } from 'react'
import { Banner, Dialog } from '../../../../../../components/ui'
import { failureText, scannerApi, type ScannerSession } from '../scannerApi'
import { TouchButton, touchInputClass, TouchLabel } from '../ui'
import { personnelNumberField, pinField, signInForm } from './signInFields'

// PIN ändern (Entwurf «Scanner-App» 5.2 Schritt 2 und 3) und neue Anmeldung nach Ablauf der Sitzung (WR-S51). Die
// Regeln der PIN prüft der Server (`DevicePinPolicy`, WR-S02); die App zeigt seine Meldungen.

function PinInput({ id, label, value, onChange, autoFocus = false }: { id: string; label: string; value: string; onChange: (value: string) => void; autoFocus?: boolean }) {
  return (
    <div>
      <TouchLabel htmlFor={id}>{label}</TouchLabel>
      <input
        id={id}
        {...pinField}
        autoFocus={autoFocus}
        maxLength={12}
        className={touchInputClass}
        value={value}
        onChange={(event) => onChange(event.target.value.replace(/\D/g, ''))}
      />
    </div>
  )
}

/**
 * «PIN ändern» aus dem Menü, oder erzwungen nach der Anmeldung mit der Start-PIN («Neue PIN» zweimal; die bisherige
 * kennt die App dann noch aus der Anmeldung).
 */
export function ChangePinDialog({
  forced,
  knownCurrentPin,
  onDone,
  onCancel,
  onSignOut,
}: {
  forced: boolean
  knownCurrentPin: string | null
  onDone: () => void
  onCancel: () => void
  onSignOut: () => void
}) {
  const [currentPin, setCurrentPin] = useState('')
  const [newPin, setNewPin] = useState('')
  const [repeat, setRepeat] = useState('')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const askCurrent = knownCurrentPin === null

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const current = knownCurrentPin ?? currentPin
    if (current === '') {
      setProblem('Die bisherige PIN ist erforderlich.')
      return
    }
    if (newPin === '') {
      setProblem('Die neue PIN ist erforderlich.')
      return
    }
    if (newPin !== repeat) {
      setProblem('Die Wiederholung stimmt nicht mit der neuen PIN überein.')
      return
    }
    setBusy(true)
    setProblem(null)
    try {
      await scannerApi.changePin(current, newPin)
      onDone()
    } catch (failure) {
      setProblem(failureText(failure))
      setNewPin('')
      setRepeat('')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog title={forced ? 'Neue PIN' : 'PIN ändern'} dismissible={!forced && !busy} onClose={forced ? undefined : onCancel} cover={forced}>
      <form {...signInForm} className="flex flex-col gap-4" onSubmit={(event) => void submit(event)} noValidate>
        {forced && <p className="text-sm text-ink-muted">Die Start-PIN muss jetzt durch eine eigene PIN ersetzt werden.</p>}
        {problem && (
          <Banner tone="error" card>
            <p className="font-medium">{problem}</p>
          </Banner>
        )}
        {askCurrent && <PinInput id="scanner-pin-current" label="Bisherige PIN" value={currentPin} onChange={setCurrentPin} autoFocus />}
        <PinInput id="scanner-pin-new" label="Neue PIN" value={newPin} onChange={setNewPin} autoFocus={!askCurrent} />
        <PinInput id="scanner-pin-repeat" label="Neue PIN wiederholen" value={repeat} onChange={setRepeat} />
        <div className="flex gap-2">
          {forced ? (
            <TouchButton className="flex-1" disabled={busy} onClick={onSignOut}>
              Abmelden
            </TouchButton>
          ) : (
            <TouchButton className="flex-1" disabled={busy} onClick={onCancel}>
              Abbrechen
            </TouchButton>
          )}
          <TouchButton type="submit" variant="primary" busy={busy} className="flex-1">
            PIN ändern
          </TouchButton>
        </div>
      </form>
    </Dialog>
  )
}

/** WR-S51: Sitzung abgelaufen – PIN (gleiche Personal-Nr.) und weiter; die Scanliste liegt auf dem Server. */
export function ReloginDialog({
  personnelNumber,
  onSignedIn,
  onSignOut,
}: {
  personnelNumber: number | null
  onSignedIn: (session: ScannerSession, pin: string) => void
  onSignOut: () => void
}) {
  const [number, setNumber] = useState(personnelNumber === null ? '' : String(personnelNumber))
  const [pin, setPin] = useState('')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (!/^\d{1,9}$/.test(number) || pin === '') {
      setProblem(pin === '' ? 'Die PIN ist erforderlich.' : 'Die Personal-Nr. ist erforderlich.')
      return
    }
    setBusy(true)
    setProblem(null)
    try {
      const session = await scannerApi.login(Number(number), pin)
      onSignedIn(session, pin)
    } catch (failure) {
      setProblem(failureText(failure))
      setPin('')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog title="Sitzung abgelaufen" dismissible={false} cover>
      <form {...signInForm} className="flex flex-col gap-4" onSubmit={(event) => void submit(event)} noValidate>
        <p className="text-sm text-ink-muted">Bitte mit der PIN neu anmelden. Die erfassten Scans bleiben erhalten.</p>
        {problem && (
          <Banner tone="error" card>
            <p className="font-medium">{problem}</p>
          </Banner>
        )}
        <div>
          <TouchLabel htmlFor="scanner-relogin-number">Personal-Nr.</TouchLabel>
          <input
            id="scanner-relogin-number"
            {...personnelNumberField}
            readOnly={personnelNumber !== null}
            maxLength={9}
            className={touchInputClass}
            value={number}
            onChange={(event) => setNumber(event.target.value.replace(/\D/g, ''))}
          />
        </div>
        <PinInput id="scanner-relogin-pin" label="PIN" value={pin} onChange={setPin} autoFocus />
        <div className="flex gap-2">
          <TouchButton className="flex-1" disabled={busy} onClick={onSignOut}>
            Abmelden
          </TouchButton>
          <TouchButton type="submit" variant="primary" busy={busy} className="flex-1">
            Anmelden
          </TouchButton>
        </div>
      </form>
    </Dialog>
  )
}
