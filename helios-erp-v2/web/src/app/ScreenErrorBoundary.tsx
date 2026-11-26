import { Component, type ReactNode } from 'react'
import { Banner, Button } from '../components/ui'

interface ScreenErrorBoundaryProps {
  /** Titel der Maske für die Meldung. */
  title: string
  /** Die Maske ist abgestürzt und wurde abgebaut. */
  onCrash: () => void
  /** Der Benutzer will die Maske neu aufbauen. */
  onReload: () => void
  children: ReactNode
}

interface ScreenErrorBoundaryState {
  failed: boolean
  /** Technischer Fehlertext, für die Meldung an den Support. */
  reason: string
}

/**
 * Fängt Fehler ab, die beim Darstellen einer Maske auftreten. Ohne diese Grenze risse ein Fehler
 * in einer Maske die ganze Anwendung mit – samt den Eingaben in allen anderen Registerkarten.
 * So bleibt er auf die eine Registerkarte beschränkt.
 */
export class ScreenErrorBoundary extends Component<ScreenErrorBoundaryProps, ScreenErrorBoundaryState> {
  state: ScreenErrorBoundaryState = { failed: false, reason: '' }

  static getDerivedStateFromError(error: unknown): ScreenErrorBoundaryState {
    return { failed: true, reason: error instanceof Error ? error.message : String(error) }
  }

  componentDidCatch() {
    this.props.onCrash()
  }

  render() {
    if (!this.state.failed) {
      return this.props.children
    }
    return (
      <div className="h-full overflow-auto bg-canvas px-6 py-6">
        <Banner tone="error" role="alert" card className="max-w-2xl">
          <p className="font-medium">In der Maske «{this.props.title}» ist ein Fehler aufgetreten.</p>
          <p className="mt-1">
            Die Maske wurde angehalten; ihre nicht gespeicherten Eingaben sind verloren. Die anderen Registerkarten sind nicht betroffen.
          </p>
          {this.state.reason !== '' && <p className="mt-1 break-words text-xs">Technische Angabe: {this.state.reason}</p>}
          <div className="mt-3">
            <Button icon="refresh" onClick={this.props.onReload}>
              Maske neu laden
            </Button>
          </div>
        </Banner>
      </div>
    )
  }
}
