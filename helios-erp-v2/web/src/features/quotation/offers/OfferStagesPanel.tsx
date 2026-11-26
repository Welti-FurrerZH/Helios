import { useState } from 'react'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import {
  Bar,
  Button,
  CellButton,
  Checkbox,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Section,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { offerLimits } from './offerApi'
import { type AddressDraft, apiDate, apiTime, shortTime, type StageDraft } from './offerDrafts'
import { OfferSaveForm, type OfferSaving } from './OfferSaveForm'
import { OfferStageAddressesPanel } from './OfferStageAddressesPanel'
import { byOrder, offerStageParts } from './offerTabRegistry'
import type { Offer, OfferPartProps, OfferStage, OfferStageAddress } from './offerTypes'

// Unterer Teil des Reiters «Allgemein»: Bereich «Bestellung» mit den Etappen
// (Quotation.resolved.xml:1694-1999). Links die Liste der Etappen, rechts die gewählte Etappe in
// den Registerkarten «Allgemein» (Angaben, darunter «Details» mit den Positionen von Paket 2 und
// «Adressen») und «weitere Angaben». Neu, Kopieren und Löschen wirken sofort; Änderungen an der
// gewählten Etappe speichert «Speichern» der Maske.

type StageTab = 'general' | 'more'

interface Props {
  offer: Offer
  selectedStageId: string | null
  /** Wählt eine Etappe; die Maske fragt vorher nach, wenn die gewählte ungespeicherte Änderungen hat. */
  onSelectStage: (stageId: string) => void
  stageDraft: StageDraft
  setStage: <K extends keyof StageDraft>(key: K, value: StageDraft[K]) => void
  /** Felder und Aktionen gesperrt (kein Recht, umgewandelt, lädt oder speichert). */
  disabled: boolean
  onAddStage: () => void
  onCopyStage: (stage: OfferStage) => void
  onRemoveStage: (stage: OfferStage) => void
  stageFieldError: (key: string) => string | undefined
  selectedAddressId: string | null
  onSelectAddress: (addressId: string) => void
  addressDraft: AddressDraft
  setAddress: <K extends keyof AddressDraft>(key: K, value: AddressDraft[K]) => void
  patchAddress: (values: Partial<AddressDraft>) => void
  onAddAddress: () => void
  onRemoveAddress: (address: OfferStageAddress) => void
  addressFieldError: (key: string) => string | undefined
  /** Eigenschaften für die Teile der anderen Pakete. */
  partProps: OfferPartProps
  /** Enter in einem Feld speichert. */
  saving: OfferSaving
}

const id = (key: string) => `offer-stage-${key}`

export function OfferStagesPanel(props: Props) {
  const { offer, selectedStageId, stageDraft, setStage, disabled, stageFieldError } = props
  const [tab, setTab] = useState<StageTab>('general')
  const stage = offer.stages.find((entry) => entry.id === selectedStageId) ?? null
  const stageParts = byOrder(offerStageParts)
  const fieldsDisabled = disabled || stage === null

  return (
    <section aria-label="Bestellung" className="mt-4 min-w-0">
      <TabBar title="Bestellung" />
      <div className="grid gap-x-6 gap-y-4 pt-2 xl:grid-cols-[22rem_minmax(0,1fr)]">
        {/* ---- Liste der Etappen ---------------------------------------------------------- */}
        <div className="min-w-0">
          <Bar>
            <Button size="sm" icon="plus" disabled={disabled} onClick={props.onAddStage}>
              Neu
            </Button>
            <Button
              size="sm"
              icon="copy"
              disabled={disabled || stage === null}
              title="Kopiert die ausgewählten Bestellungen mit allen Untereinträgen"
              onClick={() => stage !== null && props.onCopyStage(stage)}
            >
              Kopieren
            </Button>
            <Button
              size="sm"
              icon="trash"
              variant="ghost-danger"
              disabled={disabled || stage === null || offer.stages.length <= 1}
              title={offer.stages.length <= 1 ? 'Die letzte Etappe lässt sich nicht löschen.' : undefined}
              onClick={() => stage !== null && props.onRemoveStage(stage)}
            >
              Löschen
            </Button>
            <span className="ml-auto text-xs text-ink-subtle">
              {stage !== null ? `${offer.stages.indexOf(stage) + 1} von ${offer.stages.length}` : `${offer.stages.length} Etappen`}
            </span>
          </Bar>
          <Table dense singleLine>
            <TableHead sticky={false}>
              <tr>
                <Th className="w-12" numeric>
                  Nr.
                </Th>
                <Th className="w-28">Datum (Von)</Th>
                <Th>Bezeichnung</Th>
              </tr>
            </TableHead>
            <tbody>
              {offer.stages.map((entry) => {
                const isSelected = entry.id === selectedStageId
                return (
                  <Tr key={entry.id} selected={isSelected}>
                    <Td numeric>{entry.number}</Td>
                    <Td className="tabular-nums">{entry.data.dateFrom === null ? '' : formatDate(entry.data.dateFrom)}</Td>
                    <Td flush>
                      <CellButton selected={isSelected} className="truncate" onClick={() => props.onSelectStage(entry.id)}>
                        {entry.data.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                        {entry.data.isOption && <span className="ml-2 text-xs text-ink-subtle">Option</span>}
                      </CellButton>
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {offer.stages.length === 0 && <ListMessage dense>Keine Etappe.</ListMessage>}
        </div>

        {/* ---- Gewählte Etappe ------------------------------------------------------------ */}
        <div className="min-w-0">
          <TabBar>
            <TabButton current={tab} tab="general" onSelect={setTab}>
              Allgemein
            </TabButton>
            <TabButton current={tab} tab="more" onSelect={setTab}>
              weitere Angaben
            </TabButton>
          </TabBar>
          {stage === null ? (
            <FieldHint className="mt-3">Keine Etappe gewählt.</FieldHint>
          ) : tab === 'general' ? (
            <div className="pt-3">
              <OfferSaveForm saving={props.saving} label="Etappe">
                <FormGrid className="grid-cols-[9rem_minmax(0,1fr)]">
                <Label htmlFor={id('number')}>Arbeitsschrittnr.</Label>
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <TextInput id={id('number')} className="w-20" readOnly value={String(stage.number)} />
                  <Checkbox fieldHeight disabled={fieldsDisabled} checked={stageDraft.isOption} onChange={(checked) => setStage('isOption', checked)}>
                    Optionen
                  </Checkbox>
                  <Label htmlFor={id('name')}>Bezeichnung</Label>
                  <div className="min-w-48 flex-1">
                    <TextInput
                      id={id('name')}
                      maxLength={offerLimits.stageName}
                      disabled={fieldsDisabled}
                      aria-invalid={stageFieldError('name') !== undefined}
                      value={stageDraft.name}
                      onChange={(event) => setStage('name', event.target.value)}
                    />
                  </div>
                </div>

                <Label htmlFor={id('dateFrom')}>Datumsbereich</Label>
                <Field error={stageFieldError('dateFrom') ?? stageFieldError('dateTo') ?? stageFieldError('timeFrom') ?? stageFieldError('dateTimeText')}>
                  <div className="flex flex-wrap items-center gap-2">
                    <TextInput
                      id={id('dateFrom')}
                      type="date"
                      className="w-40"
                      disabled={fieldsDisabled}
                      aria-invalid={stageFieldError('dateFrom') !== undefined}
                      value={stageDraft.dateFrom ?? ''}
                      onChange={(event) => setStage('dateFrom', apiDate(event.target.value))}
                    />
                    <span className="text-sm text-ink-muted">–</span>
                    <TextInput
                      id={id('dateTo')}
                      type="date"
                      aria-label="Datum bis"
                      className="w-40"
                      disabled={fieldsDisabled}
                      aria-invalid={stageFieldError('dateTo') !== undefined}
                      value={stageDraft.dateTo ?? ''}
                      onChange={(event) => setStage('dateTo', apiDate(event.target.value))}
                    />
                    <Label htmlFor={id('timeFrom')} className="ml-2">
                      Zeitraum
                    </Label>
                    <TextInput
                      id={id('timeFrom')}
                      type="time"
                      step={900}
                      className="w-28"
                      disabled={fieldsDisabled}
                      value={shortTime(stageDraft.timeFrom)}
                      onChange={(event) => setStage('timeFrom', apiTime(event.target.value))}
                    />
                    <span className="text-sm text-ink-muted">–</span>
                    <TextInput
                      id={id('timeTo')}
                      type="time"
                      step={900}
                      aria-label="Zeit bis"
                      className="w-28"
                      disabled={fieldsDisabled}
                      value={shortTime(stageDraft.timeTo)}
                      onChange={(event) => setStage('timeTo', apiTime(event.target.value))}
                    />
                    <Label htmlFor={id('dateTimeText')} className="ml-2">
                      Datum/Zeit (Text)
                    </Label>
                    <div className="min-w-40 flex-1">
                      <TextInput
                        id={id('dateTimeText')}
                        maxLength={offerLimits.stageDateTimeText}
                        disabled={fieldsDisabled}
                        value={stageDraft.dateTimeText}
                        onChange={(event) => setStage('dateTimeText', event.target.value)}
                      />
                    </div>
                  </div>
                </Field>
                </FormGrid>
              </OfferSaveForm>

              <div className="mt-4 grid gap-x-6 gap-y-4 2xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
                <section aria-label="Details" className="min-w-0">
                  {stageParts.length > 0 ? (
                    stageParts.map((part) => <div key={part.key}>{part.render(props.partProps)}</div>)
                  ) : (
                    <Section title="Details">
                      <FieldHint className="mt-0">Folgt mit Paket 2: Dienstleistung, Verkauf, Miete, Gebühren, Pauschal (National), Pauschal (International).</FieldHint>
                    </Section>
                  )}
                </section>
                <OfferStageAddressesPanel
                  key={stage.id}
                  stage={stage}
                  selectedAddressId={props.selectedAddressId}
                  onSelect={props.onSelectAddress}
                  draft={props.addressDraft}
                  set={props.setAddress}
                  patch={props.patchAddress}
                  disabled={disabled}
                  onAdd={props.onAddAddress}
                  onRemove={props.onRemoveAddress}
                  fieldError={props.addressFieldError}
                  saving={props.saving}
                />
              </div>
            </div>
          ) : (
            <div className="pt-3">
              <RichTextEditor
                id={id('description')}
                ariaLabel="Weitere Angaben der Etappe"
                value={stageDraft.descriptionText}
                disabled={fieldsDisabled}
                minHeightPx={240}
                invalid={stageFieldError('descriptionText') !== undefined}
                onChange={(value) => setStage('descriptionText', value)}
              />
              {stageFieldError('descriptionText') && <FieldHint tone="error">{stageFieldError('descriptionText')}</FieldHint>}
            </div>
          )}
        </div>
      </div>
    </section>
  )
}
