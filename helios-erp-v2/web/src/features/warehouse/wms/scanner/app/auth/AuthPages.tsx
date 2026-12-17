import { type FormEvent, type ReactNode, useId, useState } from 'react'
import { AppBar, Banner, Card, LinkButton, ProductName } from '../../../../../../components/ui'
import { EnvironmentBand } from '../frame'
import { type DeviceEnrollment, failureText, ruleOf, scannerApi, type ScannerSession } from '../scannerApi'
import { TouchButton, touchInputClass, TouchLabel } from '../ui'
import { forgetDevice, readDevice, storeDevice } from './deviceStore'
import { personnelNumberField, pinField, signInForm } from './signInFields'

// Gerät einrichten und Anmelden am Gerät (Entwurf «Scanner-App» 5.1, 5.2; Routen von S2). Kein Schalter
// «Test/Produktiv Datenbank» (W-S03) und keine Einstellungsseite (W-S01): Test und Produktion sind getrennte
// Installationen mit eigener Adresse.

/** Regel des Servers: Gerät nicht eingerichtet oder gesperrt (`DeviceAuthController`). */
export const notRegisteredRule = 'systemadmin.device.not_registered'

function AuthScreen({ title, environmentLabel, children }: { title: string; environmentLabel: string; children: ReactNode }) {
  const titleId = useId()
  return (
    <div className="flex h-full flex-col bg-canvas">
      <AppBar signal={environmentLabel.trim() !== ''}>
        <ProductName />
        <div className="min-w-0 flex-1" />
        <EnvironmentBand label={environmentLabel} />
      </AppBar>
      <main className="flex min-h-0 flex-1 items-start justify-center overflow-auto px-3 pb-6 pt-6">
        <Card as="section" aria-labelledby={titleId} className="w-full max-w-sm p-5">
          <h1 id={titleId} className="mb-4 text-lg font-semibold tracking-tight text-ink">
            {title}
          </h1>
          {children}
        </Card>
      </main>
    </div>
  )
}

/** 5.1 Schritt 3: Einmalcode der Verwaltung (Maske «Handgeräte», 8 Zeichen, 15 Minuten) eingeben. */
export function EnrollPage({ notice, onEnrolled, onBack }: { notice: string | null; onEnrolled: (device: DeviceEnrollment) => void; onBack: () => void }) {
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const [done, setDone] = useState<DeviceEnrollment | null>(null)
  const device = readDevice()

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (code.trim() === '') {
      setProblem('Bitte den Einmalcode eingeben.')
      return
    }
    setBusy(true)
    setProblem(null)
    try {
      const enrolled = await scannerApi.enroll(code.trim())
      storeDevice(enrolled)
      setDone(enrolled)
    } catch (failure) {
      setProblem(failureText(failure))
    } finally {
      setBusy(false)
    }
  }

  if (done) {
    return (
      <AuthScreen title="Gerät einrichten" environmentLabel={done.environmentLabel}>
        <Banner tone="success" card>
          <p className="font-medium">Gerät {done.deviceName} eingerichtet</p>
          {done.companyName && <p className="text-sm">{done.companyName}</p>}
        </Banner>
        <TouchButton variant="primary" className="mt-4 w-full" onClick={() => onEnrolled(done)}>
          Weiter zur Anmeldung
        </TouchButton>
      </AuthScreen>
    )
  }

  return (
    <AuthScreen title="Gerät einrichten" environmentLabel={device?.environmentLabel ?? ''}>
      <form className="flex flex-col gap-4" onSubmit={(event) => void submit(event)} noValidate>
        {(problem ?? notice) && (
          <Banner tone={problem ? 'error' : 'info'} card>
            <p className="font-medium">{problem ?? notice}</p>
          </Banner>
        )}
        <p className="text-sm text-ink-muted">Einmalcode aus der Maske «Handgeräte» der Verwaltung eingeben.</p>
        <div>
          <TouchLabel htmlFor="scanner-enroll-code">Einmalcode</TouchLabel>
          <input
            id="scanner-enroll-code"
            autoFocus
            autoComplete="off"
            autoCapitalize="characters"
            spellCheck={false}
            maxLength={32}
            className={touchInputClass}
            value={code}
            onChange={(event) => setCode(event.target.value)}
          />
        </div>
        <TouchButton type="submit" variant="primary" busy={busy} className="w-full">
          Einrichten
        </TouchButton>
        <LinkButton className="self-start" onClick={onBack}>
          Zur Anmeldung
        </LinkButton>
      </form>
    </AuthScreen>
  )
}

/** 5.2 Schritt 1: «Personal-Nr.», «PIN», «Anmelden»; Firma und Gerätename aus dem Gerät. */
export function LoginPage({
  notice,
  onSignedIn,
  onEnroll,
}: {
  notice: string | null
  onSignedIn: (session: ScannerSession, pin: string) => void
  onEnroll: (notice: string | null) => void
}) {
  const [personnelNumber, setPersonnelNumber] = useState('')
  const [pin, setPin] = useState('')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const device = readDevice()

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const number = Number(personnelNumber.trim())
    if (!/^\d{1,9}$/.test(personnelNumber.trim()) || number <= 0) {
      setProblem('Die Personal-Nr. ist erforderlich.')
      return
    }
    if (pin === '') {
      setProblem('Die PIN ist erforderlich.')
      return
    }
    setBusy(true)
    setProblem(null)
    try {
      const session = await scannerApi.login(number, pin)
      setPin('')
      onSignedIn(session, pin)
    } catch (failure) {
      setPin('')
      if (ruleOf(failure) === notRegisteredRule) {
        forgetDevice()
        onEnroll(failureText(failure))
        return
      }
      setProblem(failureText(failure))
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthScreen title="Anmeldung" environmentLabel={device?.environmentLabel ?? ''}>
      <form {...signInForm} className="flex flex-col gap-4" onSubmit={(event) => void submit(event)} noValidate>
        {device && (
          <p className="text-sm text-ink-muted">
            {device.companyName}
            {device.companyName && ' · '}Gerät {device.deviceName}
          </p>
        )}
        {(problem ?? notice) && (
          <Banner tone={problem ? 'error' : 'info'} card>
            <p className="font-medium">{problem ?? notice}</p>
          </Banner>
        )}
        <div>
          <TouchLabel htmlFor="scanner-personnel-number">Personal-Nr.</TouchLabel>
          <input
            id="scanner-personnel-number"
            autoFocus
            {...personnelNumberField}
            maxLength={9}
            className={touchInputClass}
            value={personnelNumber}
            onChange={(event) => setPersonnelNumber(event.target.value.replace(/\D/g, ''))}
          />
        </div>
        <div>
          <TouchLabel htmlFor="scanner-pin">PIN</TouchLabel>
          <input
            id="scanner-pin"
            {...pinField}
            maxLength={12}
            className={touchInputClass}
            value={pin}
            onChange={(event) => setPin(event.target.value.replace(/\D/g, ''))}
          />
        </div>
        <TouchButton type="submit" variant="primary" busy={busy} className="w-full">
          Anmelden
        </TouchButton>
        <LinkButton className="self-start" onClick={() => onEnroll(null)}>
          Gerät einrichten
        </LinkButton>
      </form>
    </AuthScreen>
  )
}
