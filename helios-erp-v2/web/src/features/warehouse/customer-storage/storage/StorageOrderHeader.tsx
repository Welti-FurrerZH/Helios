import type { ReactNode } from 'react'
import { Badge, Bar, LinkButton } from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { formatInstantDate } from '../shared/storageFormat'
import type { StorageOrderHeader as Header } from './customerStorageApi'

// Kopf «Auftrag» der Maske «Kundenlager» (Original: Tabelle `dgrRentAccount` mit einer Zeile; Entwurf
// Kundenlager 2.7): Dossier, Auftrag, Kunde, Adresse, CRE mit Datum, MOD mit Datum in einer Zeile. Kunde und
// Adresse kürzen sich, damit die Zeile bei 1280 px nicht umbricht; schmaler bricht sie um, nichts überlappt.

interface Props {
  header: Header | null
  /** Hinweis rechts, z. B. «Lagermiete-Konto noch nicht eröffnet». */
  hint?: ReactNode
  /** Öffnet die Maske «Auftrag» mit diesem Auftrag. */
  onOpenOrder?: (orderId: string) => void
}

function Entry({ label, children, grow = false }: { label: string; children: ReactNode; grow?: boolean }) {
  return (
    <div className={grow ? 'flex min-w-0 flex-1 basis-40 items-baseline gap-1.5' : 'flex shrink-0 items-baseline gap-1.5'}>
      <dt className="shrink-0 text-xs text-ink-muted">{label}</dt>
      <dd className={grow ? 'min-w-0 truncate' : 'whitespace-nowrap tabular-nums'}>{children}</dd>
    </div>
  )
}

export function StorageOrderHeader({ header, hint, onOpenOrder }: Props) {
  if (header === null) {
    return (
      <Bar as="section" aria-label="Auftrag" className="text-ink-subtle">
        Kein Auftrag geladen. Mit «Suchen» (F3) oder der Schnellsuche einen Auftrag öffnen.
      </Bar>
    )
  }
  const created = [header.createdBy, formatInstantDate(header.createdAt)].filter((part) => part !== '').join(', ')
  const modified = [header.modifiedBy ?? '', formatInstantDate(header.modifiedAt)].filter((part) => part !== '').join(', ')
  return (
    <Bar as="section" aria-label="Auftrag" className="flex-wrap gap-x-5 gap-y-1">
      <dl className="flex min-w-0 flex-1 flex-wrap items-baseline gap-x-5 gap-y-1">
        <Entry label="Dossier">{formatDossierNumber(header.dossierNumber) || '–'}</Entry>
        <Entry label="Auftrag">
          {onOpenOrder !== undefined ? (
            <LinkButton inline title="Auftrag öffnen" onClick={() => onOpenOrder(header.orderId)}>
              {formatOrderNumber(header.number)}
            </LinkButton>
          ) : (
            formatOrderNumber(header.number)
          )}
        </Entry>
        <Entry label="Kunde" grow>
          <span className="font-medium" title={header.customerName}>
            {header.customerName || '(ohne Kunde)'}
          </span>
        </Entry>
        <Entry label="Adresse" grow>
          <span title={header.address}>{header.address}</span>
        </Entry>
        <Entry label="CRE">{created || '–'}</Entry>
        <Entry label="MOD">{modified || '–'}</Entry>
      </dl>
      {hint !== undefined && hint !== null && <Badge tone="warning">{hint}</Badge>}
    </Bar>
  )
}
