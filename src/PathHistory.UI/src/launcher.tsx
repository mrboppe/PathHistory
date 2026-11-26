import { ArrowDown, ArrowUp, ClipboardPaste, CornerDownLeft, FolderInput, Search } from "lucide-react"
import { useEffect, useRef, useState } from "react"
import { bridge, errorMessage } from "./bridge"
import { Button, EmptyState, ErrorText, LocationLabel, SearchField, TimeStamp } from "./components"
import type { Action, Kind, Location, Settings, View } from "./contracts"
import { useNow, useRequest } from "./hooks"
import { LocationMenu } from "./location-menu"

export function stepSelection(index: number, change: number, count: number) {
  return count ? (index + change + count) % count : 0
}

export function Launcher({ view, settings, refresh, notice }: { view: View; settings: Settings; refresh: number; notice?: string }) {
  const [search, setSearch] = useState("")
  const [kind, setKind] = useState<Kind>()
  const [favorites, setFavorites] = useState(false)
  // The Win+V style popup lists the most recent paths first.
  const [sortMode, setSortMode] = useState<"ranked" | "recent" | "frequency">(view.popup ? "recent" : "ranked")
  const [app, setApp] = useState("")
  const [index, setIndex] = useState(0)
  const [running, setRunning] = useState(false)
  const [message, setMessage] = useState<string>()
  const input = useRef<HTMLInputElement>(null)
  const results = useRequest("query", { search, kind, favorites, application: app || undefined, order: sortMode, limit: 40 }, refresh, 70)
  const stats = useRequest("stats", {}, refresh)
  const rows = results.data ?? []
  const selectedIndex = Math.min(rows.length - 1, index)
  const selected = rows[selectedIndex]
  const now = useNow()
  const pasteTarget = settings.clipboard !== "disabled" && !view.hasDialog && view.activeApplication ? view.activeApplication : undefined
  const actionLabel = settings.launcherAction === "copy" ? "Copy path" : settings.launcherAction === "open" ? "Open location"
    : view.hasDialog ? "Navigate to folder" : view.popup && pasteTarget ? "Paste into " + pasteTarget : "Open location"

  useEffect(() => { input.current?.focus() }, [view.activation])
  useEffect(() => {
    if (selected) document.getElementById("launcher-row-" + selected.id)?.scrollIntoView?.({ block: "nearest" })
  }, [selected])
  const execute = async (row: Location, action: Action = "default") => {
    if (running) return
    setRunning(true); setMessage(undefined)
    try { const result = await bridge.invoke("action", { id: row.id, action }); if (action === "check") setMessage(result) }
    catch (error) { setMessage(errorMessage(error)) }
    finally { setRunning(false) }
  }

  return <main className={"launcher-shell" + (view.popup ? " popup" : "")}>
    <div className="launcher-search">
      <SearchField value={search} inputRef={input} onChange={value => { setSearch(value); setIndex(0) }}
        placeholder={view.popup ? "Search recent files and folders" : "Search files and folders"}
        role="combobox" aria-controls="launcher-results" aria-expanded={rows.length > 0}
        aria-activedescendant={selected ? "launcher-row-" + selected.id : undefined}
        onKeyDown={event => {
          if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            event.preventDefault(); setIndex(stepSelection(Math.max(0, selectedIndex), event.key === "ArrowDown" ? 1 : -1, rows.length))
          } else if (event.key === "Enter" && selected) { event.preventDefault(); void execute(selected) }
          else if (event.key === "Escape") { event.preventDefault(); void bridge.invoke("closeLauncher", {}) }
        }} />
      <Button variant="ghost" className="escape-button" onClick={() => void bridge.invoke("closeLauncher", {})} aria-label="Close quick launcher"><kbd>Esc</kbd></Button>
    </div>
    <div className="launcher-filters">
      {([[undefined, "All"], ["directory", "Folders"], ["file", "Files"]] as const).map(([value, label]) =>
        <button type="button" key={label} className="filter-chip" aria-pressed={kind === value} onClick={() => { setKind(value); setIndex(0) }}>{label}</button>)}
      <button type="button" className="filter-chip" aria-pressed={favorites} onClick={() => { setFavorites(!favorites); setIndex(0) }}>Favorites</button>
      <select aria-label="Sort launcher results" value={sortMode} onChange={event => { setSortMode(event.target.value as typeof sortMode); setIndex(0) }}>
        <option value="ranked">Suggested</option><option value="recent">Recent</option><option value="frequency">Frequent</option></select>
      <select aria-label="Filter launcher by application" value={app} onChange={event => { setApp(event.target.value); setIndex(0) }}>
        <option value="">All apps</option>{stats.data?.applications.map(application => <option key={application.name}>{application.name}</option>)}</select>
    </div>
    {(message || results.error) && <ErrorText>{message ?? results.error}</ErrorText>}
    {notice && <p className="launcher-notice" role="status">{notice}</p>}
    <div className="launcher-results">
      {!rows.length && (results.loading ? <p className="loading">Searching history…</p> :
        <EmptyState title={search || kind || app || favorites ? "No matching paths" : "No paths to reuse yet"}
          description={search || kind || app || favorites ? "Try changing the query or filters." : "Use a supported Open, Save, or Select Folder dialog to build your history."} />)}
      <div id="launcher-results" role="listbox" aria-label="Matching paths">{rows.map((row, i) => <div className="launcher-row" key={row.id}>
        <div role="option" id={"launcher-row-" + row.id} aria-selected={i === selectedIndex} className="launcher-option">
          <button className="text-button" onMouseDown={event => event.preventDefault()} onClick={() => void execute(row)} tabIndex={-1}>
            <LocationLabel location={row} compact={view.popup} /></button>
        </div>
        <TimeStamp className="launcher-time" value={row.lastAccess} now={now} />
        <LocationMenu row={row} clipboard={settings.clipboard !== "disabled"} dialog={view.hasDialog} pasteTarget={pasteTarget}
          onAction={action => void execute(row, action)} onFlag={flag => void bridge.invoke(flag, { id: row.id, value: !(flag === "pin" ? row.pinned : row.favorite) })
            .then(() => setMessage(undefined)).catch(error => setMessage(errorMessage(error)))} />
      </div>)}</div>
    </div>
    <footer className="launcher-footer">
      <span>{view.hasDialog ? <><FolderInput size={15} /> {view.activeApplication ?? "Windows file dialog"}</> : <><Search size={14} /> Local path history</>}</span>
      <span><kbd aria-label="Up arrow"><ArrowUp size={13} /></kbd><kbd aria-label="Down arrow"><ArrowDown size={13} /></kbd> Select</span>
      <span><kbd aria-label="Enter"><CornerDownLeft size={13} /></kbd> {actionLabel.startsWith("Paste") && <ClipboardPaste size={13} />}{actionLabel}</span>
    </footer>
  </main>
}
