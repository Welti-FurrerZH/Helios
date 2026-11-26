import { useQuery } from '@tanstack/react-query'
import { type FormEvent, useEffect, useMemo, useRef, useState } from 'react'
import { Banner, BannerAction, Button, Label, Select, TextInput } from '../../components/ui'
import { AuthFrame } from './AuthFrame'
import { authApi, companiesQueryKey } from './authApi'
import { useAuth } from './authContext'
import { describeLoginFailure, type LoginFailure } from './loginFailure'

// Anmeldung (Original: Anmeldedialog mit Firma, Benutzer, Passwort).
// Das Passwort lebt nur im Eingabefeld: Es wird nirgends abgelegt und nach einem
// Fehlversuch geleert. Gemerkt wird einzig die zuletzt gewählte Firma.

const lastCompanyStorageKey = 'helios.lastCompanyId'

function readLastCompany(): string | null {
  try {
    return window.localStorage.getItem(lastCompanyStorageKey)
  } catch {
    // Speicher gesperrt (z. B. privates Fenster): dann eben ohne Vorauswahl.
    return null
  }
}

function rememberCompany(companyId: string) {
  try {
    window.localStorage.setItem(lastCompanyStorageKey, companyId)
  } catch {
    // Ohne Speicher gibt es beim nächsten Mal keine Vorauswahl.
  }
}

export function LoginPage() {
  const { signIn } = useAuth()
  const companies = useQuery({ queryKey: companiesQueryKey, queryFn: authApi.companies, staleTime: 5 * 60_000 })

  // `null` heisst: Der Benutzer hat noch nicht selbst gewählt, es gilt die Vorauswahl.
  const [chosenCompanyId, setChosenCompanyId] = useState<string | null>(null)
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [failure, setFailure] = useState<LoginFailure | null>(null)
  const [busy, setBusy] = useState(false)

  const companyRef = useRef<HTMLSelectElement>(null)
  const userRef = useRef<HTMLInputElement>(null)
  const passwordRef = useRef<HTMLInputElement>(null)

  const companyList = companies.data
  const preselectedCompanyId = useMemo(() => {
    if (!companyList) {
      return ''
    }
    const only = companyList.length === 1 ? companyList[0] : undefined
    if (only) {
      return only.id
    }
    const last = readLastCompany()
    return last !== null && companyList.some((company) => company.id === last) ? last : ''
  }, [companyList])
  const companyId = chosenCompanyId ?? preselectedCompanyId

  // Der Fokus steht auf «Benutzer». Muss zuerst eine Firma gewählt werden, wandert er dorthin –
  // aber nur, solange noch nichts eingegeben wurde.
  useEffect(() => {
    if (companyList && companyList.length > 1 && preselectedCompanyId === '' && document.activeElement === userRef.current && userRef.current?.value === '') {
      companyRef.current?.focus()
    }
  }, [companyList, preselectedCompanyId])

  const onSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) {
      return
    }
    if (companyId === '') {
      setFailure({ message: 'Bitte eine Firma wählen.', details: [] })
      companyRef.current?.focus()
      return
    }
    const name = userName.trim()
    if (name === '') {
      setFailure({ message: 'Bitte den Benutzer eingeben.', details: [] })
      userRef.current?.focus()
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
      await signIn({ userName: name, password, companyId })
      // Erfolg: Die Seite wird gleich durch die Anwendung ersetzt.
      rememberCompany(companyId)
    } catch (caught) {
      setPassword('')
      setFailure(describeLoginFailure(caught))
      setBusy(false)
      passwordRef.current?.focus()
    }
  }

  return (
    <AuthFrame title="Anmelden">
      <form onSubmit={(event) => void onSubmit(event)} noValidate className="flex flex-col gap-3.5">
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

        {companies.isError && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">Die Firmen konnten nicht geladen werden: {companies.error.message}</p>
            <BannerAction onClick={() => void companies.refetch()}>Erneut versuchen</BannerAction>
          </Banner>
        )}

        <div>
          <Label htmlFor="login-company" stacked>
            Firma
          </Label>
          <Select
            id="login-company"
            ref={companyRef}
            value={companyId}
            disabled={!companyList || companyList.length === 0}
            onChange={(event) => setChosenCompanyId(event.target.value)}
          >
            {companies.isPending && <option value="">Lädt …</option>}
            {companyList && companyList.length === 0 && <option value="">Keine Firma verfügbar</option>}
            {companyList && companyList.length > 1 && <option value="">Bitte wählen …</option>}
            {companyList?.map((company) => (
              <option key={company.id} value={company.id}>
                {company.name}
              </option>
            ))}
          </Select>
        </div>

        <div>
          <Label htmlFor="login-user" stacked>
            Benutzer
          </Label>
          <TextInput
            id="login-user"
            ref={userRef}
            autoFocus
            autoComplete="username"
            autoCapitalize="none"
            spellCheck={false}
            value={userName}
            onChange={(event) => setUserName(event.target.value)}
          />
        </div>

        <div>
          <Label htmlFor="login-password" stacked>
            Passwort
          </Label>
          <TextInput
            id="login-password"
            ref={passwordRef}
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </div>

        <Button type="submit" variant="primary" size="lg" className="mt-2" disabled={busy}>
          {busy ? 'Anmeldung läuft …' : 'Anmelden'}
        </Button>
      </form>
    </AuthFrame>
  )
}
