import { useMutation, useQuery } from '@tanstack/react-query'
import { useId, useState } from 'react'
import { RichTextEditor } from '../../../../components/richtext/RichTextEditor'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, Select, Spinner, TextInput, ToolbarButton } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { fetchInvoicePrintTemplates, invoicePrintKeys, invoiceStatusFinal, preferredInvoiceTemplate } from '../print/invoicePrintApi'
import { invoiceMailApi, invoiceMailKeys, type InvoiceMailProposal, type InvoiceMailSent, parseRecipients, placeholdersIn, tokenOf } from './invoiceMailApi'

// «Mailen» der Rechnung (Entwurf Rechnung 5.8; Original: Versand über Outlook nach dem Druck). Die
// Schaltfläche steht in der Werkzeugleiste gleich nach «Drucken». Gemailt wird nur die definitive
// Rechnung (Status 45): Der Server schlägt Empfänger (E-Mail des Kontakts, sonst der
// Rechnungsadresse), Betreff «Rechnung {Nr}» und den Mailtext der gewählten Druckvorlage vor. Der
// Benutzer ändert und sendet; der Server hängt den abgelegten Beleg als PDF an, sendet und schreibt
// das Journal. Marken ohne Wert müssen vor dem Senden weg.

export interface InvoiceMailActionProps {
  /** Die gespeicherte Rechnung; `null`, solange der Vorschlag noch nicht gespeichert ist. */
  invoiceId: string | null
  /** Status der Rechnung (35, 40, 45); `null` beim Vorschlag. */
  status: number | null
  /** Der Benutzer darf die Rechnung ändern (Recht `invoice.invoices.edit`). */
  canEdit: boolean
  disabled?: boolean
  /** Nach dem Versand: Die Maske liest das Journal neu, wenn sie es zeigt. */
  onSent?: () => void
}

export function InvoiceMailAction(props: InvoiceMailActionProps) {
  const [open, setOpen] = useState(false)
  const isFinal = props.status === invoiceStatusFinal
  const title = !props.canEdit
    ? 'Mailen verlangt das Recht, Rechnungen zu ändern'
    : isFinal
      ? 'Rechnung mit PDF an den Kunden mailen'
      : 'Gemailt wird erst die definitive Rechnung'
  return (
    <>
      <ToolbarButton
        icon="mail"
        onClick={() => setOpen(true)}
        disabled={props.disabled === true || props.invoiceId === null || !isFinal || !props.canEdit}
        title={title}
      >
        Mailen
      </ToolbarButton>
      {open && props.invoiceId !== null && <InvoiceMailDialog invoiceId={props.invoiceId} onSent={props.onSent} onClose={() => setOpen(false)} />}
    </>
  )
}

interface MailEdits {
  /** Vorlage, zu der die Eingaben gehören ('' = ohne Vorlage). */
  templateId: string
  to: string
  subject: string
  body: string
}

function editsOf(proposal: InvoiceMailProposal): MailEdits {
  return { templateId: proposal.templateId ?? '', to: proposal.to.join(', '), subject: proposal.subject, body: proposal.body }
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

export interface InvoiceMailDialogProps {
  invoiceId: string
  onSent?: (() => void) | undefined
  onClose: () => void
}

/** Der Dialog «Rechnung mailen». */
export function InvoiceMailDialog(props: InvoiceMailDialogProps) {
  const templateFieldId = useId()
  const toFieldId = useId()
  const subjectFieldId = useId()

  const templatesQuery = useQuery({
    queryKey: invoicePrintKeys.templates(props.invoiceId),
    queryFn: () => fetchInvoicePrintTemplates(props.invoiceId),
  })
  const templates = templatesQuery.data?.templates ?? []
  // Vorgabe wie auf dem Server: die erste Vorlage «Rechnung» des Bereichs; gibt es nur Vorlagen für
  // alle Dokumente, die erste davon. Ohne Vorlagen ('') gibt es keinen Mailtext.
  const [chosen, setChosen] = useState('')
  const templateId = templates.some((template) => template.id === chosen) ? chosen : preferredInvoiceTemplate(templates) || (templates[0]?.id ?? '')

  const proposalQuery = useQuery({
    queryKey: invoiceMailKeys.proposal(props.invoiceId, templateId),
    queryFn: () => invoiceMailApi.proposal(props.invoiceId, templateId),
    enabled: templatesQuery.data !== undefined,
    // Der Vorschlag gilt für diesen Dialog; ein neuer Dialog liest ihn neu.
    gcTime: 0,
    staleTime: Infinity,
  })
  const proposal = proposalQuery.data !== undefined && (proposalQuery.data.templateId ?? '') === templateId ? proposalQuery.data : undefined

  const [stored, setStored] = useState<MailEdits | null>(null)
  const edits = stored !== null && stored.templateId === templateId ? stored : proposal !== undefined ? editsOf(proposal) : null
  const change = (patch: Partial<Omit<MailEdits, 'templateId'>>) => {
    if (edits !== null) {
      setStored({ ...edits, ...patch })
    }
  }

  const { onSent } = props
  const [sent, setSent] = useState<InvoiceMailSent | null>(null)
  const send = useMutation<InvoiceMailSent, ApiError, MailEdits>({
    mutationFn: (input) =>
      invoiceMailApi.send(props.invoiceId, {
        templateId: input.templateId === '' ? null : input.templateId,
        to: parseRecipients(input.to),
        subject: input.subject,
        body: input.body,
      }),
    onSuccess: (result) => {
      setSent(result)
      onSent?.()
    },
  })

  const busy = send.isPending
  const locked = busy || sent !== null
  const recipients = edits === null ? [] : parseRecipients(edits.to)
  const remaining = edits === null ? [] : [...new Set([...placeholdersIn(edits.subject), ...placeholdersIn(edits.body)])]
  const canSend = edits !== null && sent === null && !busy && recipients.length > 0 && edits.subject.trim() !== '' && edits.body !== '' && remaining.length === 0

  return (
    <Dialog title="Rechnung mailen" size="lg" dismissible={!busy} onClose={props.onClose}>
      <div className="flex flex-col gap-3.5">
        {templatesQuery.isLoading && <Spinner label="Druckvorlagen werden geladen" />}
        {templatesQuery.error && <ErrorBanner error={templatesQuery.error as Error} />}

        {templatesQuery.data !== undefined && (
          <Field
            label="Druckvorlage"
            htmlFor={templateFieldId}
            layout="stacked"
            hint="Sie bestimmt den Mailtext. Ein Wechsel ersetzt Empfänger, Betreff und Text. Angehängt wird der Beleg der Rechnung."
          >
            <Select
              id={templateFieldId}
              className="w-full"
              value={templateId}
              disabled={locked || templates.length === 0}
              onChange={(event) => {
                setChosen(event.target.value)
                setStored(null)
              }}
            >
              {templates.length === 0 && <option value="">(keine Druckvorlage vorhanden)</option>}
              {templates.map((template) => (
                <option key={template.id} value={template.id}>
                  {template.name}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {proposalQuery.isFetching && proposal === undefined && <Spinner label="Mail wird vorbereitet" />}
        {proposalQuery.error && <ErrorBanner error={proposalQuery.error as Error} />}

        {proposal !== undefined && edits !== null && (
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
                disabled={locked}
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
                disabled={locked}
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
                disabled={locked}
                invalid={edits.body === ''}
                onChange={(value: string) => change({ body: value })}
              />
            </div>

            <dl className="grid grid-cols-[max-content_minmax(0,1fr)] gap-x-3 gap-y-1 text-sm">
              <dt className="text-ink-muted">Absender</dt>
              <dd className="min-w-0 truncate" title={proposal.from || undefined}>
                {proposal.from !== '' ? proposal.from : 'Vorgabe-Absender des Servers'}
              </dd>
              <dt className="text-ink-muted">Antwort an</dt>
              <dd className="min-w-0 truncate" title={proposal.replyTo ?? undefined}>
                {proposal.replyTo ?? (proposal.senderMode === 'clerk' ? 'Absender' : 'Absender des Servers (keine E-Mail des Sachbearbeiters bekannt)')}
              </dd>
              <dt className="text-ink-muted">Anhang</dt>
              <dd className="min-w-0 truncate" title={proposal.attachmentFileName}>
                {proposal.attachmentFileName}
              </dd>
            </dl>

            {remaining.length > 0 && (
              <Banner tone="warning" role="status" card>
                <p className="font-medium">Diese Marken haben keinen Wert und müssen vor dem Senden ersetzt oder entfernt werden:</p>
                <p className="mt-1 text-xs">{remaining.map(tokenOf).join(', ')}</p>
              </Banner>
            )}

            {proposal.split.length > 0 && (
              <Banner tone="warning" role="status" card>
                <p className="font-medium">Durch Formatierung zerrissene Marken (im Mailtext korrigieren):</p>
                <p className="mt-1 text-xs">{proposal.split.map(tokenOf).join(', ')}</p>
              </Banner>
            )}

            {proposal.warnings.length > 0 && (
              <Banner tone="info" role="status" card>
                <p className="font-medium">Hinweise</p>
                <ul className="mt-1 list-inside list-disc text-xs">
                  {proposal.warnings.map((warning) => (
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
              Die Mail ist gesendet ({sent.recipientCount} Empfänger, Anhang «{sent.attachmentFileName}»).
            </p>
            {sent.warnings.length > 0 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {sent.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            )}
          </Banner>
        )}

        {busy && <FieldHint>Die Mail wird mit dem PDF gesendet …</FieldHint>}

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
