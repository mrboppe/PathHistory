// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react"
import { afterEach, expect, it, vi } from "vitest"
import { bridge } from "./bridge"
import type { Location, Settings, View } from "./contracts"
import { Launcher, stepSelection } from "./launcher"

vi.mock("./bridge", () => ({ bridge: { invoke: vi.fn() }, errorMessage: String }))
const invoke = vi.mocked(bridge.invoke)
const settings = { launcherAction: "contextual", clipboard: "explicit" } as Settings
const view: View = { mode: "launcher", page: null, hasDialog: true, activeApplication: "fixture", activation: 1, popup: false }
const locations: Location[] = ["Project Alpha", "Project Beta"].map((name, index) => ({
  id: index + 1, name, path: "D:\\Engineering\\" + name, parent: "D:\\Engineering", kind: "directory",
  extension: "", application: "fixture", operation: "Open", lastAccess: null, uses: 1, pinned: false, favorite: false,
  availability: "unknown", confidence: .8, network: false
}))

afterEach(() => { cleanup(); invoke.mockReset() })

it("wraps keyboard selection", () => {
  expect(stepSelection(0, -1, 4)).toBe(3)
  expect(stepSelection(3, 1, 4)).toBe(0)
  expect(stepSelection(0, 1, 0)).toBe(0)
})

it("uses keyboard selection and contextual actions", async () => {
  invoke.mockImplementation(async command => command === "query" ? locations : command === "stats" ? { applications: [], locations: 0, files: 0, events: 0, directories: 0 } : "Opened.")
  render(<Launcher view={view} settings={settings} refresh={0} />)
  const input = screen.getByRole("combobox", { name: "Search files and folders" })
  expect(document.activeElement).toBe(input)
  await screen.findByText("Project Beta")
  fireEvent.keyDown(input, { key: "ArrowDown" })
  expect(input.getAttribute("aria-activedescendant")).toBe("launcher-row-2")
  fireEvent.keyDown(input, { key: "Enter" })
  await waitFor(() => expect(invoke).toHaveBeenCalledWith("action", { id: 2, action: "default" }))
})

it("sends search and filter settings and renders an empty state", async () => {
  invoke.mockImplementation(async command => command === "query" ? [] : { applications: [], locations: 0, files: 0, events: 0, directories: 0 })
  render(<Launcher view={view} settings={settings} refresh={0} />)
  fireEvent.change(screen.getByRole("combobox", { name: "Search files and folders" }), { target: { value: "absent" } })
  fireEvent.click(screen.getByRole("button", { name: "Folders" }))
  await screen.findByText("No matching paths")
  expect(invoke).toHaveBeenCalledWith("query", expect.objectContaining({ search: "absent", kind: "directory" }))
})

it("opens the popup with the most recent paths, timestamps and a paste action", async () => {
  const recent = locations.map((row, index) => ({ ...row, lastAccess: new Date(Date.now() - (index + 2) * 60_000).toISOString() }))
  invoke.mockImplementation(async command => command === "query" ? recent : command === "stats" ? { applications: [], locations: 0, files: 0, events: 0, directories: 0 } : "Pasted.")
  render(<Launcher view={{ ...view, hasDialog: false, popup: true, activeApplication: "notepad" }} settings={settings} refresh={0} />)
  await screen.findByText("Project Alpha")
  expect(invoke).toHaveBeenCalledWith("query", expect.objectContaining({ order: "recent" }))
  expect(screen.getAllByText(/min\. ago/)).toHaveLength(2)
  expect(document.querySelector(".launcher-footer")?.textContent).toContain("Paste into notepad")
  fireEvent.keyDown(screen.getByRole("combobox", { name: "Search recent files and folders" }), { key: "Enter" })
  await waitFor(() => expect(invoke).toHaveBeenCalledWith("action", { id: 1, action: "default" }))
})
