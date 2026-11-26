import { useQuery } from '@tanstack/react-query'
import { Card, CardHeader, LinkButton, ListMessage, PaneTitle } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { currentNoticesQueryKey, noticesApi } from './noticesApi'

// Block «Interne Mitteilungen» der Startseite (Original: Reiter «Interne Mitteilungen» des
// Dashboards, je Mitteilung ein Reiter). Gezeigt werden die heute gültigen Mitteilungen der
// Firma in der Reihenfolge «Sortierung»; jeder angemeldete Benutzer darf sie lesen.
//
// Sicherheit: Titel und Text stammen von Benutzern und werden allen gezeigt. Sie werden
// ausschliesslich als Text ausgegeben (React maskiert ihn); Zeilenumbrüche bleiben über CSS
// erhalten. Hier darf nie HTML aus einer Mitteilung in die Seite gelangen.

export function CurrentNotices() {
  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: currentNoticesQueryKey,
    queryFn: noticesApi.current,
    // Die Startseite zeigt beim Öffnen immer den aktuellen Stand.
    staleTime: 0,
  })
  const notices = data ?? []

  return (
    <Card as="section" aria-labelledby="start-notices" className="mt-6 overflow-hidden">
      <CardHeader
        id="start-notices"
        title="Interne Mitteilungen"
        actions={
          <LinkButton onClick={() => void refetch()} disabled={isFetching}>
            {isFetching ? 'Lädt …' : 'Aktualisieren'}
          </LinkButton>
        }
      />
      {isLoading ? (
        <ListMessage loading>Lädt …</ListMessage>
      ) : error && data === undefined ? (
        <p role="alert" className="px-4 py-3 text-danger-text">
          Die Mitteilungen konnten nicht geladen werden: {error.message}
        </p>
      ) : notices.length === 0 ? (
        <ListMessage>Zurzeit gibt es keine Mitteilungen.</ListMessage>
      ) : (
        <ul>
          {notices.map((notice) => (
            <li key={notice.id} className="border-b border-line px-4 py-3 last:border-b-0">
              <article>
                <header className="flex items-baseline justify-between gap-4">
                  <PaneTitle level={3} className="mb-0 min-w-0 break-words">
                    {notice.title}
                  </PaneTitle>
                  <time dateTime={notice.issueDate} className="shrink-0 text-xs text-ink-subtle">
                    {formatDate(notice.issueDate)}
                  </time>
                </header>
                {notice.text !== '' && <p className="mt-1 whitespace-pre-wrap break-words text-ink">{notice.text}</p>}
              </article>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
