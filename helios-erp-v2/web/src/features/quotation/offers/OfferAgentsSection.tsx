import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, BannerAction, Button, Section } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { OfferAddressBox } from './OfferAddressBox'
import { offerApi, offerQueryKey } from './offerApi'
import { toApiError } from './offerDrafts'
import { type Offer, type OfferAgents, type OfferPartProps, useOfferPartUnsaved } from './offerTypes'

// Bereich «Adressen» des Reiters «International» (Quotation.resolved.xml:2089-2101): die drei
// Agenten der Offerte. Paket 3 bindet ihn in seinen Reiter ein:
//
//   <OfferAgentsSection {...props} />          // props: OfferPartProps des Reiters
//
// Die Agenten gehören zum Kopf, werden aber mit einem eigenen Befehl gespeichert
// (`PUT /{id}/agents`), damit das Kopfformular sie nie mit einem älteren Stand überschreibt. Die
// neue Versionsmarke des Kopfs meldet der Bereich dem Rahmen (`onHeaderVersionChanged`).

type AgentKey = 'booking' | 'origin' | 'destination'

const agents: { key: AgentKey; title: string; address: keyof OfferAgents; contact: keyof OfferAgents }[] = [
  { key: 'booking', title: 'Buchungs-Agent', address: 'bookingAgentAddressId', contact: 'bookingAgentContactId' },
  { key: 'origin', title: 'Absender-Agent', address: 'originAgentAddressId', contact: 'originAgentContactId' },
  { key: 'destination', title: 'Empfänger-Agent', address: 'destinationAgentAddressId', contact: 'destinationAgentContactId' },
]

export function OfferAgentsSection(props: OfferPartProps) {
  const queryClient = useQueryClient()
  const { data: offer } = useQuery({ queryKey: offerQueryKey(props.offerId), queryFn: () => offerApi.get(props.offerId) })
  /** Eingaben; `null`, solange nichts geändert ist (dann gilt der gelesene Stand). */
  const [draft, setDraft] = useState<OfferAgents | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  // Wechsel der Offerte (der Rahmen hat vorher nachgefragt): Die Eingaben gehörten zur bisherigen.
  const [draftOfferId, setDraftOfferId] = useState(props.offerId)
  if (draftOfferId !== props.offerId) {
    setDraftOfferId(props.offerId)
    setDraft(null)
    setError(null)
  }
  const current = draft ?? offer?.agents ?? null
  const isDirty = draft !== null && offer !== undefined && JSON.stringify(draft) !== JSON.stringify(offer.agents)
  useOfferPartUnsaved(props, 'agents', isDirty)

  const save = useMutation({
    mutationFn: (data: OfferAgents) => offerApi.updateAgents(props.offerId, props.headerVersion, data),
    onSuccess: (saved: Offer) => {
      queryClient.setQueryData(offerQueryKey(saved.id), saved)
      setDraft(null)
      setError(null)
      props.onHeaderVersionChanged(saved.version)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const disabled = props.readOnly || save.isPending || current === null
  const set = (values: Partial<OfferAgents>) => setDraft((existing) => ({ ...(existing ?? offer?.agents ?? emptyAgents), ...values }))

  return (
    <Section
      title="Adressen"
      addon={
        !props.readOnly && (
          <div className="flex gap-2">
            <Button size="sm" disabled={!isDirty || save.isPending} onClick={() => setDraft(null)}>
              Verwerfen
            </Button>
            <Button size="sm" variant="primary" icon="save" disabled={!isDirty || save.isPending} onClick={() => current !== null && save.mutate(current)}>
              {save.isPending ? 'Speichert …' : 'Speichern'}
            </Button>
          </div>
        )
      }
    >
      {error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{error.message}</p>
          {error.isConflict && (
            <BannerAction
              onClick={() => {
                setDraft(null)
                setError(null)
                void queryClient.invalidateQueries({ queryKey: offerQueryKey(props.offerId) })
              }}
            >
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}
      <div className="flex flex-col gap-3">
        {agents.map((agent) => (
          <OfferAddressBox
            key={agent.key}
            id={`offer-agent-${agent.key}`}
            title={agent.title}
            role="Agent"
            addressId={current?.[agent.address] ?? null}
            contactId={current?.[agent.contact] ?? null}
            disabled={disabled}
            onPick={(address) => set({ [agent.address]: address.id, [agent.contact]: null })}
            onClear={() => set({ [agent.address]: null, [agent.contact]: null })}
            onContactChange={(contactId) => set({ [agent.contact]: contactId })}
          />
        ))}
      </div>
    </Section>
  )
}

const emptyAgents: OfferAgents = {
  bookingAgentAddressId: null,
  bookingAgentContactId: null,
  originAgentAddressId: null,
  originAgentContactId: null,
  destinationAgentAddressId: null,
  destinationAgentContactId: null,
}
