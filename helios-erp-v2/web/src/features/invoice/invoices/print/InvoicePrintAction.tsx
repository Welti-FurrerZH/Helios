import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, Field, FieldHint, Select, Spinner, ToolbarButton } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import {
  fetchInvoicePdf,
  fetchInvoicePrintTemplates,
  type InvoicePdfFile,
  invoicePrintKeys,
  invoiceStatusClosed,
  invoiceStatusFinal,
  preferredInvoiceTemplate,
} from './invoicePrintApi'

// «Drucken» der Rechnung (Entwurf Rechnung 5.7 und 5.8; Original: Datei › Drucken und Werkzeugleiste
// «Drucken», XI:976-984, XI:1006-1020). Die Schaltfläche steht an ihrem Ort in der Werkzeugleiste der
// Maske; der Dialog wählt wahlweise eine Druckvorlage, «Vorschau» erzeugt das PDF auf dem Server und
// zeigt es in einem neuen Reiter des Browsers, dort wird es gedruckt oder gespeichert.
// Entwurf: Vermerk «Entwurf», keine Nummer, kein Zahlteil; die Vorschau hat keine Wirkung.
// Definitive Rechnung: Geliefert wird der beim Abschliessen abgelegte Beleg; «Kopie» erzeugt neu.
// Drucken darf, wer die Rechnung lesen darf.

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

export interface InvoicePrintActionProps {
  /** Die gespeicherte Rechnung; `null`, solange der Vorschlag noch nicht gespeichert ist. */
  invoiceId: string | null
  /** Status der Rechnung (35, 40, 45); `null` beim Vorschlag. */
  status: number | null
  /** Die Maske trägt ungespeicherte Eingaben; gedruckt wird der gespeicherte Stand. */
  hasUnsavedChanges?: boolean
  /** Speichert die Eingaben der Maske; `true`, wenn gespeichert. */
  saveUnsaved?: () => Promise<boolean>
  disabled?: boolean
  /** Nach einem Druck: Die Maske liest Journal und Stand neu, wenn sie das zeigt. */
  onPrinted?: () => void
}

export function InvoicePrintAction(props: InvoicePrintActionProps) {
  const [open, setOpen] = useState(false)
  const [saving, setSaving] = useState(false)
  const { invoiceId, hasUnsavedChanges, saveUnsaved } = props

  /**
   * Gedruckt wird der gespeicherte Stand: Ungespeichertes wird vorher gespeichert. Geht das nicht
   * (Fehler, keine Speicherfunktion), entscheidet der Benutzer; die Fehlermeldung zeigt die Maske.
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

  const unsaved = invoiceId === null
  return (
    <>
      <ToolbarButton
        icon="print"
        onClick={() => void onPrint()}
        disabled={props.disabled === true || saving || unsaved}
        title={unsaved ? 'Die Rechnung zuerst speichern' : 'Rechnung als PDF drucken'}
      >
        {saving ? 'Speichert …' : 'Drucken'}
      </ToolbarButton>
      {open && invoiceId !== null && (
        <InvoicePrintDialog invoiceId={invoiceId} status={props.status} onPrinted={props.onPrinted} onClose={() => setOpen(false)} />
      )}
    </>
  )
}

interface CreatedPdf extends InvoicePdfFile {
  url: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
  asCopy: boolean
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

function ErrorBanner(props: { error: ApiError }) {
  return (
    <Banner tone="error" role="alert" card>
      <p className="font-medium">{props.error.message}</p>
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

export interface InvoicePrintDialogProps {
  invoiceId: string
  /** Status der Rechnung (35, 40, 45). */
  status: number | null
  onPrinted?: (() => void) | undefined
  onClose: () => void
}

/** Der Dialog «Rechnung drucken»; die Maske kann ihn auch ohne die Schaltfläche öffnen (Menü «Datei › Drucken»). */
export function InvoicePrintDialog(props: InvoicePrintDialogProps) {
  const selectId = useId()
  const isBooked = (props.status ?? 0) >= invoiceStatusClosed
  const isFinal = (props.status ?? 0) >= invoiceStatusFinal

  const templatesQuery = useQuery({
    queryKey: invoicePrintKeys.templates(props.invoiceId),
    queryFn: () => fetchInvoicePrintTemplates(props.invoiceId),
  })
  const templates = templatesQuery.data?.templates ?? []
  // `null` = noch nichts gewählt: es gilt die Vorgabe; '' = bewusst ohne Vorlage.
  const [chosen, setChosen] = useState<string | null>(null)
  const templateId = chosen !== null && (chosen === '' || templates.some((template) => template.id === chosen)) ? chosen : preferredInvoiceTemplate(templates)
  const [asCopy, setAsCopy] = useState(false)

  // Der abgelegte Beleg einer definitiven Rechnung kommt, wie er ist; eine Vorlage wirkt nur auf ein neu erzeugtes PDF.
  const archived = isFinal && !asCopy && templatesQuery.data?.hasArchive === true

  const [created, setCreated] = useState<CreatedPdf | null>(null)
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

  const { onPrinted } = props
  const preview = useMutation<InvoicePdfFile, ApiError, { templateId: string; asCopy: boolean }>({
    mutationFn: (input) => fetchInvoicePdf(props.invoiceId, input.templateId, input.asCopy),
    onSuccess: (pdf, input) => {
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      setCreated({ ...pdf, url, shown, asCopy: input.asCopy })
      onPrinted?.()
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })

  const busy = preview.isPending
  const ready = templatesQuery.data !== undefined

  const onPreview = () => {
    if (busy || !ready) {
      return
    }
    setCreated(null)
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Rechnung'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    preview.mutate({ templateId, asCopy: isBooked && asCopy })
  }

  const templateHint = archived
    ? 'Geliefert wird der beim Abschliessen abgelegte Beleg. Die Vorlage gilt für eine Kopie.'
    : templateId === ''
      ? 'Ohne Vorlage gilt das Drucklayout des Bereichs.'
      : 'Die Vorlage liefert Drucklayout, Fusstext, Werbetext und Grussformel.'

  return (
    <Dialog title="Rechnung drucken" size="md" dismissible={!busy} onClose={props.onClose}>
      <div className="flex flex-col gap-3.5">
        {templatesQuery.isLoading && <Spinner label="Druckvorlagen werden geladen" />}

        {templatesQuery.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">Die Druckvorlagen konnten nicht geladen werden: {(templatesQuery.error as Error).message}</p>
          </Banner>
        )}

        {ready && (
          <Field label="Druckvorlage" htmlFor={selectId} layout="stacked" hint={templateHint}>
            <Select
              id={selectId}
              className="w-full"
              value={templateId}
              disabled={busy || archived}
              onChange={(event) => {
                setChosen(event.target.value)
                setCreated(null)
              }}
            >
              <option value="">(ohne Druckvorlage)</option>
              {templates.map((template) => (
                <option key={template.id} value={template.id}>
                  {template.name}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {ready && isBooked && (
          <Checkbox
            label="Als Kopie drucken"
            hint="Erzeugt das PDF neu, mit dem Zusatz «Kopie» im Titel."
            checked={asCopy}
            disabled={busy}
            onChange={(checked) => {
              setAsCopy(checked)
              setCreated(null)
            }}
          />
        )}

        {ready && !isBooked && (
          <Banner tone="info" role="status" card>
            <p className="font-medium">Die Rechnung ist ein Entwurf.</p>
            <p className="text-xs">Das PDF trägt den Vermerk «Entwurf», hat keine Rechnungsnummer und keinen Zahlteil. Gedruckt wird der gespeicherte Stand.</p>
          </Banner>
        )}

        {isFinal && templatesQuery.data?.hasPaymentSlip === false && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Der QR-Zahlteil steht noch nicht zur Verfügung.</p>
            <p className="text-xs">Die Zahlungsangaben stehen als Text auf der Rechnung.</p>
          </Banner>
        )}

        {preview.error && <ErrorBanner error={preview.error} />}

        {created !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              {created.asCopy ? 'Kopie erstellt' : 'PDF erstellt'}
              {pageText(created.pageCount)}
              {created.shown ? ', es ist in einem neuen Reiter geöffnet.' : '.'}
            </p>
            <p className="min-w-0 truncate text-xs" title={created.fileName}>
              {created.fileName}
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

        {created !== null && created.warnings.length > 0 && (
          <Banner tone="info" role="status" card>
            <p className="font-medium">Hinweise</p>
            <ul className="mt-1 list-inside list-disc text-xs">
              {created.warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          </Banner>
        )}

        {busy && <FieldHint>PDF wird erstellt …</FieldHint>}

        <DialogActions>
          <Button onClick={props.onClose} disabled={busy}>
            Schliessen
          </Button>
          <Button variant="primary" icon="preview" onClick={onPreview} disabled={busy || !ready}>
            {busy ? 'Erstellt …' : 'Vorschau'}
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
