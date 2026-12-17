import type { DeviceEnrollment } from '../scannerApi'

// Angaben des eingerichteten Geräts für die Anmeldeseite (Entwurf «Scanner-App» 5.2: «Firma und Gerätename (aus dem
// Gerät)»). Das Gerätegeheimnis selbst liegt nur im HttpOnly-Cookie des Servers (WR-S04); hier stehen allein Name,
// Firma und Band der Umgebung, damit die Seite sie vor der Anmeldung zeigen kann.

const storageKey = 'helios.scanner.device'

export function readDevice(): DeviceEnrollment | null {
  try {
    const raw = window.localStorage.getItem(storageKey)
    if (!raw) {
      return null
    }
    const value = JSON.parse(raw) as Partial<DeviceEnrollment>
    return typeof value.deviceName === 'string'
      ? { deviceName: value.deviceName, companyName: String(value.companyName ?? ''), environmentLabel: String(value.environmentLabel ?? '') }
      : null
  } catch {
    return null
  }
}

export function storeDevice(device: DeviceEnrollment): void {
  try {
    window.localStorage.setItem(storageKey, JSON.stringify(device))
  } catch {
    // Ohne Speicher zeigt die Anmeldeseite den Gerätenamen erst nach der Anmeldung.
  }
}

export function forgetDevice(): void {
  try {
    window.localStorage.removeItem(storageKey)
  } catch {
    // nichts zu tun
  }
}
