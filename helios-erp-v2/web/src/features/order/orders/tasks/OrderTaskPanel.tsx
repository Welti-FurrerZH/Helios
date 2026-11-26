import { Fragment, useEffect, useState } from 'react'
import { Badge, Banner, Bar, Button, FieldHint, ListMessage, TabBar, TabButton, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import type { OfferSaving } from '../../../quotation/offers/OfferSaveForm'
import { extensionSlots, type TaskTabProps, taskActions, taskTabs } from '../extensions'
import type { Order } from '../orderApi'
import type { AddressDraft, TaskDraft } from '../orderDrafts'
import type { OrderTask, OrderTaskAddress } from './orderTaskApi'
import { PositionGrid } from './PositionGrid'
import { RequirementGrid } from './RequirementGrid'
import { TaskAddressList } from './TaskAddressList'
import { TaskGeneralForm } from './TaskGeneralForm'
import { TaskFreightTab, TaskMoreTab } from './TaskTextTabs'

// Unterer Teil des Reiters «Allgemein»: Bereich «Bestellung» mit den Etappen
// (Order.resolved.xml:1951-2423). Links die Liste (Nr., Dispo, Datum (Von), Bezeichnung) mit «Neu»,
// «Kopieren» (mit allen Untereinträgen), «Serie» und «Löschen»; rechts die gewählte Etappe in den
// Reitern «Allgemein» (Angaben, darunter «Details/Adressen», «Fähigkeit/Bewilligung», «Ressource»),
// «Transportgut/Volumen», «weitere Angaben» und «Dokumente». Neu, Kopieren und Löschen wirken
// sofort; Angaben der Etappe und der gewählten Adresse speichert «Speichern» der Maske. Positionen
// und Bedarf werden je Zeile sofort gespeichert.

interface Props {
  order: Order
  tasks: OrderTask[]
  tasksLoading: boolean
  /** Die gewählte Etappe im gelesenen Stand; `undefined`, solange sie lädt oder keine gewählt ist. */
  task: OrderTask | undefined
  selectedTaskId: string | null
  onSelectTask: (taskId: string) => void
  taskDraft: TaskDraft
  setTask: <K extends keyof TaskDraft>(key: K, value: TaskDraft[K]) => void
  patchTask: (values: Partial<TaskDraft>) => void
  taskDirty: boolean
  taskFieldError: (key: string) => string | undefined
  /** Auftrag nicht änderbar (Recht, R-33, R-34) oder die Maske arbeitet. */
  disabled: boolean
  /** Dossier oder Kunde gesperrt: keine neue Etappe, kein Kopieren, kein Löschen (R-33, R-34). */
  locked: boolean
  canDelete: boolean
  onAddTask: () => void
  onCopyTask: (task: OrderTask) => void
  onRemoveTask: (task: OrderTask) => void
  addresses: OrderTaskAddress[]
  addressesLoading: boolean
  selectedAddressId: string | null
  onSelectAddress: (addressId: string) => void
  addressDraft: AddressDraft
  setAddress: <K extends keyof AddressDraft>(key: K, value: AddressDraft[K]) => void
  patchAddress: (values: Partial<AddressDraft>) => void
  onAddAddress: () => void
  onRemoveAddress: (address: OrderTaskAddress) => void
  addressFieldError: (key: string) => string | undefined
  /** Positionen, Bedarf oder ein Teil eines anderen Pakets haben gespeichert. */
  onTaskChanged: () => void
  saving: OfferSaving
}

type StageTab = 'general' | 'freight' | 'more' | string
type DetailTab = 'details' | 'requirements' | string

const followsResources = 'Die Zuteilung von Mitarbeitern und Fahrzeugen folgt mit dem Paket «Ressourcen und Disposition».'
const followsDocuments = 'Die Dokumente der Bestellung folgen mit der Dokumentablage.'

function Follows({ children }: { children: string }) {
  return (
    <Banner tone="neutral" role="status" card className="mt-3">
      <p className="font-medium">{children}</p>
    </Banner>
  )
}

export function OrderTaskPanel(props: Props) {
  const { order, tasks, task, selectedTaskId, taskDraft, disabled, locked } = props
  const [stageTab, setStageTab] = useState<StageTab>('general')
  const [detailTab, setDetailTab] = useState<DetailTab>('details')

  // Eine Meldung zu einem Feld des Reiters «Allgemein» zeigt diesen Reiter.
  const generalError = ['dateFrom', 'dateTo', 'depotTimeFrom', 'breakHours', 'name', 'schedulingDepartmentId'].map(props.taskFieldError).find((message) => message !== undefined)
  useEffect(() => {
    if (generalError !== undefined) {
      setStageTab('general')
    }
  }, [generalError])

  const listed = tasks.find((entry) => entry.id === selectedTaskId) ?? null
  const taskEditable = task?.isEditable === true
  const fieldsDisabled = disabled || task === undefined || !taskEditable
  const position = listed === null ? -1 : tasks.indexOf(listed)

  const resourcesTab = taskTabs.find((entry) => entry.key === extensionSlots.taskResources)
  const documentsTab = taskTabs.find((entry) => entry.key === extensionSlots.taskDocuments)
  const otherTabs = taskTabs.filter((entry) => entry.key !== extensionSlots.taskResources && entry.key !== extensionSlots.taskDocuments)
  const seriesAction = taskActions.find((entry) => entry.key === extensionSlots.taskSeries)
  const scheduleAction = taskActions.find((entry) => entry.key === extensionSlots.taskSchedule)

  const tabProps: TaskTabProps | null =
    task === undefined
      ? null
      : {
          orderId: order.id,
          taskId: task.id,
          taskStatus: task.status,
          readOnly: fieldsDisabled,
          onChanged: props.onTaskChanged,
          taskVersion: task.version,
          taskDirty: props.taskDirty,
        }

  const statusHint =
    task !== undefined && !task.isEditable
      ? task.isLocked
        ? 'Die Bestellung ist disponiert und gesperrt; ändern lässt sie sich nur über die Disposition.'
        : 'Die Bestellung lässt sich in diesem Status nicht mehr ändern.'
      : null

  return (
    <section aria-label="Bestellung" className="mt-5 min-w-0">
      <TabBar title="Bestellung" />
      <div className="@container">
        <div className="grid gap-x-6 gap-y-4 pt-2 @[64rem]:grid-cols-[24rem_minmax(0,1fr)]">
          {/* ---- Liste der Etappen ------------------------------------------------------ */}
          <div className="min-w-0">
            <Bar className="flex-wrap">
              <Button size="sm" icon="plus" disabled={disabled || locked} onClick={props.onAddTask}>
                Neu
              </Button>
              <Button
                size="sm"
                icon="copy"
                disabled={disabled || locked || listed === null}
                title="Kopiert die ausgewählte Bestellung mit allen Untereinträgen"
                onClick={() => listed !== null && props.onCopyTask(listed)}
              >
                Kopieren
              </Button>
              {seriesAction !== undefined && tabProps !== null ? (
                <Fragment>{seriesAction.component(tabProps)}</Fragment>
              ) : (
                <Button size="sm" disabled title="Bestellung in Serie kopieren – folgt mit dem Paket «Ressourcen und Disposition».">
                  Serie
                </Button>
              )}
              <Button
                size="sm"
                icon="trash"
                variant="ghost-danger"
                disabled={disabled || locked || !props.canDelete || listed === null || !listed.isDeletable || tasks.length <= 1}
                title={
                  listed !== null && !listed.isDeletable
                    ? 'Eine disponierte Bestellung lässt sich nicht löschen.'
                    : tasks.length <= 1
                      ? 'Die letzte Bestellung lässt sich nicht löschen.'
                      : undefined
                }
                onClick={() => listed !== null && props.onRemoveTask(listed)}
              >
                Löschen
              </Button>
              <span className="ml-auto text-xs text-ink-subtle tabular-nums">{position >= 0 ? `${position + 1} von ${tasks.length}` : `${tasks.length} Bestellungen`}</span>
            </Bar>
            <Table dense singleLine>
              <TableHead sticky={false}>
                <tr>
                  <Th className="w-14">Nr.</Th>
                  <Th className="w-16">Dispo</Th>
                  <Th className="w-28">Datum (Von)</Th>
                  <Th>Bezeichnung</Th>
                </tr>
              </TableHead>
              <tbody>
                {tasks.map((entry) => (
                  <Tr key={entry.id} selected={entry.id === selectedTaskId} muted={!entry.isEditable} focusable onClick={() => props.onSelectTask(entry.id)}>
                    <Td className="tabular-nums">{entry.number}</Td>
                    <Td>{entry.data.showInScheduling ? 'Ja' : 'Nein'}</Td>
                    <Td className="tabular-nums">{entry.data.dateFrom === '' ? '' : formatDate(entry.data.dateFrom)}</Td>
                    <Td>
                      {entry.data.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                      {entry.data.isOption && <span className="ml-2 text-xs text-ink-subtle">Option</span>}
                    </Td>
                  </Tr>
                ))}
              </tbody>
            </Table>
            {props.tasksLoading && (
              <ListMessage loading dense>
                Lädt …
              </ListMessage>
            )}
            {!props.tasksLoading && tasks.length === 0 && <ListMessage dense>Keine Bestellung.</ListMessage>}
          </div>

          {/* ---- Gewählte Etappe -------------------------------------------------------- */}
          <div className="min-w-0">
            <TabBar>
              <TabButton current={stageTab} tab="general" onSelect={setStageTab}>
                Allgemein
              </TabButton>
              <TabButton current={stageTab} tab="freight" onSelect={setStageTab}>
                Transportgut/Volumen
              </TabButton>
              <TabButton current={stageTab} tab="more" onSelect={setStageTab}>
                weitere Angaben
              </TabButton>
              <TabButton current={stageTab} tab={extensionSlots.taskDocuments} onSelect={setStageTab}>
                <span className="inline-flex items-center gap-1.5">
                  {documentsTab?.title ?? 'Dokumente'}
                  {documentsTab === undefined && <Badge>folgt</Badge>}
                </span>
              </TabButton>
              {otherTabs.map((entry) => (
                <TabButton key={entry.key} current={stageTab} tab={`ext:${entry.key}`} onSelect={setStageTab}>
                  {entry.title}
                </TabButton>
              ))}
            </TabBar>

            {selectedTaskId === null ? (
              <FieldHint className="mt-3">Keine Bestellung gewählt.</FieldHint>
            ) : task === undefined || tabProps === null ? (
              <ListMessage loading dense>
                Lädt …
              </ListMessage>
            ) : (
              <div className="pt-3">
                {statusHint !== null && <FieldHint className="mt-0 mb-2">{statusHint}</FieldHint>}

                {stageTab === 'general' && (
                  <>
                    <TaskGeneralForm
                      task={task}
                      draft={taskDraft}
                      set={props.setTask}
                      patch={props.patchTask}
                      disabled={fieldsDisabled}
                      fieldError={props.taskFieldError}
                      saving={props.saving}
                      scheduleAction={
                        scheduleAction !== undefined ? (
                          scheduleAction.component(tabProps)
                        ) : (
                          <Button size="sm" disabled title="Disponieren – folgt mit dem Paket «Ressourcen und Disposition».">
                            Disponieren
                          </Button>
                        )
                      }
                    />

                    <div className="mt-4">
                      <TabBar>
                        <TabButton current={detailTab} tab="details" onSelect={setDetailTab}>
                          Details/Adressen
                        </TabButton>
                        <TabButton current={detailTab} tab="requirements" onSelect={setDetailTab}>
                          Fähigkeit/Bewilligung
                        </TabButton>
                        <TabButton current={detailTab} tab={extensionSlots.taskResources} onSelect={setDetailTab}>
                          <span className="inline-flex items-center gap-1.5">
                            {resourcesTab?.title ?? 'Ressource'}
                            {resourcesTab === undefined && <Badge>folgt</Badge>}
                          </span>
                        </TabButton>
                      </TabBar>

                      {detailTab === 'details' && (
                        <div className="@container pt-2">
                          <div className="grid gap-x-6 gap-y-5 @[80rem]:grid-cols-2">
                            <PositionGrid
                              key={task.id}
                              orderId={order.id}
                              taskId={task.id}
                              language={order.language}
                              currencyId={order.data.currencyId}
                              headerDiscount={order.data.discountPercent}
                              readOnly={fieldsDisabled}
                              onChanged={props.onTaskChanged}
                            />
                            <TaskAddressList
                              key={`addresses-${task.id}`}
                              addresses={props.addresses}
                              loading={props.addressesLoading}
                              selectedAddressId={props.selectedAddressId}
                              onSelect={props.onSelectAddress}
                              draft={props.addressDraft}
                              set={props.setAddress}
                              patch={props.patchAddress}
                              disabled={fieldsDisabled}
                              onAdd={props.onAddAddress}
                              onRemove={props.onRemoveAddress}
                              fieldError={props.addressFieldError}
                              saving={props.saving}
                            />
                          </div>
                        </div>
                      )}
                      {detailTab === 'requirements' && (
                        <div className="pt-2">
                          <RequirementGrid key={task.id} orderId={order.id} taskId={task.id} readOnly={fieldsDisabled} onChanged={props.onTaskChanged} />
                        </div>
                      )}
                      {detailTab === extensionSlots.taskResources &&
                        (resourcesTab !== undefined ? <div className="pt-2">{resourcesTab.component(tabProps)}</div> : <Follows>{followsResources}</Follows>)}
                    </div>
                  </>
                )}

                {stageTab === 'freight' && <TaskFreightTab draft={taskDraft} set={props.setTask} disabled={fieldsDisabled} fieldError={props.taskFieldError} />}
                {stageTab === 'more' && <TaskMoreTab draft={taskDraft} set={props.setTask} disabled={fieldsDisabled} fieldError={props.taskFieldError} />}
                {stageTab === extensionSlots.taskDocuments && (documentsTab !== undefined ? documentsTab.component(tabProps) : <Follows>{followsDocuments}</Follows>)}
                {otherTabs.map((entry) => (stageTab === `ext:${entry.key}` ? <Fragment key={entry.key}>{entry.component(tabProps)}</Fragment> : null))}
              </div>
            )}
          </div>
        </div>
      </div>
    </section>
  )
}
