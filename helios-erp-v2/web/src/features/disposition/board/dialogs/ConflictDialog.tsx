import { Button, Dialog, DialogActions } from '../../../../components/ui'

// Konfliktwarnung mit Bestätigung (Entwurf Disposition R-22, R-24; Reg. C-055): Absenz, Doppelbelegung
// oder Agentur-Ressource ausserhalb ihres Zeitraums verhindern das Speichern nicht, verlangen aber je
// Speichern eine Bestätigung («Trotzdem zuteilen»).

export interface ConflictDialogItem {
  taskId: string
  /** Bezeichnung der Etappe. */
  label: string
  /** Konflikte als Texte («Ressource: Grund»). */
  conflicts: string[]
}

export interface ConflictDialogProps {
  items: readonly ConflictDialogItem[]
  busy: boolean
  onCancel: () => void
  /** Speichert die genannten Etappen trotz der Konflikte. */
  onAccept: () => void
}

export function ConflictDialog({ items, busy, onCancel, onAccept }: ConflictDialogProps) {
  const count = items.reduce((sum, item) => sum + Math.max(1, item.conflicts.length), 0)
  return (
    <Dialog title="Konflikte bei der Zuteilung" size="md" dismissible={!busy} onClose={onCancel}>
      <p className="text-sm text-ink-muted">
        {count === 1 ? 'Eine Zuteilung überschneidet' : 'Mehrere Zuteilungen überschneiden'} sich mit einem Ausfall oder einem anderen Einsatz. Diese Bestellungen sind noch
        nicht gespeichert.
      </p>
      <div className="max-h-80 overflow-auto rounded-card border border-warning-line bg-warning-soft px-3 py-2 text-warning-text">
        {items.map((item) => (
          <section key={item.taskId} className="py-1">
            <h3 className="truncate text-sm font-semibold">{item.label}</h3>
            {item.conflicts.length > 0 ? (
              <ul className="mt-0.5 list-inside list-disc text-xs">
                {item.conflicts.map((text, index) => (
                  <li key={`${index}-${text}`}>{text}</li>
                ))}
              </ul>
            ) : (
              <p className="text-xs">Der Server meldet Konflikte ohne nähere Angabe.</p>
            )}
          </section>
        ))}
      </div>
      <DialogActions>
        <Button onClick={onCancel} disabled={busy} autoFocus>
          Abbrechen
        </Button>
        <Button variant="primary" onClick={onAccept} disabled={busy}>
          {busy ? 'Speichert …' : 'Trotzdem zuteilen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
