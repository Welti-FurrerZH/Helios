import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, Select, Spinner, ToolbarButton } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import type { OfferPartProps } from '../offerTypes'
import {
  fetchOfferContractPdf,
  fetchOfferPdf,
  fetchOfferPrintTemplates,
  type OfferPdf,
  offerPrintKeys,
  type OfferPrintTemplate,
} from './offerPrintApi'

// «Drucken» der Offerte (Entwurf Offerte 5.7; Original: Datei › Drucken mit der Vorlagenwahl
// `dlgSelectPrintTemplate`, BL:660-680). Die Schaltfläche steht in der Werkzeugleiste der Maske
// (Register `offerToolbarActions`, Paket 4). Der Dialog wählt die Druckvorlage; «Vorschau» erzeugt
// das PDF auf dem Server (Stufe 2: mit dem Briefkopf aus dem Drucklayout der Vorlage) und zeigt es
// in einem neuen Reiter des Browsers, dort wird es gedruckt oder gespeichert. Nennt die Vorlage einen
// Vertrag, entsteht er gleichzeitig als zweites PDF. Nicht ersetzte Marken und Hinweise stehen
// danach im Dialog.
// Drucken darf, wer die Offerte lesen darf, auch eine umgewandelte (Entwurf 3.6, Regel 4).

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

export function OfferPrintAction(props: OfferPartProps) {
  const [open, setOpen] = useState(false)
  const [saving, setSaving] = useState(false)
  const { hasUnsavedChanges, saveUnsaved } = props

  /**
   * Gedruckt wird der gespeicherte Stand (Paket 7): Ungespeichertes wird vorher gespeichert. Geht
   * das nicht (Fehler, Teil ohne Speicherfunktion), entscheidet der Benutzer; die Fehlermeldung
   * zeigt der Rahmen bzw. der Teil.
   */
  const onPrint = async () => {
    if (saving) {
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
      if (!saved && !window.confirm('Ungespeicherte Änderungen fehlen im Druck. Trotzdem drucken?')) {
        return
      }
    }
    setOpen(true)
  }

  return (
    <>
      <ToolbarButton icon="print" onClick={() => void onPrint()} disabled={saving} title="Offerte als PDF drucken">
        {saving ? 'Speichert …' : 'Drucken'}
      </ToolbarButton>
      {open && <OfferPrintDialog offerId={props.offerId} onClose={() => setOpen(false)} />}
    </>
  )
}

/** Vorgabe der Auswahl: die erste Vorlage des Bereichs, sonst die erste überhaupt. */
function preferredTemplate(templates: OfferPrintTemplate[]): string {
  return (templates.find((template) => template.isDepartmentTemplate) ?? templates[0])?.id ?? ''
}

interface CreatedPdf extends OfferPdf {
  url: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
}

function openPdf(pdf: CreatedPdf) {
  window.open(pdf.url, '_blank')
}

function downloadPdf(pdf: CreatedPdf) {
  const link = document.createElement('a')
  link.href = pdf.url
  link.download = pdf.fileName
  document.body.append(link)
  link.click()
  link.remove()
}

function pageText(pageCount: number): string {
  return pageCount > 0 ? ` (${pageCount} ${pageCount === 1 ? 'Seite' : 'Seiten'})` : ''
}

function ErrorBanner(props: { title?: string; error: ApiError }) {
  return (
    <Banner tone="error" role="alert" card>
      <p className="font-medium">
        {props.title !== undefined ? `${props.title}: ` : ''}
        {props.error.message}
      </p>
      {props.error.details.length > 1 && (
        <ul className="mt-1 list-inside list-disc text-xs">
          {props.error.details.map((detail) => (
            <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
          ))}
        </ul>
      )}
    </Banner>
  )
}

/** Nicht ersetzte Marken und Hinweise eines erzeugten PDF. */
function IssueBanners(props: { pdf: CreatedPdf; subject: string }) {
  return (
    <>
      {props.pdf.unresolved.length > 0 && (
        <Banner tone="warning" role="status" card>
          <p className="font-medium">Nicht ersetzte Marken {props.subject} (sie fehlen im PDF):</p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {props.pdf.unresolved.map((name) => (
              <li key={name}>{`[[${name}]]`}</li>
            ))}
          </ul>
        </Banner>
      )}
      {props.pdf.warnings.length > 0 && (
        <Banner tone="info" role="status" card>
          <p className="font-medium">Hinweise {props.subject}</p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {props.pdf.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </Banner>
      )}
    </>
  )
}

function OfferPrintDialog(props: { offerId: string; onClose: () => void }) {
  const selectId = useId()
  const templatesQuery = useQuery({
    queryKey: offerPrintKeys.templates(props.offerId),
    queryFn: () => fetchOfferPrintTemplates(props.offerId),
  })
  const templates = templatesQuery.data?.templates ?? []
  const [chosen, setChosen] = useState('')
  const templateId = chosen !== '' && templates.some((template) => template.id === chosen) ? chosen : preferredTemplate(templates)
  const withContract = templates.find((template) => template.id === templateId)?.hasContract === true

  const [created, setCreated] = useState<CreatedPdf | null>(null)
  const [contract, setContract] = useState<CreatedPdf | null>(null)
  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)

  // Die erzeugten PDF bleiben eine Weile erreichbar und werden dann freigegeben.
  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const keep = (pdf: OfferPdf, shown: boolean): CreatedPdf => {
    const url = URL.createObjectURL(pdf.blob)
    urls.current.push(url)
    return { ...pdf, url, shown }
  }

  const preview = useMutation<OfferPdf, ApiError, string>({
    mutationFn: (id) => fetchOfferPdf(props.offerId, id),
    onSuccess: (pdf) => {
      const tab = target.current
      const shown = tab !== null && !tab.closed
      const kept = keep(pdf, shown)
      if (shown) {
        tab.location.href = kept.url
      }
      target.current = null
      setCreated(kept)
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })

  // Der Vertrag der Vorlage entsteht gleichzeitig als zweites PDF (Original: zweiter Druckauftrag
  // «Offerte-Vertrag», LLQ:127-138). Einen zweiten Reiter öffnet der Browser ohne Klick nicht; der
  // Dialog bietet ihn zum Öffnen und Herunterladen an.
  const contractPreview = useMutation<OfferPdf, ApiError, string>({
    mutationFn: (id) => fetchOfferContractPdf(props.offerId, id),
    onSuccess: (pdf) => setContract(keep(pdf, false)),
  })

  const busy = preview.isPending || contractPreview.isPending

  const onPreview = () => {
    if (templateId === '' || busy) {
      return
    }
    setCreated(null)
    setContract(null)
    contractPreview.reset()
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Offerte'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    preview.mutate(templateId)
    if (withContract) {
      contractPreview.mutate(templateId)
    }
  }

  const unavailable = templatesQuery.data !== undefined && !templatesQuery.data.isAvailable
  const empty = templatesQuery.data !== undefined && templatesQuery.data.isAvailable && templates.length === 0

  return (
    <Dialog title="Offerte drucken" size="md" dismissible={!busy} onClose={props.onClose}>
      <div className="flex flex-col gap-3.5">
        {templatesQuery.isLoading && <Spinner label="Druckvorlagen werden geladen" />}

        {templatesQuery.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">Die Druckvorlagen konnten nicht geladen werden: {(templatesQuery.error as Error).message}</p>
          </Banner>
        )}

        {unavailable && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Der Druck steht noch nicht zur Verfügung.</p>
            <p className="text-xs">Die Druckvorlagen (Modul Dokumente) sind noch nicht angeschlossen.</p>
          </Banner>
        )}

        {empty && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Für diese Offerte gibt es keine Druckvorlage.</p>
            <p className="text-xs">Vorlagen mit Verwendung «Offerte» oder «alle Dokumente» erfasst die Maske «Druckvorlage».</p>
          </Banner>
        )}

        {templates.length > 0 && (
          <Field
            label="Druckvorlage"
            htmlFor={selectId}
            layout="stacked"
            hint={
              withContract
                ? 'Gedruckt wird der gespeicherte Stand der Offerte; der Vertrag der Vorlage entsteht als zweites PDF.'
                : 'Gedruckt wird der gespeicherte Stand der Offerte.'
            }
          >
            <Select
              id={selectId}
              className="w-full"
              value={templateId}
              disabled={busy}
              onChange={(event) => {
                setChosen(event.target.value)
                setCreated(null)
                setContract(null)
                contractPreview.reset()
              }}
            >
              {templates.map((template) => (
                <option key={template.id} value={template.id}>
                  {template.hasContract ? `${template.name} (mit Vertrag)` : template.name}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {preview.error && <ErrorBanner error={preview.error} />}

        {created !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              PDF erstellt{pageText(created.pageCount)}
              {created.shown ? ', es ist in einem neuen Reiter geöffnet.' : '.'}
            </p>
            <div className="mt-3 flex flex-wrap gap-2">
              <Button size="sm" icon="preview" onClick={() => openPdf(created)}>
                PDF öffnen
              </Button>
              <Button size="sm" icon="download" onClick={() => downloadPdf(created)}>
                Herunterladen
              </Button>
            </div>
          </Banner>
        )}

        {contract !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">Vertrag als zweites PDF erstellt{pageText(contract.pageCount)}.</p>
            <div className="mt-3 flex flex-wrap gap-2">
              <Button size="sm" icon="preview" onClick={() => openPdf(contract)}>
                Vertrag öffnen
              </Button>
              <Button size="sm" icon="download" onClick={() => downloadPdf(contract)}>
                Vertrag herunterladen
              </Button>
            </div>
          </Banner>
        )}

        {contractPreview.error && <ErrorBanner title="Der Vertrag konnte nicht erstellt werden" error={contractPreview.error} />}

        {created !== null && <IssueBanners pdf={created} subject="der Offerte" />}
        {contract !== null && <IssueBanners pdf={contract} subject="des Vertrags" />}

        {busy && <FieldHint>{contractPreview.isPending ? 'PDF und Vertrag werden erstellt …' : 'PDF wird erstellt …'}</FieldHint>}

        <DialogActions>
          <Button onClick={props.onClose} disabled={busy}>
            Schliessen
          </Button>
          <Button variant="primary" icon="preview" onClick={onPreview} disabled={busy || templateId === ''}>
            {busy ? 'Erstellt …' : 'Vorschau'}
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
