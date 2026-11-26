// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react"
import { afterEach, expect, it, vi } from "vitest"
import { bridge } from "./bridge"
import type { FolderTrend, Settings, TrendReport } from "./contracts"
import { TrendsPage, growth } from "./trends"

vi.mock("./bridge", () => ({ bridge: { invoke: vi.fn() }, errorMessage: String }))
const invoke = vi.mocked(bridge.invoke)
const settings = { retentionDays: 180 } as Settings
afterEach(() => { cleanup(); invoke.mockReset() })

const folder = (id: number, name: string, uses: number, expected: number | null): FolderTrend => ({
  id, name, path: "\\\\server\\projects\\" + name, uses, previous: Math.round((expected ?? 0) * 3), expected,
  score: expected === null ? 0 : (uses - expected) / Math.sqrt(expected + 1), lastAccess: new Date().toISOString(),
  applications: 1, pinned: false, favorite: false })
const report = (overrides: Partial<TrendReport> = {}): TrendReport => ({
  horizon: "week", from: "", to: "", baselineDays: 21, comparable: true, events: 14,
  popular: [folder(1, "02 BIM", 9, 2), folder(2, "Ritningar", 3, 3)], trending: [folder(1, "02 BIM", 9, 2), folder(3, "Nytt uppdrag", 4, 0)],
  ...overrides })

it("describes growth against the usual level", () => {
  expect(growth(folder(1, "a", 9, 2))).toBe("↑ 4.5×")
  expect(growth(folder(1, "a", 4, 0))).toBe("New")
  expect(growth(folder(1, "a", 4, null))).toBeNull()
})

it("shows popular and trending folders and switches time horizon", async () => {
  invoke.mockResolvedValue(report())
  render(<TrendsPage refresh={0} settings={settings} notify={() => {}} />)
  await screen.findByText("14 uses in the last 7 days")
  expect(screen.getAllByText("02 BIM")).toHaveLength(2)
  expect(screen.getByText("↑ 4.5×")).toBeTruthy()
  expect(screen.getByText("New")).toBeTruthy()
  expect(screen.getByText("More use in the last 7 days than in the 21 days before")).toBeTruthy()
  fireEvent.click(screen.getByRole("radio", { name: "30 days" }))
  await waitFor(() => expect(invoke).toHaveBeenCalledWith("trends", { horizon: "month" }))
  fireEvent.click(screen.getByRole("radio", { name: "30 min" }))
  await waitFor(() => expect(invoke).toHaveBeenCalledWith("trends", { horizon: "thirtyMinutes" }))
  invoke.mockResolvedValue(report({ baselineDays: 1.5 / 24 }))
  fireEvent.click(screen.getByRole("radio", { name: "4 hours" }))
  await waitFor(() => expect(invoke).toHaveBeenCalledWith("trends", { horizon: "fourHours" }))
  await screen.findByText("More use in the last 4 hours than in the 90 minutes before")
})

it("explains when there is not enough history to compare", async () => {
  invoke.mockResolvedValue(report({ comparable: false, baselineDays: 0, trending: [] }))
  render(<TrendsPage refresh={0} settings={settings} notify={() => {}} />)
  await screen.findByText("Not enough history to compare")
  fireEvent.click(screen.getByRole("radio", { name: "12 months" }))
  await screen.findByText(/history is kept for 180 days/)
})
