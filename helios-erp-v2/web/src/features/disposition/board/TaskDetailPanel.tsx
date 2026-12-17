import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type PointerEvent, useId, useState } from 'react'
import { Badge, Banner, BannerAction, Button, Checkbox, cx, FieldHint, Fieldset, Icon, Label, LinkButton, ListMessage, PaneTitle, Section, Select, SidePane, TextInput } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import {
  type BoardCapabilities,
  boardApi,
  boardDataQueryPrefix,
  type BoardFunction,
  boardTabletLogQueryKey,
  type BoardTaskMode,
  boardTaskModes,
  isPersonKind,
  tabletTransferPermissions,
  toApiError,
  transferStatus,
} from '../api/boardApi'
import { formatWindow, inputToApiTime, shortTime, windowOf } from '../timeline'
import { smsTones, taskTones } from './boardColors'
import { canChange, type DemandView, type DraftResource, resourceKeyOf, type ViewTask } from './boardModel'
import { TransferLogDialog } from './TransferLogDialog'

// Rechte Spalte «Auftragsausführung» (Scheduling.resolved.xml:595-661): Kopftext, «Transfer manuell» und
// «Transferstatus» mit dem Ergebnistext darunter, «Anzeige Standort», Schloss / «Tmp» / «Bestellung»,
// Zuteilungen mit Ressource, Funktion, Zeit (Start), Zeit (Ende), «TL», «SMS», Standort, Bemerkung,
// Mobil. Neu nach Entwurf 8.4: der Bedarf als Zeilen «Funktion: zugeteilt / verlangt» mit Fehlmenge und
// Konflikte je Zuteilung als Warnzeichen mit Text.
// «Transfer manuell» und «Transferstatus» erscheinen, sobald die Schnittstelle zum Tablet angeschlossen
// ist (`capabilities.mobileTransfer`, Entwurf XOR 5.6). «SMS senden», «SMS alle senden» und «Antworten»
// haben hier ihren Platz und bleiben ausgeblendet, bis der Dienst dazu gebaut ist (Reg. C-054).

export interface DetailLocation {
  id: string
  name: string
}

export interface TaskDetailPanelProps {
  open: boolean
  onToggle: () => void
  view: ViewTask | null
  demand: readonly DemandView[]
  functions: readonly BoardFunction[]
  locations: readonly DetailLocation[]
  /** Konflikte je Ressource (Schlüssel `resourceKeyOf`). */
  conflicts: ReadonlyMap<string, string[]> | undefined
  /** Meldung des letzten Speicherns dieser Etappe; `isConflict`: Sie wurde inzwischen geändert. */
  failure: { message: string; isConflict: boolean } | null
  canEdit: boolean
  capabilities: BoardCapabilities
  /** Andere Etappen desselben Auftrags in der Tafel («Zuteilungen übernehmen von …»). */
  siblings: readonly ViewTask[]
  addressKindName: (kind: number) => string
  /** Beim Ziehen: Die Spalte ist das Ziel; mit Grund, wenn die Etappe nichts annimmt. */
  dropState: 'none' | 'target' | 'blocked'
  /** «Serie …» ist erlaubt (Recht des Auftrags). */
  canCreateSeries: boolean
  onModeChange: (mode: BoardTaskMode) => void
  onLocationChange: (locationId: string | null) => void
  onPatchResource: (key: string, patch: Partial<DraftResource>) => void
  onRemoveResource: (key: string) => void
  onStartAssignmentDrag: (event: PointerEvent<Element>, key: string, label: string) => void
  onCopyFrom: (taskId: string) => void
  onEditTime: () => void
  onOpenOrder: () => void
  onDiscard: () => void
  onReload: () => void
  onSeries: () => void
}

const stateLabel = (view: ViewTask): string => (view.state === 'beyond' ? 'Disponiert (rückgemeldet)' : taskTones[view.tone].label)
const stateBadgeTone = (view: ViewTask) => (view.tone === 25 ? 'info' : view.tone === 5 ? 'danger' : 'success') as 'info' | 'danger' | 'success'

/**
 * «Transfer manuell» und «Transferstatus» (Scheduling.resolved.xml:611-613). Übertragen wird der
 * gespeicherte Stand: Mit ungespeicherten Änderungen an der Bestellung bleibt «Transfer manuell»
 * gesperrt, bis gespeichert ist. Aktiv nur bei Übertragungsstatus über 0 und unter 54 (Entwurf XOR 8.4).
 * Je Bestellung neu eingehängt (`key`), damit der Ergebnistext zur gewählten Bestellung gehört.
 */
function TabletTransferButtons({ view, canEdit }: { view: ViewTask; canEdit: boolean }) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const [logOpen, setLogOpen] = useState(false)
  const [outcome, setOutcome] = useState<{ ok: boolean; text: string } | null>(null)
  const taskId = view.task.taskId
  const status = view.task.transferStatus
  const mayView = hasPermission(tabletTransferPermissions.view)
  const maySend = canEdit && hasPermission(tabletTransferPermissions.send)
  const inRange = status > transferStatus.none && status < transferStatus.finished

  const transfer = useMutation({
    mutationFn: () => boardApi.transferToTablet(taskId),
    onSuccess: (message) => {
      setOutcome({ ok: true, text: message !== '' ? message : 'Erfolgreich übermittelt!' })
      // Der Übertragungsstatus der Bestellung ist jetzt 5 («in Portal»).
      void queryClient.invalidateQueries({ queryKey: boardDataQueryPrefix })
    },
    onError: (failure) => setOutcome({ ok: false, text: toApiError(failure).message }),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: boardTabletLogQueryKey(taskId) }),
  })

  const sendTitle = !maySend
    ? 'Dafür fehlt das Recht.'
    : status >= transferStatus.finished
      ? 'Die Bestellung ist auf dem Tablet abgeschlossen.'
      : !inRange
        ? 'Die Bestellung ist nicht für das Tablet markiert («Mobil transfer»).'
        : view.dirty
          ? 'Zuerst speichern: Übertragen wird der gespeicherte Stand.'
          : 'Die Bestellung jetzt an das Tablet des Teamleiters senden.'

  return (
    <div>
      <div className="flex flex-wrap items-center gap-2">
        <Button size="sm" title={sendTitle} disabled={!maySend || !inRange || view.dirty || transfer.isPending} onClick={() => transfer.mutate()}>
          {transfer.isPending ? 'Überträgt …' : 'Transfer manuell'}
        </Button>
        <Button size="sm" title={mayView ? 'Protokoll der Übertragung an das Tablet' : 'Dafür fehlt das Recht.'} disabled={!mayView} onClick={() => setLogOpen(true)}>
          Transferstatus
        </Button>
      </div>
      {maySend && inRange && view.dirty && <FieldHint>Zuerst speichern: Übertragen wird der gespeicherte Stand.</FieldHint>}
      {outcome !== null &&
        (outcome.ok ? (
          <p role="status" className="mt-1 break-words text-xs font-semibold text-ink">
            {outcome.text}
          </p>
        ) : (
          <FieldHint tone="error" role="alert" className="font-semibold">
            {outcome.text}
          </FieldHint>
        ))}
      {logOpen && <TransferLogDialog taskId={taskId} label={view.number} onClose={() => setLogOpen(false)} />}
    </div>
  )
}

function InfoLine({ label, value }: { label: string; value: string }) {
  if (value === '') {
    return null
  }
  return (
    <>
      <dt className="text-ink-muted">{label}</dt>
      <dd className="min-w-0 whitespace-pre-line break-words text-ink">{value}</dd>
    </>
  )
}

export function TaskDetailPanel({
  open,
  onToggle,
  view,
  demand,
  functions,
  locations,
  conflicts,
  failure,
  canEdit,
  capabilities,
  siblings,
  addressKindName,
  dropState,
  canCreateSeries,
  onModeChange,
  onLocationChange,
  onPatchResource,
  onRemoveResource,
  onStartAssignmentDrag,
  onCopyFrom,
  onEditTime,
  onOpenOrder,
  onDiscard,
  onReload,
  onSeries,
}: TaskDetailPanelProps) {
  const baseId = useId()
  const [expanded, setExpanded] = useState<string | null>(null)

  if (!open) {
    return (
      <SidePane as="aside" side="right" aria-label="Auftragsausführung" className="w-8" data-drop-task={view?.task.taskId}>
        <div className="flex flex-col items-center py-1.5">
          <Button variant="ghost" size="sm" icon="chevronLeft" title="Auftragsausführung einblenden" aria-label="Auftragsausführung einblenden" aria-expanded={false} onClick={onToggle} />
          <span aria-hidden="true" className="mt-2 text-xs font-semibold text-ink-subtle [writing-mode:vertical-rl]">
            Auftragsausführung
          </span>
        </div>
      </SidePane>
    )
  }

  const editable = canEdit && view !== null && canChange(view)
  const depot = view === null ? null : windowOf(view.draft.depotTimeFrom, view.draft.depotTimeTo)
  const customer = view === null ? null : windowOf(view.draft.customerTimeFrom, view.draft.customerTimeTo)
  const locationKnown = (id: string | null) => id === null || locations.some((location) => location.id === id)

  const functionOptions = (resource: DraftResource) => {
    const forVehicles = !isPersonKind(resource.resourceKind)
    const options = functions.filter((entry) => entry.isForVehicles === forVehicles && (entry.isActive || entry.id === resource.functionId))
    const known = resource.functionId === null || options.some((entry) => entry.id === resource.functionId)
    return { options, known }
  }

  return (
    <SidePane
      as="aside"
      side="right"
      aria-label="Auftragsausführung"
      data-drop-task={view?.task.taskId}
      className={cx('w-[22.5rem] min-[1700px]:w-[28rem]', dropState === 'target' && 'bg-brand-50', dropState === 'blocked' && 'bg-danger-soft')}
    >
      <div className="flex shrink-0 items-center justify-between border-b border-line py-1.5 pl-3 pr-1.5">
        <PaneTitle className="mb-0">Auftragsausführung</PaneTitle>
        <Button variant="ghost" size="sm" icon="chevronRight" title="Auftragsausführung ausblenden" aria-label="Auftragsausführung ausblenden" aria-expanded={true} onClick={onToggle} />
      </div>

      {view === null ? (
        <ListMessage>Keine Bestellung gewählt.</ListMessage>
      ) : (
        <div className="min-h-0 flex-1 space-y-3 overflow-auto px-3 py-2.5">
          {/* Kopftext */}
          <div>
            <div className="flex items-center gap-1.5">
              <span className="truncate text-sm font-semibold text-ink">{view.number}</span>
              <Badge tone={stateBadgeTone(view)}>{stateLabel(view)}</Badge>
              {view.dirty && <Badge tone="warning">geändert</Badge>}
              {view.task.isOption && <Badge>Option</Badge>}
            </div>
            <p className="truncate text-sm text-ink">
              {view.task.customerName}
              {view.task.customerPriority > 0 ? ` (${view.task.customerPriority})` : ''}
              {view.task.customerCity !== '' ? `, ${view.task.customerCity}` : ''}
            </p>
            {(view.task.name !== '' || view.task.orderTitle !== '') && <p className="truncate text-xs text-ink-muted">{[view.task.name, view.task.orderTitle].filter((part) => part !== '').join(' – ')}</p>}
            <p className="mt-1 text-xs tabular-nums text-ink-muted">
              {formatDate(view.draft.dateFrom)}
              {view.draft.dateTo !== null && view.draft.dateTo !== view.draft.dateFrom ? ` – ${formatDate(view.draft.dateTo)}` : ''}
              {depot !== null ? ` · Depot ${formatWindow(depot)}` : ''}
              {customer !== null ? ` · Kunde ${formatWindow(customer)}` : ''}
              {depot === null && customer === null ? ' · ohne Zeit' : ''}
            </p>
            <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1">
              <LinkButton onClick={onEditTime} disabled={!editable}>
                Ausführungszeit ändern
              </LinkButton>
              <LinkButton onClick={onOpenOrder}>Auftrag öffnen</LinkButton>
              {canCreateSeries && <LinkButton onClick={onSeries}>Serie …</LinkButton>}
              {view.dirty && <LinkButton onClick={onDiscard}>Änderungen verwerfen</LinkButton>}
            </div>
          </div>

          {failure !== null && (
            <Banner tone="error" role="alert" card>
              <p className="font-medium">{failure.message}</p>
              {failure.isConflict && <BannerAction onClick={onReload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
            </Banner>
          )}
          {view.outdated && failure === null && (
            <Banner tone="warning" role="status" card>
              <p className="font-medium">Die Bestellung wurde inzwischen geändert.</p>
              <BannerAction onClick={onReload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
            </Banner>
          )}
          {dropState === 'blocked' && (
            <Banner tone="warning" role="status" card>
              <p>Die Bestellung nimmt keine Zuteilung an (gesperrt oder rückgemeldet).</p>
            </Banner>
          )}

          {/* «Transfer manuell» und «Transferstatus» an ihrem Ort im Original; ohne Schnittstelle ausgeblendet. */}
          {capabilities.mobileTransfer && <TabletTransferButtons key={view.task.taskId} view={view} canEdit={canEdit} />}
          <div className="flex items-center gap-2">
            <Label htmlFor={`${baseId}-location`} className="shrink-0">
              Anzeige Standort
            </Label>
            <Select
              id={`${baseId}-location`}
              disabled={!editable}
              value={view.draft.dispoLocationId ?? ''}
              onChange={(event) => onLocationChange(event.target.value === '' ? null : event.target.value)}
            >
              <option value="">(kein Standort)</option>
              {locations.map((location) => (
                <option key={location.id} value={location.id}>
                  {location.name}
                </option>
              ))}
              {!locationKnown(view.draft.dispoLocationId) && <option value={view.draft.dispoLocationId ?? ''}>(anderer Standort)</option>}
            </Select>
          </div>

          {/* Schloss / Tmp / Bestellung */}
          <Fieldset framed disabled={!editable} aria-label="Stand der Bestellung" className="flex items-center gap-4">
            <Checkbox
              checked={view.draft.mode === boardTaskModes.locked}
              title="Gesperrt: Die Bestellung ist disponiert (Status 25)."
              onChange={(checked) => onModeChange(checked ? boardTaskModes.locked : boardTaskModes.reset)}
            >
              <span className="inline-flex items-center gap-1">
                <Icon name="lock" size={14} />
                Gesperrt
              </span>
            </Checkbox>
            <Checkbox
              checked={view.draft.mode === boardTaskModes.temporary}
              title="Tmp: vorläufig disponiert; die Zuteilungen bleiben änderbar."
              onChange={(checked) => onModeChange(checked ? boardTaskModes.temporary : boardTaskModes.reset)}
            >
              Tmp
            </Checkbox>
            <span className="min-w-0 flex-1 truncate text-right text-xs text-ink-muted">{view.task.name !== '' ? view.task.name : `Bestellung ${view.task.taskNumber}`}</span>
          </Fieldset>

          {/* Bedarf */}
          {demand.length > 0 && (
            <Section title="Bedarf">
              <ul className="space-y-0.5">
                {demand.map((row, index) => (
                  <li key={`${row.functionId ?? 'x'}-${index}`} className="flex items-center gap-2 text-xs">
                    <span className="min-w-0 flex-1 truncate text-ink">{row.label}</span>
                    <span className="shrink-0 tabular-nums text-ink-muted">
                      {row.assigned} / {row.quantity}
                    </span>
                    {row.missing > 0 ? <Badge tone="danger">fehlt {row.missing}</Badge> : <Icon name="check" size={14} title="gedeckt" className="text-success-text" />}
                  </li>
                ))}
              </ul>
            </Section>
          )}

          {/* Zuteilungen */}
          <Section title="Zuteilungen" addon={<>({view.draft.resources.length})</>}>
            {siblings.length > 0 && editable && (
              <Select
                aria-label="Zuteilungen übernehmen von"
                className="mb-2"
                value=""
                onChange={(event) => {
                  if (event.target.value !== '') {
                    onCopyFrom(event.target.value)
                  }
                }}
              >
                <option value="">Zuteilungen übernehmen von …</option>
                {siblings.map((sibling) => (
                  <option key={sibling.task.taskId} value={sibling.task.taskId}>
                    {sibling.number} ({sibling.draft.resources.length})
                  </option>
                ))}
              </Select>
            )}
            {view.draft.resources.length === 0 && <p className="text-xs text-ink-subtle">Noch keine Zuteilung. Ressourcen hierher oder auf die Zeile der Bestellung ziehen.</p>}
            <ul className="space-y-1.5">
              {view.draft.resources.map((resource) => {
                const key = resourceKeyOf(resource.resourceKind, resource.resourceId)
                const texts = conflicts?.get(key) ?? []
                const person = isPersonKind(resource.resourceKind)
                const { options, known } = functionOptions(resource)
                const removable = editable && !resource.isProtected
                const isExpanded = expanded === key
                const smsLocked = resource.smsStatus > 1
                return (
                  <li
                    key={key}
                    className={cx('rounded-control border px-2 py-1.5', texts.length > 0 ? 'border-warning-line bg-warning-soft' : 'border-line bg-surface')}
                    onKeyDown={(event) => {
                      const target = event.target as HTMLElement
                      if (event.key === 'Delete' && removable && target.tagName !== 'INPUT' && target.tagName !== 'TEXTAREA') {
                        event.preventDefault()
                        onRemoveResource(key)
                      }
                    }}
                  >
                    <div className="flex items-center gap-1.5">
                      <span
                        tabIndex={0}
                        role="group"
                        aria-label={`Zuteilung ${resource.resourceName}${removable ? '; Entf entfernt sie' : ''}`}
                        onPointerDown={removable ? (event) => onStartAssignmentDrag(event, key, resource.resourceName) : undefined}
                        className={cx(
                          'flex min-w-0 flex-1 select-none items-center gap-1 rounded-sm text-sm font-medium text-ink focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus',
                          removable && 'cursor-grab touch-none active:cursor-grabbing',
                        )}
                      >
                        <span className="truncate">{resource.resourceName}</span>
                        {resource.isWish && <Badge>Wunsch</Badge>}
                        {resource.isProtected && <Icon name="lock" size={12} title="geschützt, nicht entfernbar" className="text-ink-subtle" />}
                      </span>
                      {person && (
                        <Checkbox
                          checked={resource.isLeader}
                          disabled={!editable}
                          title="Teamleiter"
                          onChange={(checked) => onPatchResource(key, { isLeader: checked })}
                        >
                          TL
                        </Checkbox>
                      )}
                      {person && (
                        <Checkbox
                          checked={resource.smsStatus > 0}
                          disabled={!editable || smsLocked}
                          title={smsLocked ? `SMS-Status ${resource.smsStatus}` : 'Für SMS markieren'}
                          onChange={(checked) => onPatchResource(key, { smsStatus: checked ? 1 : 0 })}
                        >
                          <span className={cx('rounded-sm border px-1 text-xs', resource.smsStatus > 0 ? (smsTones[resource.smsStatus] ?? smsTones[1]) : 'border-transparent')}>
                            SMS{resource.smsStatus > 1 ? ` ${resource.smsStatus}` : ''}
                          </span>
                        </Checkbox>
                      )}
                      <Button
                        variant="ghost"
                        size="sm"
                        icon={isExpanded ? 'chevronUp' : 'chevronDown'}
                        title="Standort, Bemerkung, Mobil"
                        aria-label={`Standort, Bemerkung und Mobil von ${resource.resourceName}`}
                        aria-expanded={isExpanded}
                        onClick={() => setExpanded(isExpanded ? null : key)}
                      />
                      <Button
                        variant="ghost-danger"
                        size="sm"
                        icon="close"
                        title="Zuteilung entfernen (Entf)"
                        aria-label={`Zuteilung ${resource.resourceName} entfernen`}
                        disabled={!removable}
                        onClick={() => onRemoveResource(key)}
                      />
                    </div>
                    {/* Bei schmaler Spalte (1280 px) stehen die Zeiten unter der Funktion, damit das Auswahlfeld seinen Inhalt zeigt. */}
                    <div className="mt-1 flex flex-wrap items-center gap-1.5">
                      <Select
                        aria-label={`Funktion von ${resource.resourceName}`}
                        className="min-w-40 flex-1"
                        disabled={!editable}
                        invalid={resource.functionId === null && view.draft.mode !== boardTaskModes.reset}
                        value={resource.functionId ?? ''}
                        onChange={(event) => onPatchResource(key, { functionId: event.target.value === '' ? null : event.target.value })}
                      >
                        <option value="">(Funktion wählen)</option>
                        {options.map((entry) => (
                          <option key={entry.id} value={entry.id}>
                            {entry.name}
                            {entry.isActive ? '' : ' (inaktiv)'}
                          </option>
                        ))}
                        {!known && <option value={resource.functionId ?? ''}>(andere Funktion)</option>}
                      </Select>
                      <TextInput
                        type="time"
                        step={900}
                        aria-label={`Zeit (Start) von ${resource.resourceName}`}
                        title="Zeit (Start)"
                        className="w-[5.5rem] shrink-0 tabular-nums"
                        disabled={!editable}
                        value={shortTime(resource.timeFrom)}
                        onChange={(event) => onPatchResource(key, { timeFrom: inputToApiTime(event.target.value) })}
                      />
                      <TextInput
                        type="time"
                        step={900}
                        aria-label={`Zeit (Ende) von ${resource.resourceName}`}
                        title="Zeit (Ende)"
                        className="w-[5.5rem] shrink-0 tabular-nums"
                        disabled={!editable}
                        value={shortTime(resource.timeTo)}
                        onChange={(event) => onPatchResource(key, { timeTo: inputToApiTime(event.target.value) })}
                      />
                    </div>
                    {isExpanded && (
                      <div className="mt-1 grid grid-cols-[auto_1fr] items-center gap-x-2 gap-y-1">
                        <Label htmlFor={`${baseId}-${key}-location`}>Standort</Label>
                        <Select
                          id={`${baseId}-${key}-location`}
                          disabled={!editable}
                          value={resource.locationId ?? ''}
                          onChange={(event) => onPatchResource(key, { locationId: event.target.value === '' ? null : event.target.value })}
                        >
                          <option value="">(kein Standort)</option>
                          {locations.map((location) => (
                            <option key={location.id} value={location.id}>
                              {location.name}
                            </option>
                          ))}
                          {!locationKnown(resource.locationId) && <option value={resource.locationId ?? ''}>(anderer Standort)</option>}
                        </Select>
                        <Label htmlFor={`${baseId}-${key}-remarks`}>Bemerkung</Label>
                        <TextInput
                          id={`${baseId}-${key}-remarks`}
                          maxLength={500}
                          disabled={!editable}
                          value={resource.smsRemarks}
                          onChange={(event) => onPatchResource(key, { smsRemarks: event.target.value })}
                        />
                        <Label htmlFor={`${baseId}-${key}-mobile`}>Mobil</Label>
                        <TextInput
                          id={`${baseId}-${key}-mobile`}
                          type="tel"
                          maxLength={50}
                          disabled={!editable}
                          value={resource.mobile}
                          onChange={(event) => onPatchResource(key, { mobile: event.target.value })}
                        />
                      </div>
                    )}
                    {texts.length > 0 && (
                      <ul className="mt-1 space-y-0.5 text-xs text-warning-text">
                        {texts.map((text, index) => (
                          <li key={`${index}-${text}`} className="flex items-start gap-1">
                            <Icon name="warning" size={12} className="mt-0.5" />
                            <span className="min-w-0 break-words">{text}</span>
                          </li>
                        ))}
                      </ul>
                    )}
                  </li>
                )
              })}
            </ul>
            {/* Hier stehen im Original «SMS senden», «SMS alle senden», «Antworten» und der Hinweis «Mit SMS senden wird die
                Disposition gespeichert»; ausgeblendet bis `capabilities.sms` (Reg. C-054, eigenes Paket). */}
            {capabilities.sms && <p className="mt-2 text-xs text-ink-subtle">Der SMS-Versand folgt mit einem eigenen Paket.</p>}
          </Section>

          {/* Angaben zur Ausführung (nur lesen) */}
          <Section title="Angaben">
            <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-xs">
              {view.task.addresses.map((address, index) => (
                <InfoLine
                  key={`address-${index}`}
                  label={addressKindName(address.kind) || `Adresse ${index + 1}`}
                  value={[
                    [address.company, address.name].filter((part) => part !== '').join(', '),
                    address.street,
                    [address.zip, address.city].filter((part) => part !== '').join(' '),
                    address.floor !== '' ? `Stockwerk ${address.floor}` : '',
                  ]
                    .filter((part) => part !== '')
                    .join(' · ')}
                />
              ))}
              <InfoLine label="Empfänger" value={view.task.recipientName} />
              <InfoLine label="Dossier" value={formatDossierNumber(view.task.dossierNumber)} />
              <InfoLine label="Referenz" value={view.task.customerReference} />
              <InfoLine label="Kopie von" value={view.task.copiedFromLabel} />
              <InfoLine label="Datum/Zeit" value={view.task.dateTimeText} />
              <InfoLine label="Volumen" value={view.task.volume} />
              <InfoLine label="Schwergut" value={view.task.heavyItems} />
              <InfoLine label="Hilfsmaterial" value={view.task.auxiliaryMaterial} />
              <InfoLine label="Montage" value={view.task.assembly} />
              <InfoLine label="Verpackung" value={view.task.packing} />
              <InfoLine label="Instruktionen" value={view.task.instructions} />
              <InfoLine label="Dispo" value={view.task.dispoRemarks} />
            </dl>
          </Section>
        </div>
      )}
    </SidePane>
  )
}
