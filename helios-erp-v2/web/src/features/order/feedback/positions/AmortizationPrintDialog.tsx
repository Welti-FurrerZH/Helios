import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, Label, NumberInput, Select, TextInput } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { todayIso } from '../../../../lib/format'
import { useAuth } from '../../../auth/authContext'
import { useOfferDepartments } from '../../../quotation/offers/OfferHeaderForm'
import { toApiError } from '../../../quotation/offers/offerDrafts'
import { type AmortizationPrintInput, feedbackApi, type FeedbackPdf, feedbackQueryKey, findDossierByNumber } from '../feedbackApi'
import { parseAmount, parseDossierNumber, parseOrderNumber, parseTaskNumber } from '../feedbackFormat'

// Dialog «Amortisation Packmaterial drucken» (Original: RP/dlgPostOrderDetail; Entwurf Rückmeldung 2.5,
// 5.5, RF-11, RF-12): Bereich, Datum von, bis, Projekt-Nr., Auftrag-Nr/Schein, Prozentsatz. Der Dialog
// erscheint immer, vorbelegt mit dem Kopf des Reiters; der Bereich wirkt und «Abbrechen» bricht ab
// (A-Rm-09, F-Rm-15). Das PDF öffnet sich wie die Auftragspapiere in einem neuen Reiter des Browsers.

/** Vorbelegung aus dem Kopf des Reiters «Auftragsdetail» (Texte, wie sie dort stehen). */
export interface AmortizationPrintPreset {
  dossier: string
  order: string
  task: string
}

interface Props {
  preset: AmortizationPrintPreset
  onClose(): void
}

/** Vorgaben des Originals (RF-12): ab 01.01.2000 bis heute, 75 Prozent. */
const defaultDateFrom = '2000-01-01'
const defaultPercent = '75'

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

interface CreatedPdf extends FeedbackPdf {
  url: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
}

export function AmortizationPrintDialog({ preset, onClose }: Props) {
  const uid = useId()
  const { session } = useAuth()
  const { departments, failed: departmentsFailed } = useOfferDepartments()
  const scoped = preset.dossier !== '' || preset.order !== ''

  // Mit Dossier oder Auftrag aus dem Kopf gilt die Liste für alle Bereiche; sonst für den eigenen.
  const [departmentId, setDepartmentId] = useState(scoped ? '' : (session?.department?.id ?? ''))
  const [dateFrom, setDateFrom] = useState(defaultDateFrom)
  const [dateTo, setDateTo] = useState(todayIso)
  const [dossier, setDossier] = useState(preset.dossier)
  const [order, setOrder] = useState(preset.order)
  const [task, setTask] = useState(preset.task)
  const [percent, setPercent] = useState(defaultPercent)
  // Vorgabe der Firma (C-063); sie ersetzt die eingebaute Vorgabe, solange der Benutzer nichts getippt hat.
  const percentTouched = useRef(false)
  const companyPercent = useQuery({ queryKey: [...feedbackQueryKey, 'settings'], queryFn: feedbackApi.amortizationPercent, staleTime: 5 * 60_000 })
  useEffect(() => {
    if (!percentTouched.current && companyPercent.data !== undefined && companyPercent.data > 0) {
      setPercent(String(companyPercent.data))
    }
  }, [companyPercent.data])
  const [message, setMessage] = useState<string | null>(null)
  const [created, setCreated] = useState<CreatedPdf | null>(null)

  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)
  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const closeTarget = () => {
    target.current?.close()
    target.current = null
  }

  const build = useMutation<FeedbackPdf, ApiError, { dossierNumber: number | null; input: Omit<AmortizationPrintInput, 'dossierId'> }>({
    mutationFn: async (job) => {
      let dossierId: string | null = null
      if (job.dossierNumber !== null) {
        let hit: { id: string } | null
        try {
          hit = await findDossierByNumber(job.dossierNumber)
        } catch (failure) {
          throw toApiError(failure)
        }
        if (hit === null) {
          throw new ApiError(0, 'order.feedback.dossier_unknown', 'Es gibt kein Dossier mit dieser Projekt-Nr.', [])
        }
        dossierId = hit.id
      }
      return feedbackApi.printAmortization({ ...job.input, dossierId })
    },
    onSuccess: (pdf) => {
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      setCreated({ ...pdf, url, shown })
    },
    onError: closeTarget,
  })
  const busy = build.isPending

  const onPrint = () => {
    if (busy) {
      return
    }
    const parsedDossier = parseDossierNumber(dossier)
    const parsedOrder = parseOrderNumber(order)
    const parsedTask = parseTaskNumber(task)
    const parsedPercent = parseAmount(percent)
    const problem =
      dateFrom === '' || dateTo === ''
        ? 'Bitte «Datum von» und «bis» angeben.'
        : dateFrom > dateTo
          ? '«Datum von» liegt nach «bis».'
          : !parsedDossier.valid
            ? 'Die Projekt-Nr. ist nicht lesbar (Beispiel: 226.11.04.003).'
            : !parsedOrder.valid
              ? 'Die Auftrag-Nr. ist nicht lesbar (Beispiel: 300-00001).'
              : !parsedTask.valid
                ? 'Der Schein ist eine Zahl ab 1.'
                : parsedTask.value !== null && parsedOrder.value === null
                  ? 'Der Schein wirkt nur zusammen mit der Auftrag-Nr.'
                  : !parsedPercent.valid || (parsedPercent.value ?? 0) > 100
                    ? 'Der Prozentsatz liegt zwischen 0 und 100.'
                    : null
    setMessage(problem)
    if (problem !== null) {
      return
    }
    setCreated(null)
    build.reset()
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Amortisation Packmaterial'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    build.mutate({
      dossierNumber: parsedDossier.value,
      input: {
        departmentId: departmentId === '' ? null : departmentId,
        dateFrom,
        dateTo,
        orderNumber: parsedOrder.value,
        taskNumber: parsedTask.value,
        percent: parsedPercent.value ?? 0,
      },
    })
  }

  const onOpen = () => {
    if (created !== null) {
      window.open(created.url, '_blank')
    }
  }

  const onDownload = () => {
    if (created === null) {
      return
    }
    const link = document.createElement('a')
    link.href = created.url
    link.download = created.fileName
    document.body.append(link)
    link.click()
    link.remove()
  }

  const shownError = message ?? build.error?.message ?? null

  return (
    <Dialog title="Amortisation Packmaterial drucken" size="md" dismissible={!busy} onClose={onClose}>
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          onPrint()
        }}
      >
        <Field label="Bereich" htmlFor={`${uid}-department`} layout="stacked" hint={departmentsFailed ? 'Die Bereiche konnten nicht geladen werden.' : undefined}>
          <Select id={`${uid}-department`} autoFocus disabled={busy} value={departmentId} onChange={(event) => setDepartmentId(event.target.value)}>
            <option value="">(alle Bereiche)</option>
            {departments
              .filter((department) => !department.isDeleted || department.id === departmentId)
              .map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                </option>
              ))}
          </Select>
        </Field>

        <div className="grid grid-cols-2 gap-x-4 gap-y-3.5">
          <Field label="Datum von" htmlFor={`${uid}-from`} layout="stacked">
            <TextInput id={`${uid}-from`} type="date" className="w-40" disabled={busy} value={dateFrom} onChange={(event) => setDateFrom(event.target.value)} />
          </Field>
          <Field label="bis" htmlFor={`${uid}-to`} layout="stacked">
            <TextInput id={`${uid}-to`} type="date" className="w-40" disabled={busy} value={dateTo} onChange={(event) => setDateTo(event.target.value)} />
          </Field>

          <Field label="Projekt-Nr." htmlFor={`${uid}-dossier`} layout="stacked">
            <TextInput
              id={`${uid}-dossier`}
              className="w-40 tabular-nums"
              inputMode="numeric"
              autoComplete="off"
              disabled={busy}
              value={dossier}
              onChange={(event) => setDossier(event.target.value)}
            />
          </Field>
          <div>
            <Label htmlFor={`${uid}-order`} stacked>
              Auftrag-Nr/Schein
            </Label>
            <div className="flex items-center gap-1.5">
              <TextInput id={`${uid}-order`} className="w-32 tabular-nums" autoComplete="off" disabled={busy} value={order} onChange={(event) => setOrder(event.target.value)} />
              <span className="text-ink-muted">/</span>
              <TextInput
                aria-label="Schein (Etappe)"
                className="w-14 tabular-nums"
                inputMode="numeric"
                autoComplete="off"
                disabled={busy}
                value={task}
                onChange={(event) => setTask(event.target.value)}
              />
            </div>
          </div>

          <Field label="Prozentsatz" htmlFor={`${uid}-percent`} layout="stacked">
            <NumberInput id={`${uid}-percent`} className="w-24" disabled={busy} value={percent} onChange={(event) => {
                percentTouched.current = true
                setPercent(event.target.value)
              }}
            />
          </Field>
        </div>

        <FieldHint>Gedruckt wird der gespeicherte Stand. Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>

        {shownError !== null && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{shownError}</p>
            {message === null && build.error && build.error.details.length > 1 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {build.error.details.map((detail) => (
                  <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
                ))}
              </ul>
            )}
          </Banner>
        )}

        {created !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              {created.fileName}
              {created.pageCount > 0 ? ` (${created.pageCount} ${created.pageCount === 1 ? 'Seite' : 'Seiten'})` : ''}
            </p>
            {!created.shown && <p className="mt-1 text-xs">Der Browser hat den neuen Reiter blockiert: «PDF öffnen» zeigt das PDF.</p>}
          </Banner>
        )}

        <DialogActions>
          {created !== null && (
            <>
              <Button onClick={onOpen}>PDF öffnen</Button>
              <Button onClick={onDownload}>Herunterladen</Button>
            </>
          )}
          <Button onClick={onClose} disabled={busy}>
            {created === null ? 'Abbrechen' : 'Schliessen'}
          </Button>
          <Button type="submit" variant="primary" icon="print" disabled={busy}>
            {busy ? 'Erstellt …' : 'Drucken'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
