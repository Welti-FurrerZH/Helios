import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import {
  Badge,
  type BadgeTone,
  Banner,
  Button,
  Dialog,
  DialogActions,
  ListMessage,
  Section,
  Spinner,
  Table,
  TableHead,
  Td,
  Th,
  Tr,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatDate } from '../../../../lib/format'
import { offerEventsQueryKey, offerQueryKey } from '../offerApi'
import type { OfferPartProps } from '../offerTypes'
import {
  followUpOutcomeLabels,
  followUpStatusLabels,
  formatDateTime,
  formatPercent,
  type OfferFollowUp,
  type OfferFollowUpOutcome,
  type OfferFollowUpRun,
  type OfferFollowUpSettings,
  type OfferFollowUpStatus,
  offerMailApi,
  offerMailKeys,
} from './offerMailApi'

// Reiter «Nachfassen» der Offerte (Paket 5; Entwurf Offerte 5.9, Register C-022 und C-043). Das
// Original hat keinen solchen Reiter: Der Dienst «QuotationRecalcService» lief unsichtbar und
// schrieb nur ins Protokoll auf dem Server. Neu zeigt der Reiter, wann diese Offerte nachgefasst
// wurde oder aus welcher sie als Kopie entstand, den Stand der Mail und «Erneut senden». Ein
// Administrator startet darunter einen Lauf von Hand (Probelauf oder echt) über alle Offerten.

const statusTones: Record<OfferFollowUpStatus, BadgeTone> = { pending: 'warning', sent: 'success', failed: 'danger' }

const outcomeTones: Record<OfferFollowUpOutcome, BadgeTone> = {
  planned: 'info',
  followedUp: 'success',
  sendFailed: 'warning',
  skipped: 'neutral',
  failed: 'danger',
  retried: 'success',
  retryFailed: 'warning',
  retryPlanned: 'info',
}

function ErrorBanner({ error }: { error: ApiError | Error }) {
  const details = 'details' in error ? error.details : []
  return (
    <Banner tone="error" role="alert" card>
      <p className="font-medium">{error.message}</p>
      {details.length > 1 && (
        <ul className="mt-1 list-inside list-disc text-xs">
          {details.map((detail) => (
            <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
          ))}
        </ul>
      )}
    </Banner>
  )
}

/** Die Einstellungen in einer Zeile: Dienst, Fenster, Anhang, Pauschal, Absender, Stichdatum. */
function SettingsLine({ settings }: { settings: OfferFollowUpSettings }) {
  const parts = [
    `Montag bis Freitag ${settings.windowFrom}–${settings.windowTo}, alle ${settings.intervalMinutes} Min.`,
    settings.attachPdf ? 'mit PDF' : 'ohne Anhang',
    settings.includeFlatRateOffers ? 'Pauschal: Rabatt auf den Pauschalbetrag' : 'Pauschalofferten ausgenommen',
    settings.senderMode === 'clerk' ? 'Absender: Sachbearbeiter' : 'Absender: Server, Antwort an Sachbearbeiter',
    `erstellt nach ${formatDate(settings.createdAfter)}`,
    `${settings.maxAttempts} Versuche`,
  ]
  return (
    <div className="mb-3 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-ink-muted">
      <Badge tone={settings.isEnabled ? 'success' : 'neutral'}>{settings.isEnabled ? 'Dienst läuft' : 'Dienst aus'}</Badge>
      {parts.map((part) => (
        <span key={part}>{part}</span>
      ))}
    </div>
  )
}

/** Meldung einer Zeile: Fehler, sonst Hinweise, sonst der Zeitpunkt des Versands. */
function messageOf(entry: OfferFollowUp): string {
  if (entry.lastError !== '') {
    return entry.lastError
  }
  if (entry.warnings !== '') {
    return entry.warnings
  }
  return entry.sentAt !== null ? `Gesendet am ${formatDateTime(entry.sentAt)}` : ''
}

export function OfferFollowUpTab(props: OfferPartProps) {
  const queryClient = useQueryClient()
  const query = useQuery({
    queryKey: [...offerMailKeys.followUps(props.offerId), props.reloadKey],
    queryFn: () => offerMailApi.followUps(props.offerId),
    enabled: props.active,
  })

  const reloadAll = () => {
    void queryClient.invalidateQueries({ queryKey: offerMailKeys.followUps(props.offerId) })
    void queryClient.invalidateQueries({ queryKey: offerEventsQueryKey(props.offerId) })
  }

  const retry = useMutation<OfferFollowUp, ApiError, string>({
    mutationFn: (id) => offerMailApi.retry(id),
    onSettled: reloadAll,
  })

  const settings = query.data?.settings
  const items = query.data?.items ?? []
  const busy = retry.isPending

  return (
    <div className="flex flex-col gap-5">
      {query.error && <ErrorBanner error={query.error as Error} />}
      {retry.error && <ErrorBanner error={retry.error} />}
      {retry.data !== undefined && retry.data.status !== 'sent' && (
        <Banner tone="warning" role="status" card>
          <p className="font-medium">Die Nachfass-Mail {retry.data.copyNumber} ist wieder nicht gesendet.</p>
          <p className="text-xs">{retry.data.lastError}</p>
        </Banner>
      )}

      <Section
        title="Nachfassen dieser Offerte"
        hint="Bleibt eine Offerte ohne Antwort, legt das Nachfassen nach den Tagen des Mailtexts «Nachfass-Mail» des Bereichs eine Kopie mit Zusatzrabatt an und mailt sie dem Kunden."
      >
        {settings !== undefined && <SettingsLine settings={settings} />}
        {query.isLoading && <Spinner label="Nachfassen wird geladen" />}
        {query.data !== undefined && (
          <Table singleLine>
            <TableHead sticky={false}>
              <tr>
                <Th className="w-24">Lauf</Th>
                <Th className="w-32">Offerte</Th>
                <Th className="w-36">Kopie</Th>
                <Th className="w-20" numeric>
                  Rabatt
                </Th>
                <Th className="w-28">Mail</Th>
                <Th className="w-20" numeric>
                  Versuche
                </Th>
                <Th>Empfänger</Th>
                <Th>Meldung</Th>
                <Th className="w-40">
                  <span className="sr-only">Aktion</span>
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((entry) => (
                <Tr key={entry.id}>
                  <Td className="tabular-nums">{formatDate(entry.runDate)}</Td>
                  <Td>{entry.sourceNumber}</Td>
                  <Td>{entry.copyNumber}</Td>
                  <Td numeric>{formatPercent(entry.discountPercent)}</Td>
                  <Td>
                    <Badge tone={statusTones[entry.status]}>{followUpStatusLabels[entry.status]}</Badge>
                  </Td>
                  <Td numeric>{settings !== undefined ? `${entry.attempts} / ${settings.maxAttempts}` : entry.attempts}</Td>
                  <Td>{entry.recipient}</Td>
                  <Td muted>{messageOf(entry)}</Td>
                  <Td>
                    {entry.canRetry && (
                      <Button size="sm" icon="mail" disabled={props.readOnly || busy} onClick={() => retry.mutate(entry.id)}>
                        {busy && retry.variables === entry.id ? 'Sendet …' : 'Erneut senden'}
                      </Button>
                    )}
                  </Td>
                </Tr>
              ))}
            </tbody>
          </Table>
        )}
        {query.data !== undefined && items.length === 0 && <ListMessage>Diese Offerte wurde noch nicht nachgefasst und ist keine Nachfass-Kopie.</ListMessage>}
      </Section>

      {settings?.canRun === true && <FollowUpRunSection offerId={props.offerId} onDone={reloadAll} />}
    </div>
  )
}

/** Lauf von Hand über alle Offerten des Mandanten (nur Administratoren). */
function FollowUpRunSection(props: { offerId: string; onDone: () => void }) {
  const queryClient = useQueryClient()
  const [confirming, setConfirming] = useState(false)
  const run = useMutation<OfferFollowUpRun, ApiError, boolean>({
    mutationFn: (dryRun) => offerMailApi.run(dryRun),
    onSuccess: (result) => {
      if (!result.dryRun) {
        props.onDone()
        // Die Offerte selbst kann nachgefasst worden sein (Status 2).
        void queryClient.invalidateQueries({ queryKey: offerQueryKey(props.offerId) })
      }
    },
  })
  const result = run.data
  const busy = run.isPending

  return (
    <Section
      title="Nachfass-Lauf (alle Offerten)"
      hint="Wie der Hintergrunddienst: sendet offene Nachfass-Mails erneut und fasst alle fälligen Offerten nach. Der Probelauf ändert nichts und sendet nichts."
      addon={
        <span className="flex gap-2">
          <Button size="sm" icon="preview" disabled={busy} onClick={() => run.mutate(true)}>
            {busy && run.variables === true ? 'Prüft …' : 'Probelauf'}
          </Button>
          <Button size="sm" icon="mail" disabled={busy} onClick={() => setConfirming(true)}>
            {busy && run.variables === false ? 'Fasst nach …' : 'Jetzt nachfassen'}
          </Button>
        </span>
      }
    >
      {run.error && <ErrorBanner error={run.error} />}

      {result !== undefined && (
        <>
          <p className="mb-2 text-xs text-ink-muted">
            {result.dryRun ? 'Probelauf' : 'Lauf'} vom {formatDate(result.today)}
            {result.isWorkday ? `: ${result.candidateCount} Offerten geprüft, davon ${result.notYetDueCount} noch nicht fällig.` : ': Wochenende, es wurde nicht nachgefasst.'}
          </p>
          <Table singleLine>
            <TableHead sticky={false}>
              <tr>
                <Th className="w-32">Offerte</Th>
                <Th className="w-44">Ergebnis</Th>
                <Th className="w-36">Kopie</Th>
                <Th className="w-20" numeric>
                  Rabatt
                </Th>
                <Th>Empfänger</Th>
                <Th>Meldung</Th>
              </tr>
            </TableHead>
            <tbody>
              {result.items.map((item, index) => (
                <Tr key={`${item.offerId}-${item.followUpId ?? ''}-${index}`}>
                  <Td>{item.number}</Td>
                  <Td>
                    <Badge tone={outcomeTones[item.outcome]}>{followUpOutcomeLabels[item.outcome]}</Badge>
                  </Td>
                  <Td>{item.copyNumber ?? ''}</Td>
                  <Td numeric>{item.discountPercent !== null ? formatPercent(item.discountPercent) : ''}</Td>
                  <Td>{item.recipient ?? ''}</Td>
                  <Td muted>{item.message}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {result.items.length === 0 && <ListMessage>Es gab nichts nachzufassen und keine offene Mail.</ListMessage>}
        </>
      )}

      {confirming && (
        <Dialog title="Jetzt nachfassen?" size="md" onClose={() => setConfirming(false)}>
          <p className="text-sm">
            Alle fälligen Offerten aller Bereiche werden kopiert, mit dem Zusatzrabatt versehen und den Kunden gemailt; offene Nachfass-Mails werden
            erneut gesendet. Das lässt sich nicht rückgängig machen.
          </p>
          <DialogActions>
            <Button onClick={() => setConfirming(false)}>Abbrechen</Button>
            <Button
              variant="primary"
              icon="mail"
              onClick={() => {
                setConfirming(false)
                run.mutate(false)
              }}
            >
              Nachfassen
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Section>
  )
}
