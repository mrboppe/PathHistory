import { CalendarClock } from "lucide-react"
import { useState } from "react"
import { bridge, errorMessage } from "./bridge"
import { Button, EmptyState, ErrorText, Heading, LocationLabel, SearchField } from "./components"
import type { Kind, Stats, UsageEvent } from "./contracts"
import { useNow, useRequest } from "./hooks"
import { clockTime, dayHeading, exactTime } from "./time"

export function groupByDay(rows: UsageEvent[], now = new Date(), locale?: string) {
  const groups: { label: string; rows: UsageEvent[] }[] = []
  for (const row of rows) {
    const label = dayHeading(new Date(row.at), now, locale)
    const last = groups.at(-1)
    if (last?.label === label) last.rows.push(row)
    else groups.push({ label, rows: [row] })
  }
  return groups
}

const operationLabel = (operation: string) => operation === "Unknown" ? "Dialog" : operation

export function TimelinePage({ refresh, stats, notify }: { refresh: number; stats?: Stats; notify: (text: string) => void }) {
  const [search, setSearch] = useState("")
  const [kind, setKind] = useState<Kind>()
  const [application, setApplication] = useState("")
  const [limit, setLimit] = useState(300)
  const now = useNow()
  const result = useRequest("timeline", { search, kind, application: application || undefined, limit }, refresh, 110)
  const rows = result.data ?? []
  const open = (row: UsageEvent) => void bridge.invoke("action", { id: row.locationId, action: "open" })
    .then(notify).catch(error => notify(errorMessage(error)))
  const filtered = Boolean(search || kind || application)

  return <>
    <Heading title="Timeline" description="Every file and folder you used, with the date and time." />
    <section className="surface history-surface" aria-label="Usage timeline">
      <div className="history-controls"><SearchField value={search} onChange={setSearch} />
        <div className="filter-row">
          {([[undefined, "All"], ["directory", "Folders"], ["file", "Files"]] as const).map(([value, label]) =>
            <button type="button" key={label} className="filter-chip" aria-pressed={kind === value} onClick={() => setKind(value)}>{label}</button>)}
          <select aria-label="Filter timeline by application" value={application} onChange={event => setApplication(event.target.value)}>
            <option value="">All applications</option>{stats?.applications.map(app => <option key={app.name}>{app.name}</option>)}
          </select>
        </div>
      </div>
      {result.error && <ErrorText>{result.error}</ErrorText>}
      {!rows.length ? result.loading ? <p className="loading">Loading timeline…</p> :
        <EmptyState icon="clock" title={filtered ? "No matching uses" : "No uses yet"}
          description={filtered ? "Try a different search or clear a filter." : "Files and folders appear here with the time you used them."} /> :
        groupByDay(rows, now).map(group => <section className="timeline-day" key={group.label} aria-label={group.label}>
          <h2><CalendarClock size={15} />{group.label}<span>{group.rows.length} {group.rows.length === 1 ? "use" : "uses"}</span></h2>
          <ol className="timeline-list">{group.rows.map(row => <li key={row.id}>
            <time className="timeline-time" dateTime={row.at} title={exactTime(row.at)}>{clockTime(new Date(row.at))}</time>
            <button className="text-button" onClick={() => open(row)}><LocationLabel location={row} /></button>
            <span className="row-application">{row.application ?? "—"}</span>
            <span className="timeline-operation">{operationLabel(row.operation)}</span>
          </li>)}</ol>
        </section>)}
      {rows.length === limit && limit < 2000 && <div className="load-more">
        <Button onClick={() => setLimit(Math.min(limit + 300, 2000))}>Show earlier uses</Button></div>}
    </section>
  </>
}
