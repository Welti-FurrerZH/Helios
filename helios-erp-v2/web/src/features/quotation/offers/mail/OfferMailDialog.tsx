import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'
import { RichTextEditor } from '../../../../components/richtext/RichTextEditor'
import { Banner, Button, Checkbox, Dialog, DialogActions, Field, FieldHint, Select, Spinner, TextInput, ToolbarButton } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { offerEventsQueryKey } from '../offerApi'
import type { OfferPartProps } from '../offerTypes'
import { fetchOfferPrintTemplates, offerPrintKeys, type OfferPrintTemplate } from '../print/offerPrintApi'
import { type OfferMailDraft, offerMailApi, offerMailKeys, type OfferMailSent, parseRecipients, tokenOf } from './offerMailApi'

// «Mailen» der Offerte (Entwurf Offerte 5.8; Original: Kästchen «Mail» der Vorlagenwahl beim Druck,
// `BL:660-680`, `BL:723-755`, danach Outlook). Die Schaltfläche steht in der Werkzeugleiste gleich
// nach «Drucken» (Register `offerToolbarActions`, Paket 5). Der Dialog wählt die Druckvorlage wie der
// Druck; der Server schlägt Empfänger, Betreff und den Text des Mailtexts der Vorlage vor. Der
// Benutzer ändert und sendet; der Server erzeugt das PDF aus dem gespeicherten Stand, sendet mit
// dem PDF als Anhang und schreibt das Journal. Platzhalter ohne Wert müssen vor dem Senden weg.
// Nennt die Vorlage einen Vertrag, liegt er wie im Druck als zweites PDF bei (Kästchen «Vertrag
// beilegen», vorgewählt; Original: zweiter Druckauftrag «Offerte-Vertrag», LLQ:127-138).

export function OfferMailAction(props: OfferPartProps) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <ToolbarButton icon="mail" onClick={() => setOpen(true)} title="Offerte mit PDF an den Kunden mailen">
        Mailen
      </ToolbarButton>
      {open && <OfferMailDialog offerId={props.offerId} onClose={() => setOpen(false)} />}
    </>
  )
}

/** Vorgabe der Auswahl wie beim Druck: die erste Vorlage des Bereichs, sonst die erste überhaupt. */
function preferredTemplate(templates: OfferPrintTemplate[]): string {
  return (templates.find((template) => template.isDepartmentTemplate) ?? templates[0])?.id ?? ''
}

/** Platzhalter `[[Name]]` in einem Text (beim formatierten Text im Text zwischen den Marken). */
function placeholdersIn(text: string): string[] {
  const plain = text.replace(/<[^>]*>/g, '')
  return [...new Set([...plain.matchAll(/\[\[([A-Za-z0-9_]+)\]\]/g)].map((match) => match[1] ?? ''))].filter((name) => name !== '')
}

interface MailEdits {
  /** Vorlage, zu der die Eingaben gehören. */
  templateId: string
  to: string
  subject: string
  body: string
  /** Den Vertrag der Vorlage als zweites PDF beilegen (nur, wenn die Vorlage einen nennt). */
  attachContract: boolean
}

function editsOf(draft: OfferMailDraft): MailEdits {
  return {
    templateId: draft.templateId,
    to: draft.to.join(', '),
    subject: draft.subject,
    body: draft.body,
    attachContract: draft.canAttachContract,
  }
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

function OfferMailDialog(props: { offerId: string; onClose: () => void }) {
  const queryClient = useQueryClient()
  const templateFieldId = useId()
  const toFieldId = useId()
  const subjectFieldId = useId()

  const templatesQuery = useQuery({
    queryKey: offerPrintKeys.templates(props.offerId),
    queryFn: () => fetchOfferPrintTemplates(props.offerId),
  })
  const templates = templatesQuery.data?.templates ?? []
  const [chosen, setChosen] = useState('')
  const templateId = chosen !== '' && templates.some((template) => template.id === chosen) ? chosen : preferredTemplate(templates)

  const draftQuery = useQuery({
    queryKey: offerMailKeys.draft(props.offerId, templateId),
    queryFn: () => offerMailApi.prepare(props.offerId, templateId),
    enabled: templateId !== '',
    // Der Entwurf gilt für diesen Dialog; ein neuer Dialog liest ihn neu.
    gcTime: 0,
    staleTime: Infinity,
  })
  const draft = draftQuery.data?.templateId === templateId ? draftQuery.data : undefined

  const [stored, setStored] = useState<MailEdits | null>(null)
  const edits = stored !== null && stored.templateId === templateId ? stored : draft !== undefined ? editsOf(draft) : null
  const change = (patch: Partial<Omit<MailEdits, 'templateId'>>) => {
    if (edits !== null) {
      setStored({ ...edits, ...patch })
    }
  }

  const [sent, setSent] = useState<OfferMailSent | null>(null)
  const send = useMutation<OfferMailSent, ApiError, MailEdits>({
    mutationFn: (input) =>
      offerMailApi.send(props.offerId, {
        templateId: input.templateId,
        to: parseRecipients(input.to),
        subject: input.subject,
        body: input.body,
        attachContract: input.attachContract,
      }),
    onSuccess: (result) => {
      setSent(result)
      void queryClient.invalidateQueries({ queryKey: offerEventsQueryKey(props.offerId) })
    },
  })

  const busy = send.isPending
  const withContract = draft !== undefined && draft.canAttachContract && edits !== null && edits.attachContract
  const recipients = edits === null ? [] : parseRecipients(edits.to)
  const remaining = edits === null ? [] : [...new Set([...placeholdersIn(edits.subject), ...placeholdersIn(edits.body)])]
  const canSend = edits !== null && sent === null && !busy && recipients.length > 0 && edits.subject.trim() !== '' && edits.body !== '' && remaining.length === 0

  const unavailable = templatesQuery.data !== undefined && !templatesQuery.data.isAvailable
  const empty = templatesQuery.data !== undefined && templatesQuery.data.isAvailable && templates.length === 0

  return (
    <Dialog title="Offerte mailen" size="lg" dismissible={!busy} onClose={props.onClose}>
      <div className="flex flex-col gap-3.5">
        {templatesQuery.isLoading && <Spinner label="Druckvorlagen werden geladen" />}
        {templatesQuery.error && <ErrorBanner error={templatesQuery.error as Error} />}

        {unavailable && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Das Mailen steht noch nicht zur Verfügung.</p>
            <p className="text-xs">Die Druckvorlagen (Modul Dokumente) sind noch nicht angeschlossen; ohne Vorlage gibt es weder PDF noch Mailtext.</p>
          </Banner>
        )}

        {empty && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Für diese Offerte gibt es keine Druckvorlage.</p>
            <p className="text-xs">Vorlagen mit Verwendung «Offerte» oder «alle Dokumente» erfasst die Maske «Druckvorlage».</p>
          </Banner>
        )}

        {templates.length > 0 && (
          <Field label="Druckvorlage" htmlFor={templateFieldId} layout="stacked" hint="Sie bestimmt PDF und Mailtext. Ein Wechsel ersetzt Empfänger, Betreff und Text.">
            <Select
              id={templateFieldId}
              className="w-full"
              value={templateId}
              disabled={busy || sent !== null}
              onChange={(event) => {
                setChosen(event.target.value)
                setStored(null)
              }}
            >
              {templates.map((template) => (
                <option key={template.id} value={template.id}>
                  {template.name}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {draftQuery.isFetching && draft === undefined && <Spinner label="Mail wird vorbereitet" />}
        {draftQuery.error && <ErrorBanner error={draftQuery.error as Error} />}

        {draft !== undefined && edits !== null && (
          <>
            <Field label="An" htmlFor={toFieldId} layout="stacked" hint="Mehrere Empfänger mit Komma trennen." required>
              <TextInput
                id={toFieldId}
                className="w-full"
                type="text"
                inputMode="email"
                autoComplete="off"
                maxLength={2000}
                value={edits.to}
                disabled={busy || sent !== null}
                invalid={recipients.length === 0}
                onChange={(event) => change({ to: event.target.value })}
              />
            </Field>
            <Field label="Betreff" htmlFor={subjectFieldId} layout="stacked" required>
              <TextInput
                id={subjectFieldId}
                className="w-full"
                maxLength={255}
                value={edits.subject}
                disabled={busy || sent !== null}
                invalid={edits.subject.trim() === ''}
                onChange={(event) => change({ subject: event.target.value })}
              />
            </Field>
            <div className="flex flex-col gap-1">
              <span className="text-sm font-medium text-ink">Text</span>
              <RichTextEditor
                key={templateId}
                ariaLabel="Text der Mail"
                value={edits.body}
                minHeightPx={200}
                disabled={busy || sent !== null}
                invalid={edits.body === ''}
                onChange={(value: string) => change({ body: value })}
              />
            </div>

            <dl className="grid grid-cols-[max-content_minmax(0,1fr)] gap-x-3 gap-y-1 text-sm">
              <dt className="text-ink-muted">Absender</dt>
              <dd className="min-w-0 truncate" title={draft.from || undefined}>
                {draft.from !== '' ? draft.from : 'Vorgabe-Absender des Servers'}
              </dd>
              <dt className="text-ink-muted">Antwort an</dt>
              <dd className="min-w-0 truncate" title={draft.replyTo ?? undefined}>
                {draft.replyTo ?? (draft.senderMode === 'clerk' ? 'Absender' : 'Absender des Servers (keine E-Mail des Sachbearbeiters bekannt)')}
              </dd>
              <dt className="text-ink-muted">Anhang</dt>
              <dd className="flex min-w-0 flex-wrap items-center gap-x-4 gap-y-1">
                <span className="min-w-0 truncate" title={draft.attachmentFileName}>
                  {draft.attachmentFileName}
                </span>
                {draft.canAttachContract && (
                  <Checkbox
                    className="shrink-0"
                    label="Vertrag beilegen"
                    title={draft.contractFileName ?? undefined}
                    checked={edits.attachContract}
                    disabled={busy || sent !== null}
                    onChange={(checked) => change({ attachContract: checked })}
                  />
                )}
              </dd>
            </dl>

            {remaining.length > 0 && (
              <Banner tone="warning" role="status" card>
                <p className="font-medium">Diese Platzhalter haben keinen Wert und müssen vor dem Senden ersetzt oder entfernt werden:</p>
                <p className="mt-1 text-xs">{remaining.map(tokenOf).join(', ')}</p>
              </Banner>
            )}

            {draft.split.length > 0 && (
              <Banner tone="warning" role="status" card>
                <p className="font-medium">Durch Formatierung zerrissene Platzhalter (im Mailtext korrigieren):</p>
                <p className="mt-1 text-xs">{draft.split.map(tokenOf).join(', ')}</p>
              </Banner>
            )}

            {draft.warnings.length > 0 && (
              <Banner tone="info" role="status" card>
                <p className="font-medium">Hinweise</p>
                <ul className="mt-1 list-inside list-disc text-xs">
                  {draft.warnings.map((warning) => (
                    <li key={warning}>{warning}</li>
                  ))}
                </ul>
              </Banner>
            )}
          </>
        )}

        {send.error && <ErrorBanner error={send.error} />}

        {sent !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              Die Mail ist gesendet ({sent.recipientCount} Empfänger,{' '}
              {(sent.contractFileName ?? '') !== ''
                ? `Anhänge «${sent.attachmentFileName}» und «${sent.contractFileName}»`
                : `Anhang «${sent.attachmentFileName}»`}
              ).
            </p>
            {sent.unresolved.length > 0 && <p className="mt-1 text-xs">Im PDF nicht ersetzt: {sent.unresolved.map(tokenOf).join(', ')}</p>}
          </Banner>
        )}

        {busy && <FieldHint>{withContract ? 'PDF und Vertrag werden erstellt und die Mail gesendet …' : 'PDF wird erstellt und die Mail gesendet …'}</FieldHint>}

        <DialogActions>
          <Button onClick={props.onClose} disabled={busy}>
            {sent !== null ? 'Schliessen' : 'Abbrechen'}
          </Button>
          {sent === null && (
            <Button variant="primary" icon="mail" onClick={() => edits !== null && send.mutate(edits)} disabled={!canSend}>
              {busy ? 'Sendet …' : 'Senden'}
            </Button>
          )}
        </DialogActions>
      </div>
    </Dialog>
  )
}
