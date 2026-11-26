import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import type { OpenScreenResult } from '../../../../app/screenProps'
import { Banner, Button, Dialog, DialogActions, LinkButton, ListMessage, Section, Table, TableHead, Td, Th, ToolbarButton, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { dossierPermissions, formatDossierNumber, stateShortText } from '../../../project/dossiers/dossierApi'
import { typeLookupQueryKey, typesApi } from '../../../systemadmin/types/typesApi'
import { offerTypeGroups } from '../offerApi'
import { typeLabel } from '../offerDrafts'
import {
  dossierNameOf,
  dossierStateOf,
  offerCapabilitiesQueryKey,
  offerDossierStep,
  type OfferDossierSummary,
  offerDossiersQueryKey,
  offerHandoverApi,
  type OfferHandoverPartProps,
  type OfferOrderSummary,
  offerOrdersQueryKey,
  openScreenNotice,
} from './offerHandoverApi'

// «Dossier anlegen» in der Werkzeugleiste der Offerte und «Dossiers und Aufträge zu dieser Offerte»
// (Paket V3-O; Geschäftskern-Vertrag 2.8). Das Original kennt in der Offerte keinen solchen Eintrag:
// Dort wählt man die Offerte im Dossier («Offerte wählen»). Der Eintrag ergänzt das, ohne etwas zu
// verschieben, und steht nur, wenn das Dossier angeschlossen ist (`GetOfferCapabilities.Dossiers`,
// Port P-8; Vertrag M-7) und der Rahmen den Sprung durchreicht (`openScreen`).
//
// Eine Schaltfläche, je nach Stand:
//   - kein Dossier und kein Auftrag: «Dossier anlegen» öffnet die Maske «Dossier» mit
//     `{ action: 'newFromQuotation', payload: { quotationId } }`; angelegt wird dort (CreateDossier).
//   - genau ein Dossier und kein Auftrag: «Zum Dossier» springt dorthin.
//   - sonst: «Verweise» zeigt die Dossiers und Aufträge der Offerte; von dort Sprung oder ein
//     weiteres Dossier (dieselbe Offerte darf in mehreren Dossiers stehen, Vertrag 2.9, Entscheid 6).
// Die Listen kommen bei jeder Rückkehr in die Maske und nach «Aktualisieren» neu.

/** Lesen wie in Kopf und Trefferliste der Offerte (geteilter Abfrage-Cache). */
const typeLookup = { order: 'Number', includeDeleted: true } as const

/** Name der Zielmaske in Meldungen. */
const maskNames = { Project: 'Dossier', Order: 'Auftrag' } as const

export function OfferDossierAction(props: OfferHandoverPartProps) {
  const { offerId, active, reloadKey, openScreen, hasUnsavedChanges, saveUnsaved } = props
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canCreate = hasPermission(dossierPermissions.edit)

  const capabilitiesQuery = useQuery({ queryKey: offerCapabilitiesQueryKey, queryFn: offerHandoverApi.capabilities, staleTime: 5 * 60_000 })
  const available = capabilitiesQuery.data?.dossiers === true && openScreen !== undefined

  const dossiersQuery = useQuery({ queryKey: offerDossiersQueryKey(offerId), queryFn: () => offerHandoverApi.dossiers(offerId), enabled: available })
  const ordersQuery = useQuery({ queryKey: offerOrdersQueryKey(offerId), queryFn: () => offerHandoverApi.orders(offerId), enabled: available })

  const [showReferences, setShowReferences] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  // Zurück in der Maske (etwa nach dem Anlegen im Dossier) oder Kopf neu geladen: Listen auffrischen.
  const seen = useRef({ active, reloadKey })
  useEffect(() => {
    const before = seen.current
    seen.current = { active, reloadKey }
    if (!available || (!(active && !before.active) && reloadKey === before.reloadKey)) {
      return
    }
    void queryClient.invalidateQueries({ queryKey: offerDossiersQueryKey(offerId) })
    void queryClient.invalidateQueries({ queryKey: offerOrdersQueryKey(offerId) })
  }, [available, active, reloadKey, offerId, queryClient])

  if (!available || openScreen === undefined) {
    return <></>
  }

  const dossiers = dossiersQuery.data ?? noDossiers
  const orders = ordersQuery.data ?? noOrders
  const loading = dossiersQuery.isPending || ordersQuery.isPending
  const failed = dossiersQuery.isError || ordersQuery.isError
  const step = failed ? ({ kind: 'references' } as const) : offerDossierStep(dossiers, orders)

  /** Ergebnis eines Sprungs: Ging die Maske auf, schliesst der Dialog; sonst bleibt alles, wie es ist, und eine Meldung sagt warum. */
  const report = (result: OpenScreenResult, maskName: string) => {
    if (result === 'opened') {
      setShowReferences(false)
      setNotice(null)
    } else {
      setNotice(openScreenNotice(result, maskName))
    }
  }

  /** Sprung zu einem Dossier oder Auftrag (Vertrag 2.8). */
  const jump = (screenKey: keyof typeof maskNames, recordId: string) => {
    report(openScreen(screenKey, { recordId }), maskNames[screenKey])
  }

  /**
   * «Dossier anlegen»: Das Dossier übernimmt den gespeicherten Stand der Offerte
   * (`GetOfferDossierProposal`). Ungespeichertes wird deshalb vorher gespeichert; geht das nicht,
   * entscheidet der Benutzer (die Meldung zeigt der Rahmen bzw. der Teil).
   */
  const createDossier = async () => {
    if (!canCreate || saving) {
      return
    }
    if (hasUnsavedChanges === true) {
      let saved = false
      if (saveUnsaved !== undefined) {
        setSaving(true)
        try {
          saved = await saveUnsaved()
        } catch {
          saved = false
        } finally {
          setSaving(false)
        }
      }
      if (!saved && !window.confirm('Ungespeicherte Änderungen der Offerte fehlen im neuen Dossier. Trotzdem fortfahren?')) {
        return
      }
    }
    report(openScreen('Project', { action: 'newFromQuotation', payload: { quotationId: offerId } }), maskNames.Project)
  }

  const onClick = () => {
    setNotice(null)
    if (step.kind === 'create') {
      void createDossier()
    } else if (step.kind === 'open') {
      jump('Project', step.dossier.id)
    } else {
      setShowReferences(true)
    }
  }

  const button =
    step.kind === 'create' ? (
      <ToolbarButton
        icon="plus"
        onClick={onClick}
        disabled={loading || saving || !canCreate}
        title={canCreate ? 'Neues Dossier mit dieser Offerte anlegen' : 'Sie dürfen keine Dossiers anlegen.'}
      >
        {saving ? 'Speichert …' : 'Dossier anlegen'}
      </ToolbarButton>
    ) : step.kind === 'open' ? (
      <ToolbarButton onClick={onClick} title={`Dossier ${formatDossierNumber(step.dossier.number) || dossierNameOf(step.dossier)} öffnen`}>
        Zum Dossier
      </ToolbarButton>
    ) : (
      <ToolbarButton onClick={onClick} title="Dossiers und Aufträge zu dieser Offerte">
        Verweise
      </ToolbarButton>
    )

  return (
    <>
      {button}
      {showReferences && (
        <OfferReferencesDialog
          dossiers={dossiers}
          orders={orders}
          loading={loading}
          error={(dossiersQuery.error ?? ordersQuery.error) as Error | null}
          notice={notice}
          canCreate={canCreate}
          saving={saving}
          onRetry={() => {
            void dossiersQuery.refetch()
            void ordersQuery.refetch()
          }}
          onOpenDossier={(id) => jump('Project', id)}
          onOpenOrder={(id) => jump('Order', id)}
          onCreate={() => void createDossier()}
          onClose={() => {
            setShowReferences(false)
            setNotice(null)
          }}
        />
      )}
      {!showReferences && notice !== null && (
        <Dialog title="Dossier" onClose={() => setNotice(null)}>
          <p>{notice}</p>
          <DialogActions>
            <Button variant="primary" onClick={() => setNotice(null)}>
              Schliessen
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </>
  )
}

const noDossiers: OfferDossierSummary[] = []
const noOrders: OfferOrderSummary[] = []

interface OfferReferencesDialogProps {
  dossiers: OfferDossierSummary[]
  orders: OfferOrderSummary[]
  loading: boolean
  error: Error | null
  notice: string | null
  canCreate: boolean
  saving: boolean
  onRetry(): void
  onOpenDossier(id: string): void
  onOpenOrder(id: string): void
  onCreate(): void
  onClose(): void
}

/**
 * «Dossiers und Aufträge zu dieser Offerte» (Vertrag 2.8): eine Zeile je Eintrag, «Öffnen» springt in
 * die Maske «Dossier» bzw. «Auftrag». Darunter «Dossier anlegen» für ein weiteres Dossier.
 * Breite 48rem: Nr., Zustand bzw. Datum und Status haben feste, knappe Spalten, die Bezeichnung den Rest.
 */
function OfferReferencesDialog(props: OfferReferencesDialogProps) {
  const { dossiers, orders, loading, error, notice } = props
  const statusQuery = useQuery({
    queryKey: typeLookupQueryKey(offerTypeGroups.status, typeLookup),
    queryFn: () => typesApi.lookup(offerTypeGroups.status, typeLookup),
    enabled: orders.length > 0,
  })
  const statuses = statusQuery.data ?? []
  const sortedDossiers = [...dossiers].sort((a, b) => (b.number ?? 0) - (a.number ?? 0))
  const sortedOrders = [...orders].sort((a, b) => a.number - b.number)

  return (
    <Dialog title="Dossiers und Aufträge zu dieser Offerte" size="lg" dismissible={!props.saving} onClose={props.onClose}>
      {notice !== null && (
        <Banner tone="warning" role="status" card>
          <p className="font-medium">{notice}</p>
        </Banner>
      )}
      {error !== null && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{error.message}</p>
          <LinkButton onClick={props.onRetry}>Erneut laden</LinkButton>
        </Banner>
      )}

      <Section title="Dossiers">
        <div className="max-h-52 overflow-y-auto">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-32">Dossier-Nr.</Th>
                <Th>Bezeichnung</Th>
                <Th className="w-40">Zustand</Th>
                <Th className="w-20">
                  <span className="sr-only">Aktion</span>
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {sortedDossiers.map((dossier) => (
                <Tr key={dossier.id} plain muted={dossier.isLocked}>
                  <Td className="tabular-nums">{formatDossierNumber(dossier.number)}</Td>
                  <Td>{dossierNameOf(dossier)}</Td>
                  <Td muted>{stateShortText(dossierStateOf(dossier), dossier.closingDate)}</Td>
                  <Td>
                    <LinkButton onClick={() => props.onOpenDossier(dossier.id)} aria-label={`Dossier ${formatDossierNumber(dossier.number)} öffnen`}>
                      Öffnen
                    </LinkButton>
                  </Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {loading && <ListMessage dense loading>Lädt …</ListMessage>}
          {!loading && error === null && dossiers.length === 0 && <ListMessage dense>Kein Dossier führt diese Offerte.</ListMessage>}
        </div>
      </Section>

      <Section title="Aufträge">
        <div className="max-h-52 overflow-y-auto">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Auftrags-Nr.</Th>
                <Th>Titel</Th>
                <Th className="w-24">Datum</Th>
                <Th className="w-36">Status</Th>
                <Th className="w-20">
                  <span className="sr-only">Aktion</span>
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {sortedOrders.map((order) => (
                <Tr key={order.id} plain>
                  <Td className="tabular-nums">{formatOrderNumber(order.number)}</Td>
                  <Td>
                    {order.title}
                    {order.parentOrderId !== null && <span className="ml-1.5 text-xs text-ink-subtle">Unterauftrag</span>}
                  </Td>
                  <Td className="tabular-nums">{formatDate(order.orderDate)}</Td>
                  <Td muted>{typeLabel(statuses, order.status)}</Td>
                  <Td>
                    <LinkButton onClick={() => props.onOpenOrder(order.id)} aria-label={`Auftrag ${formatOrderNumber(order.number)} öffnen`}>
                      Öffnen
                    </LinkButton>
                  </Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {loading && <ListMessage dense loading>Lädt …</ListMessage>}
          {!loading && error === null && orders.length === 0 && <ListMessage dense>Aus dieser Offerte ist kein Auftrag entstanden.</ListMessage>}
        </div>
      </Section>

      <DialogActions>
        <Button onClick={props.onClose} disabled={props.saving}>
          Schliessen
        </Button>
        <Button
          variant="primary"
          icon="plus"
          onClick={props.onCreate}
          disabled={!props.canCreate || props.saving}
          title={props.canCreate ? 'Neues Dossier mit dieser Offerte anlegen' : 'Sie dürfen keine Dossiers anlegen.'}
        >
          {props.saving ? 'Speichert …' : dossiers.length === 0 ? 'Dossier anlegen' : 'Weiteres Dossier anlegen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
