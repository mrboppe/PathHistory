import { Activity, AppWindow, ArrowRight, Clock3, FileText, Folder, FolderClock, PanelTop, Star } from "lucide-react"
import type { ReactNode } from "react"
import { bridge, errorMessage } from "./bridge"
import { Button, EmptyState, ErrorText, Heading, LocationLabel, TimeStamp } from "./components"
import type { Location, Page, Settings, Stats, Status } from "./contracts"
import { useNow, useRequest } from "./hooks"

function Keys({ gesture, children }: { gesture: string; children: ReactNode }) {
  return <div className="shortcut-item"><div className="shortcut" aria-label={gesture}>{gesture.split("+").map(key => <kbd key={key}>{key}</kbd>)}</div><span>{children}</span></div>
}

export function Overview({ settings, status, stats, refresh, onPage, notify }: {
  settings: Settings; status: Status; stats?: Stats; refresh: number; onPage: (page: Page) => void; notify: (text: string) => void
}) {
  const recent = useRequest("query", { order: "recent", limit: 5 }, refresh)
  const frequent = useRequest("query", { kind: "directory", order: "frequency", limit: 4 }, refresh)
  const favorite = useRequest("query", { favorites: true, limit: 4 }, refresh)
  const now = useNow()
  const open = (row: Location) => void bridge.invoke("action", { id: row.id, action: "open" }).catch(error => notify(errorMessage(error)))
  const metrics = [[Folder, "Locations", stats?.locations], [FileText, "Files", stats?.files],
    [Star, "Favorites", favorite.data?.length === 4 ? "4+" : favorite.data?.length], [AppWindow, "Applications", stats?.applications.length]] as const

  return <>
    <Heading title="Overview" description="Return to the files and folders you use across Windows." />
    <section className="launcher-card" aria-label="Quick launcher">
      <div className="launcher-art" aria-hidden="true"><span /><span /><span /><FolderClock size={70} strokeWidth={1.1} /></div>
      <div className="launcher-card-content"><div className="launcher-eyebrow"><Activity size={15} /> Quick launcher</div>
        <h2>Jump to a recent path</h2><p>Search history from any application, jump to a recent folder in a file dialog, or paste a recent path like Win+V.</p>
        <div className="shortcut-list"><Keys gesture={settings.shortcut}>Search all history</Keys>
          {settings.popupShortcut && <Keys gesture={settings.popupShortcut}>Recent paths, paste with Enter</Keys>}</div>
        {!status.hotkey && <p className="shortcut-unavailable">Windows could not register the launcher shortcut.</p>}
        {settings.popupShortcut && !status.popupHotkey && <p className="shortcut-unavailable">Windows could not register the history popup shortcut.</p>}
      </div>
    </section>
    <div className="metric-grid">{metrics.map(([Icon, label, value]) => <div className="surface metric" key={label}>
      <span className="metric-icon"><Icon size={17} /></span><div><strong>{typeof value === "number" ? value.toLocaleString() : value ?? "—"}</strong><span>{label}</span></div>
    </div>)}</div>
    <div className="overview-grid">
      <section className="surface overview-panel">
        <div className="section-heading"><h2><Clock3 size={18} /> Recent activity</h2>
          <Button variant="ghost" onClick={() => onPage("locations")}>View locations <ArrowRight size={14} /></Button></div>
        {recent.error && <ErrorText>{recent.error}</ErrorText>}
        {recent.data?.length ? <ul className="overview-list">{recent.data.map(row => <li key={row.id}>
          <button className="text-button" onClick={() => open(row)}><LocationLabel location={row} /></button>
          <TimeStamp value={row.lastAccess} now={now} /></li>)}</ul> :
          recent.loading ? <p className="loading">Loading history…</p> : <EmptyState icon="clock" />}
      </section>
      <div className="overview-stack">
        <section className="surface overview-panel">
          <div className="section-heading"><h2><Folder size={18} /> Frequent folders</h2>
            <Button variant="ghost" onClick={() => onPage("trends")}>Popular & trending <ArrowRight size={14} /></Button></div>
          {frequent.data?.length ? <ul className="overview-list">{frequent.data.map(row => <li key={row.id}>
            <button className="text-button" onClick={() => open(row)}><LocationLabel location={row} /></button><span>{row.uses} uses</span></li>)}</ul>
            : <EmptyState title="No frequent folders" description="Folders appear here as you reuse them." />}
        </section>
        <section className="surface overview-panel">
          <div className="section-heading"><h2><Star size={18} /> Favorites</h2>
            <Button variant="ghost" onClick={() => onPage("favorites")} aria-label="View favorites"><ArrowRight size={16} /></Button></div>
          {favorite.data?.length ? <ul className="overview-list">{favorite.data.map(row => <li key={row.id}>
            <button className="text-button" onClick={() => open(row)}><LocationLabel location={row} /></button></li>)}</ul>
            : <EmptyState title="No favorites yet" description="Add a favorite from a location’s actions." />}
        </section>
      </div>
    </div>
    <section className="surface overview-panel applications-preview">
      <div className="section-heading"><h2><PanelTop size={18} /> Active applications</h2>
        <Button variant="ghost" onClick={() => onPage("applications")}>View applications <ArrowRight size={14} /></Button></div>
      {stats?.applications.length ? <div className="app-chips">{stats.applications.slice(0, 7).map(application => <span key={application.name}>{application.name}</span>)}</div> :
        <p className="panel-note">Applications appear after their first captured selection.</p>}
    </section>
  </>
}

export function StatisticsPage({ title, stats, onApplication }: { title: "Applications" | "Statistics"; stats?: Stats; onApplication: (app: string) => void }) {
  const peak = stats?.applications[0]?.uses ?? 1
  return <>
    <Heading title={title} description={title === "Applications" ? "Browse captured activity by application." : "See how your local path history is used."} />
    {title === "Statistics" && <div className="metric-grid">{[
      ["Captured events", stats?.events], ["Locations", stats?.locations], ["Directories", stats?.directories], ["Files", stats?.files]
    ].map(([label, value]) => <div key={label} className="surface metric"><div><strong>{value?.toLocaleString() ?? "—"}</strong><span>{label}</span></div></div>)}</div>}
    <section className="surface overview-panel"><div className="section-heading"><h2><Activity size={18} /> Captures by application</h2></div>
      {stats?.applications.length ? <ul className="app-list">{stats.applications.map(app => <li key={app.name}>
        <Button variant="ghost" onClick={() => onApplication(app.name)}><AppWindow size={17} />{app.name}</Button>
        <progress value={app.uses} max={peak} aria-label={app.name + " relative captures"} /><span>{app.uses} {app.uses === 1 ? "event" : "events"}</span>
      </li>)}</ul> : <EmptyState icon="app" title="No application activity" description="Captured selections are grouped by their owning application." />}
    </section>
  </>
}
