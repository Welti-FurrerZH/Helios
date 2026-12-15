import { api } from '../../../lib/api'

/** Handgerät, wie die Maske «Handgeräte» es zeigt. Geheimnis und Einmalcode gehören nie dazu. */
export interface SignInDevice {
  id: string
  name: string
  /** Gerätetyp, z. B. «Zebra TC52». */
  model: string
  /** Geräte-Nr. (Serien- oder Inventarnummer). */
  serialNumber: string
  note: string
  /** Mit einem Einmalcode eingerichtet. */
  isEnrolled: boolean
  /** Zeitpunkt der letzten Einrichtung (ISO 8601) oder `null`. */
  enrolledAt: string | null
  isBlocked: boolean
  /** Letzte Anmeldung am Gerät (ISO 8601) oder `null`. */
  lastSeenAt: string | null
  /** Benutzername der letzten Anmeldung; leer, wenn noch niemand. */
  lastUserName: string
  /** Ende eines offenen Einmalcodes (ISO 8601); `null`, wenn keiner offen ist. */
  enrollmentExpiresAt: string | null
}

export interface SignInDeviceInput {
  name: string
  model: string
  serialNumber: string
  note: string
}

/** Ein neuer Einmalcode; er wird genau einmal gezeigt. */
export interface EnrollmentCode {
  /** Anzeigeform «ABCD-EF23». */
  code: string
  expiresAt: string
}

/** Stand der PIN eines Benutzers; nie die PIN selbst. */
export interface DevicePinStatus {
  hasPin: boolean
  /** Start-PIN: muss bei der ersten Anmeldung am Gerät ersetzt werden. */
  mustChange: boolean
  setAt: string | null
  isStartPinExpired: boolean
  /** Personal-Nr.; ohne sie ist keine Anmeldung am Gerät möglich. */
  personnelNumber: number | null
}

export const devicesQueryKey = ['systemadmin', 'devices'] as const

export const devicePinStatusQueryKey = (userId: string) => ['systemadmin', 'users', 'device-pin', userId] as const

const base = '/system/devices'

export const devicesApi = {
  list: () => api<SignInDevice[]>(base),

  create: (input: SignInDeviceInput) => api<{ id: string }>(base, { method: 'POST', body: input }),

  update: (id: string, input: SignInDeviceInput) => api<void>(`${base}/${id}`, { method: 'PUT', body: input }),

  /** Erzeugt einen Einmalcode (15 Minuten gültig); ein früherer offener Code verfällt. */
  issueEnrollmentCode: (id: string) => api<EnrollmentCode>(`${base}/${id}/enrollment-code`, { method: 'POST' }),

  /** Sperrt das Gerät; die Sitzungen daran enden sofort. */
  block: (id: string) => api<void>(`${base}/${id}/block`, { method: 'POST' }),

  unblock: (id: string) => api<void>(`${base}/${id}/unblock`, { method: 'POST' }),
}

/** PIN eines Benutzers für die Anmeldung an Handgeräten (Maske «Benutzer»). */
export const devicePinApi = {
  status: (userId: string) => api<DevicePinStatus>(`/system/users/${userId}/device-pin`),

  /** Setzt eine Start-PIN; der Benutzer muss sie bei der ersten Anmeldung am Gerät ersetzen. Die PIN geht nur im Körper. */
  set: (userId: string, newPin: string) => api<void>(`/system/users/${userId}/device-pin`, { method: 'PUT', body: { newPin } }),

  clear: (userId: string) => api<void>(`/system/users/${userId}/device-pin`, { method: 'DELETE' }),
}
