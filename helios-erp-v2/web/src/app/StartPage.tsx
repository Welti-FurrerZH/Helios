import type { SessionInfo } from '../features/auth/authApi'
import { CurrentNotices } from '../features/systemadmin/notices/CurrentNotices'

// Startseite: erscheint, solange keine Maske geöffnet ist. Sie zeigt die heute gültigen internen
// Mitteilungen der Firma (im Original die Reiter «Interne Mitteilungen» des Dashboards). Die Masken
// öffnet man wie im Original über das Menü oben (Stammdaten, Geschäft, Extra, Hilfe).

interface StartPageProps {
  session: SessionInfo
}

export function StartPage({ session }: StartPageProps) {
  return (
    <div className="h-full overflow-auto bg-canvas px-6 py-6">
      <div className="max-w-3xl">
        <h1 className="text-xl font-semibold tracking-tight text-ink">Willkommen, {session.displayName}</h1>
        <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-ink">
          <dt className="text-ink-subtle">Rolle</dt>
          <dd>{session.roleName || '–'}</dd>
          <dt className="text-ink-subtle">Firma</dt>
          <dd>{session.companyName}</dd>
        </dl>

        <CurrentNotices />
      </div>
    </div>
  )
}
