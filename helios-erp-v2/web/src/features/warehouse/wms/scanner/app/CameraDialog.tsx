import { useEffect, useRef, useState } from 'react'
import { Dialog } from '../../../../../components/ui'
import { cameraFormats, symbologyOfFormat } from './scannerLogic'
import { TouchButton } from './ui'

// Kamera als Ersatz für den Scanner (WR-S16): Barcode-Erkennung des Browsers für QR, DataMatrix, Code 128 und Code 39,
// jeweils mit Symbologie (heute QR/DataMatrix ohne Format, VF-S04). Nur, wenn der Browser sie kennt.

interface DetectedBarcode {
  rawValue: string
  format: string
}

interface BarcodeDetectorInstance {
  detect: (source: HTMLVideoElement) => Promise<DetectedBarcode[]>
}

interface BarcodeDetectorConstructor {
  new (options?: { formats?: string[] }): BarcodeDetectorInstance
}

function detectorClass(): BarcodeDetectorConstructor | null {
  const candidate = (globalThis as { BarcodeDetector?: BarcodeDetectorConstructor }).BarcodeDetector
  return typeof candidate === 'function' ? candidate : null
}

/** Kamera und Barcode-Erkennung sind vorhanden (sonst zeigt das Scanfeld kein Kamera-Symbol). */
export function isCameraAvailable(): boolean {
  return detectorClass() !== null && typeof navigator !== 'undefined' && typeof navigator.mediaDevices?.getUserMedia === 'function'
}

export function CameraDialog({ onDetected, onClose }: { onDetected: (text: string, symbology: string | null) => void; onClose: () => void }) {
  const video = useRef<HTMLVideoElement>(null)
  const [problem, setProblem] = useState<string | null>(null)
  const done = useRef(false)
  const report = useRef(onDetected)

  useEffect(() => {
    report.current = onDetected
  }, [onDetected])

  useEffect(() => {
    const Detector = detectorClass()
    if (!Detector) {
      setProblem('Dieser Browser erkennt keine Strichcodes.')
      return undefined
    }
    let stream: MediaStream | null = null
    let timer: number | undefined
    let stopped = false
    const detector = new Detector({ formats: [...cameraFormats] })

    const look = async () => {
      const element = video.current
      if (stopped || !element) {
        return
      }
      try {
        if (element.readyState >= 2) {
          const found = (await detector.detect(element)).find((barcode) => barcode.rawValue.trim() !== '')
          if (found && !done.current && !stopped) {
            done.current = true
            report.current(found.rawValue, symbologyOfFormat(found.format))
            return
          }
        }
      } catch {
        // Ein einzelnes Bild ohne Ergebnis ist kein Fehler; weiter mit dem nächsten.
      }
      timer = window.setTimeout(() => void look(), 200)
    }

    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: 'environment' }, audio: false })
      .then((media) => {
        if (stopped) {
          media.getTracks().forEach((track) => track.stop())
          return
        }
        stream = media
        const element = video.current
        if (element) {
          element.srcObject = media
          void element.play().catch(() => undefined)
        }
        void look()
      })
      .catch(() => setProblem('Die Kamera ist nicht verfügbar oder nicht freigegeben.'))

    return () => {
      stopped = true
      window.clearTimeout(timer)
      stream?.getTracks().forEach((track) => track.stop())
    }
  }, [])

  return (
    <Dialog title="Kamera" onClose={onClose} size="md">
      <div className="flex flex-col gap-3">
        {problem ? (
          <p role="alert" className="text-base font-medium text-danger-text">
            {problem}
          </p>
        ) : (
          <>
            <video ref={video} muted playsInline className="aspect-[4/3] w-full rounded-control bg-ink object-cover" />
            <p className="text-sm text-ink-muted">Code vor die Kamera halten.</p>
          </>
        )}
        <TouchButton onClick={onClose}>Abbrechen</TouchButton>
      </div>
    </Dialog>
  )
}
