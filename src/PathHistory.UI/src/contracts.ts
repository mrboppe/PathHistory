export type Kind = "directory" | "file"
export type Availability = "unknown" | "exists" | "missing"
export type Order = "ranked" | "recent" | "frequency" | "name" | "application" | "operation" | "availability" | "confidence"
export type Theme = "system" | "light" | "dark"
export type Action = "default" | "open" | "parent" | "select" | "copy" | "copyParent" | "copyName" | "navigate" | "insert" | "check" | "paste"
export type Ranking = Record<"recency" | "frequency" | "application" | "favorite" | "pinned" | "search" | "extension" | "project", number>

export interface Settings {
  monitoring: boolean
  privateMode: boolean
  startup: boolean
  closeToTray: boolean
  shortcut: string
  theme: Theme
  retentionDays: number
  maxEvents: number
  clipboard: "explicit" | "file" | "parent" | "disabled"
  launcherAction: "contextual" | "open" | "copy"
  includeNetwork: boolean
  resolveMappedDrives: boolean
  minimumConfidence: number
  diagnosticLogging: boolean
  excludedApps: string[]
  excludedDirectories: string[]
  ranking: Ranking
  diagnosticLimit: number
  searchCacheRows: number
  popupShortcut: string
}

export interface Location {
  id: number
  path: string
  parent: string | null
  name: string
  extension: string
  kind: Kind
  application: string | null
  operation: string
  lastAccess: string | null
  uses: number
  pinned: boolean
  favorite: boolean
  availability: Availability
  confidence: number | null
  network: boolean | null
}

export interface Query {
  search?: string
  kind?: Kind
  application?: string
  operation?: string
  favorites?: boolean
  collection?: number
  order?: Order
  ascending?: boolean
  limit?: number
}

export type Horizon = "thirtyMinutes" | "fourHours" | "day" | "week" | "month" | "quarter" | "year"
export interface TimelineQuery { search?: string; kind?: Kind; application?: string; limit?: number }
export interface UsageEvent {
  id: string; locationId: number; path: string; name: string; kind: Kind; application: string | null
  operation: string; at: string; pinned: boolean; favorite: boolean
}
/** Uses counts folder selections plus files used in the folder. Expected is the usual use per period, or null without enough history. */
export interface FolderTrend {
  id: number; path: string; name: string; uses: number; previous: number; expected: number | null; score: number
  lastAccess: string | null; applications: number; pinned: boolean; favorite: boolean
}
export interface TrendReport {
  horizon: Horizon; from: string; to: string; baselineDays: number; comparable: boolean; events: number
  popular: FolderTrend[]; trending: FolderTrend[]
}

export interface Stats { locations: number; files: number; directories: number; events: number; applications: { name: string; uses: number }[] }
export interface Collection { id: number; name: string }
export interface Diagnostic {
  at: string; application: string; processId: number; dialog: string; outcome: string; method: string
  confidence: number; adapter: string; properties: string[]; durationMs: number; error: string | null
}
export type Page = "overview" | "locations" | "files" | "timeline" | "trends" | "favorites" | "applications" | "statistics" | "settings" | "diagnostics"
export interface View { mode: "main" | "launcher"; page: Page | null; activeApplication: string | null; hasDialog: boolean; activation: number; popup: boolean }
export interface Status { monitoring: boolean; hotkey: boolean; popupHotkey: boolean }
export interface Initial extends Status { settings: Settings; view: View }
export interface Events { view: View; settings: Settings; changed: null; notice: string }
type Empty = Record<string, never>
export interface Commands {
  ready: [Empty, Initial]
  status: [Empty, Status]
  query: [Query, Location[]]
  timeline: [TimelineQuery, UsageEvent[]]
  trends: [{ horizon: Horizon }, TrendReport]
  stats: [Empty, Stats]
  collections: [Empty, Collection[]]
  settings: [Settings, Settings]
  diagnostics: [Empty, Diagnostic[]]
  integrity: [Empty, string]
  pin: [{ id: number; value: boolean }, true]
  favorite: [{ id: number; value: boolean }, true]
  delete: [{ ids: number[] }, true]
  clear: [{ confirmed: boolean }, true]
  createCollection: [{ name: string }, true]
  deleteCollection: [{ id: number }, true]
  membership: [{ collection: number; location: number; add: boolean }, true]
  action: [{ id: number; action: Action }, string]
  closeLauncher: [Empty, true]
  export: [{ format: "json" | "csv" | "backup" | "diagnostics" }, string | null]
  import: [{ format: "json" | "backup" }, string | null]
}
