import { Activity, AppWindow, CalendarClock, ChartNoAxesColumn, Clock3, FileText, FolderClock, Gauge, History, PanelLeft, Settings2, ShieldCheck, Star, TrendingUp } from "lucide-react"
import { useEffect, useState } from "react"
import { createRoot } from "react-dom/client"
import { bridge, errorMessage } from "./bridge"
import { Button, ErrorText } from "./components"
import type { Initial, Page } from "./contracts"
import { HistoryPage } from "./history"
import { useRequest } from "./hooks"
import { Launcher } from "./launcher"
import { Overview, StatisticsPage } from "./overview"
import { DiagnosticsPage, SettingsPage } from "./settings"
import { TimelinePage } from "./timeline"
import { TrendsPage } from "./trends"
import "./style.css"

const pages = [
  ["overview", "Overview", LayoutIcon], ["locations", "Recent locations", Clock3], ["files", "Recent files", FileText],
  ["timeline", "Timeline", CalendarClock], ["trends", "Popular & trending", TrendingUp],
  ["favorites", "Favorites", Star], ["applications", "Applications", AppWindow], ["statistics", "Statistics", ChartNoAxesColumn],
  ["settings", "Settings", Settings2], ["diagnostics", "Diagnostics", Activity]
] as const

function LayoutIcon({ size }: { size: number }) { return <PanelLeft size={size} /> }

function DesktopApp({ model, refresh }: { model: Initial; refresh: number }) {
  const [page, setPage] = useState<Page>(model.view.page ?? "overview")
  const [appFilter, setAppFilter] = useState<string>()
  const [notice, setNotice] = useState("")
  const stats = useRequest("stats", {}, refresh)
  const collections = useRequest("collections", {}, refresh)
  const status = useRequest("status", {}, refresh).data ?? model

  useEffect(() => { if (model.view.page) setPage(model.view.page) }, [model.view])
  useEffect(() => {
    if (!notice) return
    const timer = window.setTimeout(() => setNotice(""), 4500)
    return () => window.clearTimeout(timer)
  }, [notice])
  const go = (destination: Page) => { setAppFilter(undefined); setPage(destination) }
  const appPage = (application: string) => { setAppFilter(application); setPage("locations") }
  const statusText = model.settings.privateMode ? "Private mode" : status.monitoring ? "Monitoring active" : "Monitoring paused"

  return <div className="desktop-shell">
    <aside className="sidebar">
      <div className="brand"><span className="brand-icon"><FolderClock size={23} /></span><div><strong>PathHistory</strong><span>Windows path history</span></div></div>
      <nav aria-label="PathHistory sections">{pages.map(([id, label, Icon]) =>
        <button className={"nav-item" + (id === "settings" ? " nav-divider" : "")} type="button" key={id}
          aria-current={page === id ? "page" : undefined} onClick={() => go(id)} title={label}><Icon size={18} /><span>{label}</span></button>)}</nav>
      <div className="sidebar-footer">
        <div className="monitor-state"><span className={"status-dot" + (status.monitoring ? " active" : "")} /><strong>{statusText}</strong></div>
        <span><ShieldCheck size={14} /> Stored on this device</span>
      </div>
    </aside>
    <main className="desktop-content" id="main">
      {page === "overview" && <Overview settings={model.settings} status={status} stats={stats.data} refresh={refresh} onPage={go} notify={setNotice} />}
      {(page === "locations" || page === "files" || page === "favorites") && <HistoryPage key={page + (appFilter ?? "")}
        title={page === "locations" ? "Recent locations" : page === "files" ? "Recent files" : "Favorites"}
        filter={page === "locations" ? { kind: "directory", application: appFilter } : page === "files" ? { kind: "file" } : { favorites: true }}
        refresh={refresh} settings={model.settings} stats={stats.data} collections={collections.data ?? []} notify={setNotice} />}
      {page === "timeline" && <TimelinePage refresh={refresh} stats={stats.data} notify={setNotice} />}
      {page === "trends" && <TrendsPage refresh={refresh} settings={model.settings} notify={setNotice} />}
      {(page === "applications" || page === "statistics") && <StatisticsPage title={page === "applications" ? "Applications" : "Statistics"}
        stats={stats.data} onApplication={appPage} />}
      {page === "settings" && <SettingsPage settings={model.settings} notify={setNotice} />}
      {page === "diagnostics" && <DiagnosticsPage refresh={refresh} notify={setNotice} />}
      {notice && <div className="toast" role="status"><span>{notice}</span><Button variant="ghost" onClick={() => setNotice("")} aria-label="Dismiss message">×</Button></div>}
    </main>
  </div>
}

function App() {
  const [model, setModel] = useState<Initial>()
  const [error, setError] = useState<string>()
  const [notice, setNotice] = useState<string>()
  const [refresh, setRefresh] = useState(0)
  useEffect(() => {
    const cleanups = [
      bridge.on("changed", () => setRefresh(value => value + 1)),
      bridge.on("view", view => { setModel(previous => previous && ({ ...previous, view })); setNotice(undefined) }),
      bridge.on("settings", settings => { setModel(previous => previous && ({ ...previous, settings })); setRefresh(value => value + 1) }),
      bridge.on("notice", setNotice)
    ]
    bridge.invoke("ready", {}).then(setModel).catch(error => setError(errorMessage(error)))
    return () => { for (const unsubscribe of cleanups) unsubscribe() }
  }, [])
  useEffect(() => { document.documentElement.dataset.theme = model?.settings.theme ?? "system" }, [model?.settings.theme])
  if (!model) return <main className="boot"><span className="brand-icon"><History size={24} /></span>
    {error ? <ErrorText>{error}</ErrorText> : <span role="status"><Gauge size={16} /> Starting PathHistory…</span>}</main>
  return model.view.mode === "launcher" ? <Launcher key={model.view.activation} view={model.view} settings={model.settings}
    refresh={refresh} notice={notice} /> : <DesktopApp model={model} refresh={refresh} />
}

createRoot(document.getElementById("root")!).render(<App />)
