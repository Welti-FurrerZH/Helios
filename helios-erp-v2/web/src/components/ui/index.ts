// Bausteine der Oberfläche von Helios ERP. Einziger Einstiegspunkt: Masken und Rahmen importieren
// von hier (`…/components/ui`), nie aus den einzelnen Dateien.
// Beschreibung, Beispiele und die Regeln für Masken: docs/gestaltung/gestaltungsgrundlage.md

// Aufbau einer Maske
export { Bar, Card, CardHeader, MainPane, Panel, PaneTitle, ScrollArea, Screen, SidePane, Split } from './Layout'
export type { BarProps, BoxProps, CardHeaderProps, CardProps, PaneProps, PaneTitleProps, PanelProps, SidePaneProps } from './Layout'

// Werkzeugleiste
export { ScreenTitle, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus } from './Toolbar'
export type { ToolbarButtonProps, ToolbarStatusProps } from './Toolbar'

// Meldungen
export { Banner, BannerAction } from './Banner'
export type { BannerProps, BannerTone } from './Banner'

// Formular
export {
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  inputClass,
  Label,
  NumberInput,
  SearchInput,
  Section,
  SectionTitle,
  Select,
  Textarea,
  TextInput,
} from './Form'
export type {
  CheckboxProps,
  FieldHintProps,
  FieldProps,
  FieldsetProps,
  FormGridProps,
  LabelProps,
  SectionProps,
  SectionTitleProps,
  SelectProps,
  TextareaProps,
  TextInputProps,
} from './Form'

// Umschalter (Sprache, Textblock, Sicht) innerhalb einer Maske
export { SegmentedControl } from './Segmented'
export type { SegmentedControlProps, SegmentItem, SegmentMark } from './Segmented'

// Mehrfachauswahl und Trefferliste einer Suche
export { Chip, ResultItem, ResultList, ResultMessage } from './Picker'
export type { ChipProps, ResultItemProps, ResultMessageProps } from './Picker'

// Listen und Tabellen
export { CellButton, ListMessage, RowHeader, Table, TableHead, Td, Th, Tr } from './Table'
export type { CellButtonProps, ListMessageProps, RowHeaderProps, TableHeadProps, TableProps, TdProps, ThProps, TrProps } from './Table'
export { TreeItem } from './TreeItem'
export type { TreeItemProps } from './TreeItem'
export { Pager } from './Pager'
export type { PagerProps } from './Pager'

// Registerkarten innerhalb einer Maske
export { TabBar, TabButton } from './Tabs'
export type { TabBarProps, TabButtonProps } from './Tabs'

// Schaltflächen, Marken, Dialog, Ladezeichen, Sinnbilder
export { Button, LinkButton } from './Button'
export type { ButtonProps, ButtonSize, ButtonVariant, LinkButtonProps } from './Button'
export { Badge } from './Badge'
export type { BadgeProps, BadgeTone } from './Badge'
export { Dialog, DialogActions, DialogTitle } from './Dialog'
export type { DialogProps } from './Dialog'
export { Spinner } from './Spinner'
export type { SpinnerProps } from './Spinner'
export { Icon } from './icons'
export type { IconName } from './icons'

// Kopfleiste (Rahmen, Anmeldung)
export { AppBar, ProductName } from './AppBar'
export type { AppBarProps } from './AppBar'

// Hilfsfunktion zum Zusammenfügen von Klassen
export { cx } from './cx'
