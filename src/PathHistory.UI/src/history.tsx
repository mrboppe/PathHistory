import { ArrowDown, ArrowUp, LayoutList, Plus, Table2, Trash2 } from "lucide-react"
import { useState } from "react"
import { bridge, errorMessage } from "./bridge"
import { Button, EmptyState, ErrorText, Heading, LocationLabel, SearchField, TimeStamp } from "./components"
import type { Collection, Stats, Location, Order, Query, Settings, Action } from "./contracts"
import { useNow, useRequest } from "./hooks"
import { LocationMenu } from "./location-menu"

const columns: [Order, string][] = [["name", "Location"], ["application", "Application"], ["operation", "Operation"],
  ["recent", "Last accessed"], ["frequency", "Uses"], ["availability", "Availability"], ["confidence", "Confidence"]]

export function HistoryPage({ title, filter, refresh, settings, stats, collections, notify }:
  { title: string; filter: Query; refresh: number; settings: Settings; stats?: Stats; collections: Collection[]; notify: (text: string) => void }) {
  const [search, setSearch] = useState("")
  const [application, setApplication] = useState(filter.application ?? "")
  const [operation, setOperation] = useState("")
  const [collection, setCollection] = useState<number>()
  const [newCollection, setNewCollection] = useState("")
  const [editingCollection, setEditingCollection] = useState(false)
  const [order, setOrder] = useState<Order>("recent")
  const [ascending, setAscending] = useState(false)
  const [layout, setLayout] = useState<"list" | "table">("list")
  const [selected, setSelected] = useState<Set<number>>(new Set())
  const [deleteCollection, setDeleteCollection] = useState(false)
  const [deleting, setDeleting] = useState<number[]>([])
  const [localRefresh, setLocalRefresh] = useState(0)
  const [limit, setLimit] = useState(200)
  const now = useNow()
  const result = useRequest("query", { ...filter, search, application: application || undefined, operation: operation || undefined,
    collection, order, ascending, limit }, refresh + localRefresh, 110)
  const rows = result.data ?? []
  const chosen = rows.filter(row => selected.has(row.id))
  const run = async (work: Promise<unknown>) => {
    try { const reply = await work; if (typeof reply === "string") notify(reply); setLocalRefresh(value => value + 1) }
    catch (error) { notify(errorMessage(error)) }
  }
  const action = (row: Location, action: Action) => void run(bridge.invoke("action", { id: row.id, action }))
  const checkbox = (row: Location) => <input type="checkbox" checked={selected.has(row.id)} aria-label={"Select " + row.name} onChange={() =>
    setSelected(previous => { const next = new Set(previous); if (next.has(row.id)) next.delete(row.id); else next.add(row.id); return next })} />
  const menu = (row: Location) => <LocationMenu row={row} collections={collections} clipboard={settings.clipboard !== "disabled"}
    currentCollection={collection} onAction={choice => action(row, choice)} onDelete={() => setDeleting([row.id])}
    onFlag={flag => void run(bridge.invoke(flag, { id: row.id, value: !(flag === "pin" ? row.pinned : row.favorite) }))}
    onMembership={(id, add) => void run(bridge.invoke("membership", { collection: id, location: row.id, add }))} />

  return <>
    <Heading title={title} description={filter.favorites ? "Keep important project paths within reach." : "Find and reuse locations from your Windows file dialogs."} />
    <section className="surface history-surface" aria-label={title}>
      <div className="history-controls"><SearchField value={search} onChange={setSearch} />
        <div className="filter-row">
          <select aria-label="Filter by application" value={application} onChange={event => setApplication(event.target.value)}>
            <option value="">All applications</option>{stats?.applications.map(app => <option key={app.name}>{app.name}</option>)}
          </select>
          <select aria-label="Filter by operation" value={operation} onChange={event => setOperation(event.target.value)}>
            <option value="">All operations</option>{["Open", "Save", "Folder", "Import", "Export"].map(value => <option key={value}>{value}</option>)}
          </select>
          <select aria-label="Filter by collection" value={collection ?? ""} onChange={event => setCollection(Number(event.target.value) || undefined)}>
            <option value="">All collections</option>{collections.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </select>
          <Button variant="ghost" className="icon-button" title="New collection" aria-label="New collection" onClick={() => setEditingCollection(!editingCollection)}><Plus size={17} /></Button>
          <div className="view-controls" aria-label="View layout">
            <Button variant="ghost" className="icon-button" aria-label="List layout" aria-pressed={layout === "list"} onClick={() => setLayout("list")}><LayoutList size={17} /></Button>
            <Button variant="ghost" className="icon-button" aria-label="Table layout" aria-pressed={layout === "table"} onClick={() => setLayout("table")}><Table2 size={17} /></Button>
          </div>
        </div>
        {editingCollection && <form className="inline-form" onSubmit={event => {
          event.preventDefault(); void run(bridge.invoke("createCollection", { name: newCollection })); setNewCollection(""); setEditingCollection(false)
        }}><input aria-label="Collection name" placeholder="Collection name" required maxLength={80} value={newCollection} onChange={event => setNewCollection(event.target.value)} />
          <Button type="submit">Create collection</Button></form>}
        <div className="list-toolbar"><span>{rows.length} {rows.length === 1 ? "location" : "locations"}</span>
          {collection && <Button variant="ghost" onClick={() => setDeleteCollection(true)}>Delete collection</Button>}
          {chosen.length > 0 && <Button variant="ghost" className="danger-text" onClick={() => setDeleting(chosen.map(row => row.id))}><Trash2 size={15} /> Remove {chosen.length}</Button>}
          {layout === "list" && <select aria-label="Sort locations" value={order} onChange={event => setOrder(event.target.value as Order)}>
            {columns.map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select>}
        </div>
      </div>
      {deleteCollection && collection !== undefined && <div className="confirm-strip" role="alert"><span>Delete this collection and keep its locations?</span>
        <Button variant="danger" onClick={() => {
          void run(bridge.invoke("deleteCollection", { id: collection })); setDeleteCollection(false); setCollection(undefined)
        }}>Delete collection</Button><Button onClick={() => setDeleteCollection(false)}>Cancel</Button></div>}
      {deleting.length > 0 && <div className="confirm-strip" role="alert"><span>Remove {deleting.length} {deleting.length === 1 ? "location" : "locations"} from history?</span>
        <Button variant="danger" onClick={() => { void run(bridge.invoke("delete", { ids: deleting })); setDeleting([]); setSelected(new Set()) }}>Remove</Button>
        <Button onClick={() => setDeleting([])}>Cancel</Button></div>}
      {result.error && <ErrorText>{result.error}</ErrorText>}
      {!rows.length ? result.loading ? <p className="loading">Loading history…</p> : <EmptyState title={search || application || operation || collection ? "No matching locations" : undefined}
        description={search || application || operation || collection ? "Try a different search or clear a filter." : undefined} /> :
        layout === "table" ? <div className="table-scroll"><table><thead><tr><th aria-label="Selection" />{columns.map(([field, label]) =>
          <th key={field} aria-sort={order === field ? ascending ? "ascending" : "descending" : "none"}><button onClick={() => {
            setAscending(order === field ? !ascending : field === "name" || field === "application")
            setOrder(field)
          }}>{label}{order === field && (ascending ? <ArrowUp size={12} /> : <ArrowDown size={12} />)}</button></th>)}<th aria-label="Actions" /></tr></thead>
          <tbody>{rows.map(row => <tr key={row.id}><td>{checkbox(row)}</td><td><button className="text-button" onClick={() => action(row, "open")}><LocationLabel location={row} /></button></td>
            <td>{row.application ?? "—"}</td><td>{row.operation || "—"}</td><td><TimeStamp value={row.lastAccess} now={now} /></td>
            <td>{row.uses}</td><td className="capitalize">{row.availability}</td><td>{row.confidence === null ? "—" : Math.round(row.confidence * 100) + "%"}</td>
            <td>{menu(row)}</td></tr>)}</tbody></table></div> :
        <ul className="history-list">{rows.map(row => <li key={row.id}>{checkbox(row)}
          <button className="text-button" onClick={() => action(row, "open")}><LocationLabel location={row} /></button>
          <span className="row-application">{row.application ?? "—"}</span><TimeStamp className="row-date" value={row.lastAccess} now={now} />{menu(row)}</li>)}</ul>}
      {rows.length === limit && limit < 1000 && <div className="load-more"><Button onClick={() => setLimit(Math.min(limit + 200, 1000))}>Show more locations</Button></div>}
    </section>
  </>
}
