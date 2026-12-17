// Rückmeldung am Gerät (Entwurf «Scanner-App» 8.5): Töne über Web Audio, Vibration über die Geräte-Schnittstelle des
// Browsers – je nur, wenn vorhanden. «Bereits erfasst» meldet sich ohne Fehlerton (WR-S21).

export type FeedbackKind = 'ok' | 'error' | 'notice'

let audio: AudioContext | null = null

function context(): AudioContext | null {
  if (audio) {
    return audio
  }
  if (typeof window === 'undefined' || typeof window.AudioContext !== 'function') {
    return null
  }
  try {
    audio = new window.AudioContext()
  } catch {
    audio = null
  }
  return audio
}

function beep(target: AudioContext, frequency: number, startAt: number, durationMs: number) {
  const oscillator = target.createOscillator()
  const gain = target.createGain()
  oscillator.type = 'square'
  oscillator.frequency.value = frequency
  gain.gain.setValueAtTime(0.08, startAt)
  gain.gain.exponentialRampToValueAtTime(0.0001, startAt + durationMs / 1000)
  oscillator.connect(gain)
  gain.connect(target.destination)
  oscillator.start(startAt)
  oscillator.stop(startAt + durationMs / 1000 + 0.02)
}

/** Ton (und bei Fehlern Vibration) zu einem Scan. Scheitert still, wenn das Gerät es nicht kann. */
export function signal(kind: FeedbackKind): void {
  try {
    const target = context()
    if (target) {
      if (target.state === 'suspended') {
        void target.resume()
      }
      const now = target.currentTime
      if (kind === 'ok') {
        beep(target, 1760, now, 70)
      } else if (kind === 'error') {
        beep(target, 330, now, 170)
        beep(target, 330, now + 0.24, 170)
      } else {
        beep(target, 990, now, 50)
      }
    }
    if (kind === 'error' && typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function') {
      navigator.vibrate([180, 80, 180])
    }
  } catch {
    // Ton und Vibration sind Zugaben; ohne sie geht die Arbeit weiter.
  }
}
