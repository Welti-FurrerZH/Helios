import { createElement } from 'react'
import type { TaskActionExtension, TaskTabExtension } from '../extensions'
import { AssignmentPanel } from './AssignmentPanel'
import { TaskScheduleAction } from './TaskScheduleAction'
import { TaskSeriesAction } from './TaskSeriesAction'

// Einträge des Pakets 6 («Ressourcen und Disposition») in die Plätze der Maske «Auftrag»
// (`extensions.ts`, Schlüssel wie `extensionSlots`). Eingetragen bei der Zusammenführung mit
//
//   import { resourceTaskActions, resourceTaskTabs } from './resources/registration'
//   taskTabs.push(...resourceTaskTabs)
//   taskActions.push(...resourceTaskActions)
//
// Die Schlüssel stehen hier als Text: Diese Datei liest aus `extensions.ts` nur Typen, damit beim
// Laden kein Kreis entsteht. Je Etappe ein eigener Schlüssel, damit Meldungen und offene Dialoge
// beim Wechsel der Bestellung nicht stehen bleiben.

/** «Ressource»: Unterreiter von «Allgemein» nach «Fähigkeit/Bewilligung». */
export const resourceTaskTabs: TaskTabExtension[] = [
  { key: 'resources', title: 'Ressource', component: (props) => createElement(AssignmentPanel, { ...props, key: props.taskId }) },
]

/** «Serie» in der Leiste der Bestellungen, «Disponieren» unter den Zeiten der Bestellung. */
export const resourceTaskActions: TaskActionExtension[] = [
  { key: 'series', component: (props) => createElement(TaskSeriesAction, { ...props, key: props.taskId }) },
  { key: 'schedule', component: (props) => createElement(TaskScheduleAction, { ...props, key: props.taskId }) },
]
