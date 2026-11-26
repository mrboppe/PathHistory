import { Flame, TrendingUp } from "lucide-react"
import { useState } from "react"
import { bridge, errorMessage } from "./bridge"
import { EmptyState, ErrorText, Heading, LocationLabel, TimeStamp } from "./components"
import type { FolderTrend, Horizon, Settings, TrendReport } from "./contracts"
import { useNow, useRequest } from "./hooks"
import { duration } from "./time"

export const horizons: { id: Horizon; label: string; period: string; days: number }[] = [
  { id: "thirtyMinutes", label: "30 min", period: "the last 30 minutes", days: 30 / 1440 },
  { id: "fourHours", label: "4 hours", period: "the last 4 hours", days: 4 / 24 },
  { id: "day", label: "24 hours", period: "the last 24 hours", days: 1 },
  { id: "week", label: "7 days", period: "the last 7 days", days: 7 },
  { id: "month", label: "30 days", period: "the last 30 days", days: 30 },
  { id: "quarter", label: "90 days", period: "the last 90 days", days: 90 },
  { id: "year", label: "12 months", period: "the last 12 months", days: 365 }
]

const uses = (count: number) => count.toLocaleString() + (count === 1 ? " use" : " uses")
const usual = (value: number) => value < 10 ? value.toFixed(1) : Math.round(value).toLocaleString()

/** "New" when the folder was not used in the comparison period, otherwise how many times its usual level. */
export function growth(folder: FolderTrend) {
  if (folder.expected === null) return null
  return folder.expected < 0.05 ? "New" : "↑ " + (folder.uses / folder.expected).toFixed(1) + "×"
}

export function TrendsPage({ refresh, settings, notify }: { refresh: number; settings: Settings; notify: (text: string) => void }) {
  const [horizon, setHorizon] = useState<Horizon>("week")
  const chosen = horizons.find(item => item.id === horizon) ?? horizons[3]!
  // Short windows move while the page is open, so they are recomputed every minute as well as after each capture.
  const minute = Math.floor(useNow(60_000).getTime() / 60_000)
  const report = useRequest("trends", { horizon }, refresh + (chosen.days < 1 ? minute : 0))
  const open = (folder: FolderTrend) => void bridge.invoke("action", { id: folder.id, action: "open" })
    .then(notify).catch(error => notify(errorMessage(error)))

  return <>
    <Heading title="Popular & trending" description="The folders you use most, and the ones you are using more than usual.">
      <div className="segmented" role="radiogroup" aria-label="Time horizon">{horizons.map(item =>
        <button type="button" role="radio" key={item.id} aria-checked={horizon === item.id} onClick={() => setHorizon(item.id)}>{item.label}</button>)}
      </div>
    </Heading>
    {report.error && <ErrorText>{report.error}</ErrorText>}
    <div className="trend-grid">
      <section className="surface overview-panel" aria-label="Popular folders">
        <div className="section-heading"><div><h2><Flame size={18} /> Popular folders</h2>
          <p className="section-note">{report.data ? `${uses(report.data.events)} in ${chosen.period}` : "Most used"}</p></div></div>
        {report.data ? <Popular report={report.data} period={chosen.period} onOpen={open} /> :
          report.loading && <p className="loading">Loading folders…</p>}
      </section>
      <section className="surface overview-panel" aria-label="Trending folders">
        <div className="section-heading"><div><h2><TrendingUp size={18} /> Trending folders</h2>
          <p className="section-note">{report.data?.comparable
            ? `More use in ${chosen.period} than in the ${duration(report.data.baselineDays)} before`
            : "Used more than usual"}</p></div>
          {report.data?.comparable && report.data.trending.length > 0 && <span className="trend-key" aria-hidden="true">
            <i className="key-bar" /> This period <i className="key-tick" /> Usual</span>}</div>
        {report.data ? <Trending report={report.data} chosen={chosen} retention={settings.retentionDays} onOpen={open} /> :
          report.loading && <p className="loading">Comparing periods…</p>}
      </section>
    </div>
  </>
}

function Popular({ report, period, onOpen }: { report: TrendReport; period: string; onOpen: (folder: FolderTrend) => void }) {
  const now = useNow()
  const peak = Math.max(1, ...report.popular.map(folder => folder.uses))
  if (!report.popular.length) return <EmptyState title="No folder activity" description={`Folders you use in ${period} appear here.`} />
  return <ol className="meter-list">{report.popular.map((folder, index) => <li key={folder.id}>
    <span className="rank">{index + 1}</span>
    <div className="meter-cell">
      <button className="text-button" onClick={() => onOpen(folder)}><LocationLabel location={{ ...folder, kind: "directory" }} compact /></button>
      <span className="meter" title={`${uses(folder.uses)} in ${period}`}><span style={{ width: `${(folder.uses / peak) * 100}%` }} /></span>
    </div>
    <span className="figure"><strong>{folder.uses.toLocaleString()}</strong>
      <TimeStamp value={folder.lastAccess} now={now} className="figure-note" /></span>
  </li>)}</ol>
}

function Trending({ report, chosen, retention, onOpen }: {
  report: TrendReport; chosen: (typeof horizons)[number]; retention: number; onOpen: (folder: FolderTrend) => void
}) {
  if (!report.comparable) {
    const needed = chosen.days * 1.5
    const description = retention < needed
      ? `Comparing ${chosen.label} needs about ${duration(needed)} of history, but history is kept for ${retention} days. Choose a shorter horizon or keep history longer in Settings.`
      : report.baselineDays > 0
        ? `PathHistory has ${duration(report.baselineDays)} of history before this period. Trends appear once there is at least ${duration(chosen.days / 2)}.`
        : `Trends compare ${chosen.period} with the time before it. They appear once PathHistory has history from before this period.`
    return <EmptyState icon="clock" title="Not enough history to compare" description={description} />
  }
  if (!report.trending.length) return <EmptyState title="Nothing trending" description={`No folder was used clearly more than usual in ${chosen.period}.`} />
  const scale = Math.max(1, ...report.trending.map(folder => Math.max(folder.uses, folder.expected ?? 0)))
  return <ol className="meter-list trending">{report.trending.map(folder => {
    const expected = folder.expected ?? 0
    const change = growth(folder)
    return <li key={folder.id}>
      <div className="meter-cell">
        <button className="text-button" onClick={() => onOpen(folder)}><LocationLabel location={{ ...folder, kind: "directory" }} compact /></button>
        <span className="meter bullet" title={`${uses(folder.uses)} in ${chosen.period}. Usually ${usual(expected)} per ${chosen.label} (${uses(folder.previous)} in the ${duration(report.baselineDays)} before).`}>
          <span style={{ width: `${(folder.uses / scale) * 100}%` }} />
          {expected >= 0.05 && <i style={{ left: `${(expected / scale) * 100}%` }} />}
        </span>
      </div>
      <span className="figure"><strong>{folder.uses.toLocaleString()}</strong>
        <span className="figure-note">{change === "New" ? "none before" : `usually ${usual(expected)}`}</span></span>
      {change && <span className="growth">{change}</span>}
    </li>
  })}</ol>
}
