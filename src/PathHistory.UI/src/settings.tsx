import { Activity, Database, Download, Keyboard, Monitor, Shield, SlidersHorizontal, Trash2, Upload } from "lucide-react"
import { useState } from "react"
import type { ReactNode } from "react"
import { bridge, errorMessage } from "./bridge"
import { Button, EmptyState, ErrorText, Heading, shortDate } from "./components"
import type { Commands, Settings } from "./contracts"
import { useRequest } from "./hooks"

function Group({ title, icon, children }: { title: string; icon: ReactNode; children: ReactNode }) {
  return <section className="surface settings-group"><h2>{icon} {title}</h2><div>{children}</div></section>
}

function Field({ title, description, children }: { title: string; description?: string; children: ReactNode }) {
  return <label className="field"><span><strong>{title}</strong>{description && <small>{description}</small>}</span>{children}</label>
}

export function SettingsPage({ settings, notify }: { settings: Settings; notify: (text: string) => void }) {
  const [draft, setDraft] = useState(settings)
  const [apps, setApps] = useState(settings.excludedApps.join("\n"))
  const [directories, setDirectories] = useState(settings.excludedDirectories.join("\n"))
  const [busy, setBusy] = useState(false)
  const [clearing, setClearing] = useState(false)
  const [error, setError] = useState<string>()
  const put = <K extends keyof Settings>(key: K, value: Settings[K]) => setDraft(previous => ({ ...previous, [key]: value }))
  const toggle = (key: "monitoring" | "privateMode" | "startup" | "closeToTray" | "includeNetwork" | "resolveMappedDrives" | "diagnosticLogging") =>
    <input type="checkbox" role="switch" checked={draft[key]} onChange={event => put(key, event.target.checked)} />
  const run = async (work: () => Promise<unknown>) => {
    setBusy(true); setError(undefined)
    try { const result = await work(); if (typeof result === "string") notify(result) }
    catch (error) { setError(errorMessage(error)) }
    finally { setBusy(false) }
  }
  const split = (text: string) => text.split(/\r?\n/).map(line => line.trim()).filter(Boolean)
  const save = async () => {
    const result = await bridge.invoke("settings", { ...draft, excludedApps: split(apps), excludedDirectories: split(directories) })
    setDraft(result); setApps(result.excludedApps.join("\n")); setDirectories(result.excludedDirectories.join("\n"))
    return "Settings saved."
  }
  const transfer = <K extends "export" | "import">(command: K, payload: Commands[K][0]) => void run(() => bridge.invoke(command, payload))

  return <>
    <Heading title="Settings" description="Control how PathHistory captures and reuses your locations."><Button
      form="preferences" type="submit" variant="primary" disabled={busy}>Save settings</Button></Heading>
    {error && <ErrorText>{error}</ErrorText>}
    <form id="preferences" className="settings-grid" onSubmit={event => { event.preventDefault(); void run(save) }}>
      <Group title="Monitoring" icon={<Activity size={18} />}>
        <Field title="Monitor file dialogs">{toggle("monitoring")}</Field>
        <Field title="Private mode" description="Pause captures and clear in-memory diagnostics.">{toggle("privateMode")}</Field>
        <Field title="Start with Windows">{toggle("startup")}</Field>
        <Field title="Keep running when the window closes">{toggle("closeToTray")}</Field>
        <Field title="Minimum capture confidence"><input type="number" min="0" max="1" step=".05" required value={draft.minimumConfidence}
          onChange={event => put("minimumConfidence", event.target.valueAsNumber)} /></Field>
      </Group>
      <Group title="Launcher and appearance" icon={<Keyboard size={18} />}>
        <Field title="Launcher shortcut" description="Ctrl, Alt or Win, optionally with Shift, and a letter, digit or F1–F11."><input value={draft.shortcut}
          maxLength={32} required spellCheck={false} onChange={event => put("shortcut", event.target.value)} /></Field>
        <Field title="History popup shortcut" description="Recent files and folders, like Win+V. Enter pastes the path. Leave empty to turn it off.">
          <input value={draft.popupShortcut} maxLength={32} spellCheck={false} placeholder="Off"
            onChange={event => put("popupShortcut", event.target.value)} /></Field>
        <Field title="Default Enter action"><select value={draft.launcherAction} onChange={event => put("launcherAction", event.target.value as Settings["launcherAction"])}>
          <option value="contextual">Navigate an open dialog, paste from the popup</option><option value="open">Open location</option><option value="copy">Copy path</option></select></Field>
        <Field title="Theme"><select value={draft.theme} onChange={event => put("theme", event.target.value as Settings["theme"])}>
          <option value="system">Windows setting</option><option value="light">Light</option><option value="dark">Dark</option></select></Field>
        <Field title="Clipboard"><select value={draft.clipboard} onChange={event => put("clipboard", event.target.value as Settings["clipboard"])}>
          <option value="explicit">Copy on request</option><option value="file">Copy confirmed file paths</option>
          <option value="parent">Copy confirmed folders</option><option value="disabled">Disabled</option></select></Field>
      </Group>
      <Group title="History and network" icon={<Database size={18} />}>
        <Field title="Keep history for (days)"><input type="number" min="1" max="3650" required value={draft.retentionDays}
          onChange={event => put("retentionDays", event.target.valueAsNumber)} /></Field>
        <Field title="Maximum usage events"><input type="number" min="10" max="200000" required value={draft.maxEvents}
          onChange={event => put("maxEvents", event.target.valueAsNumber)} /></Field>
        <Field title="Search cache size" description="Maximum rows per snapshot. Set to 0 to disable."><input type="number"
          min="0" max="60000" required value={draft.searchCacheRows} onChange={event => put("searchCacheRows", event.target.valueAsNumber)} /></Field>
        <Field title="Capture network locations">{toggle("includeNetwork")}</Field>
        <Field title="Store mapped drives as UNC paths" description="When the share can be resolved.">{toggle("resolveMappedDrives")}</Field>
      </Group>
      <Group title="Exclusions and diagnostics" icon={<Shield size={18} />}>
        <Field title="Excluded applications" description="One process name or executable path per line."><textarea rows={3}
          value={apps} onChange={event => setApps(event.target.value)} /></Field>
        <Field title="Excluded directories" description="One absolute path per line. Subfolders are included."><textarea rows={3}
          value={directories} onChange={event => setDirectories(event.target.value)} /></Field>
        <Field title="Structured diagnostic logging">{toggle("diagnosticLogging")}</Field>
        <Field title="Diagnostics buffer size"><input type="number" min="25" max="1000" required value={draft.diagnosticLimit}
          onChange={event => put("diagnosticLimit", event.target.valueAsNumber)} /></Field>
      </Group>
      <Group title="Ranking weights" icon={<SlidersHorizontal size={18} />}>
        {Object.entries(draft.ranking).map(([name, value]) => <Field title={name[0]!.toUpperCase() + name.slice(1)} key={name}>
          <input type="number" min="0" max="100" step=".5" required value={value}
            onChange={event => put("ranking", { ...draft.ranking, [name]: event.target.valueAsNumber })} /></Field>)}
      </Group>
      <Group title="Manage data" icon={<Database size={18} />}>
        <div className="data-buttons">
          <Button disabled={busy} onClick={() => transfer("export", { format: "json" })}><Download size={15} /> Export JSON</Button>
          <Button disabled={busy} onClick={() => transfer("export", { format: "csv" })}><Download size={15} /> Export CSV</Button>
          <Button disabled={busy} onClick={() => transfer("import", { format: "json" })}><Upload size={15} /> Import JSON</Button>
          <Button disabled={busy} onClick={() => transfer("export", { format: "backup" })}><Download size={15} /> Back up SQLite</Button>
          <Button disabled={busy} onClick={() => transfer("import", { format: "backup" })}><Upload size={15} /> Import backup</Button>
          <Button disabled={busy} variant="danger" onClick={() => setClearing(true)}><Trash2 size={15} /> Clear history</Button>
        </div>
        {clearing && <div className="confirm-strip" role="alert"><span>Delete all events, favorites and collections?</span>
          <Button disabled={busy} variant="danger" onClick={() => void run(async () => {
            await bridge.invoke("clear", { confirmed: true }); setClearing(false); return "History cleared."
          })}>Delete all</Button><Button onClick={() => setClearing(false)}>Cancel</Button></div>}
      </Group>
    </form>
  </>
}

export function DiagnosticsPage({ refresh, notify }: { refresh: number; notify: (text: string) => void }) {
  const rows = useRequest("diagnostics", {}, refresh)
  const [integrity, setIntegrity] = useState<string>()
  const run = async (work: Promise<string | null | undefined>) => {
    try { const reply = await work; if (reply) notify(reply) }
    catch (error) { notify(errorMessage(error)) }
  }
  return <>
    <Heading title="Diagnostics" description="Inspect dialog detection and capture evidence.">
      <Button onClick={() => void run(bridge.invoke("export", { format: "diagnostics" }))}><Download size={16} /> Export sanitized log</Button>
    </Heading>
    <section className="surface overview-panel diagnostics">
      <div className="section-heading"><h2><Monitor size={18} /> Dialog observations</h2>
        <Button onClick={() => void run(bridge.invoke("integrity", {}).then(value => { setIntegrity(value); return undefined }))}>Check database</Button></div>
      {integrity && <p className="panel-note" role="status">SQLite integrity check: {integrity}</p>}
      {rows.error && <ErrorText>{rows.error}</ErrorText>}
      {rows.data?.length ? <div className="table-scroll"><table>
        <thead><tr><th>Time</th><th>Process</th><th>Dialog</th><th>Outcome</th><th>Confidence</th><th>Adapter</th><th>Duration</th><th>Evidence</th></tr></thead>
        <tbody>{rows.data.map((row, index) => <tr key={row.at + index}>
          <td>{shortDate(row.at)}</td><td>{row.application || "—"} {row.processId || ""}</td><td>{row.dialog || "—"}</td>
          <td>{row.outcome}</td><td>{Math.round(row.confidence * 100)}%</td><td>{row.adapter || "—"}</td><td>{row.durationMs.toFixed(1)} ms</td>
          <td><details><summary>{row.method}</summary><p>{row.properties.join(", ")}</p>{row.error && <p>{row.error}</p>}</details></td>
        </tr>)}</tbody></table></div> : <EmptyState title="No dialog observations" description="Detected dialogs and capture evidence will appear here." icon="app" />}
    </section>
  </>
}
