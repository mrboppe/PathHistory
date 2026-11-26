// @vitest-environment jsdom
import { expect, it } from "vitest"
import { dayHeading, duration, whenUsed } from "./time"
import { groupByDay } from "./timeline"
import type { UsageEvent } from "./contracts"

const now = new Date(2026, 10, 26, 16, 30)
const at = (...parts: [number, number, number, number, number]) => new Date(...parts).toISOString()

it("formats when a path was used relative to now", () => {
  expect(whenUsed(null, now)).toBe("—")
  expect(whenUsed(now.toISOString(), now, "en-US")).toBe("Just now")
  expect(whenUsed(at(2026, 10, 26, 16, 18), now, "en-US")).toBe("12 min. ago")
  expect(whenUsed(at(2026, 10, 26, 9, 5), now, "en-US")).toBe("Today 9:05 AM")
  expect(whenUsed(at(2026, 10, 25, 23, 50), now, "en-US")).toBe("Yesterday 11:50 PM")
  expect(whenUsed(at(2026, 10, 23, 14, 0), now, "en-US")).toBe("Mon 2:00 PM")
  expect(whenUsed(at(2026, 2, 4, 8, 15), now, "en-US")).toBe("Mar 4, 8:15 AM")
  expect(whenUsed(at(2025, 11, 31, 8, 15), now, "en-US")).toBe("Dec 31, 2025")
})

it("names days and durations", () => {
  expect(dayHeading(new Date(2026, 10, 26, 0, 1), now, "en-US")).toBe("Today")
  expect(dayHeading(new Date(2026, 10, 25, 23, 59), now, "en-US")).toBe("Yesterday")
  expect(dayHeading(new Date(2026, 10, 3), now, "en-US")).toBe("Tuesday, November 3")
  expect(dayHeading(new Date(2025, 10, 3), now, "en-US")).toBe("Monday, November 3, 2025")
  expect(duration(21)).toBe("21 days")
  expect(duration(1)).toBe("1 day")
  expect(duration(0.5)).toBe("12 hours")
  expect(duration(90 / 1440)).toBe("90 minutes")
  expect(duration(45 / 1440)).toBe("45 minutes")
})

it("groups timeline events by calendar day in order", () => {
  const event = (id: string, time: string): UsageEvent => ({ id, locationId: 1, path: "C:\\a", name: "a", kind: "file",
    application: null, operation: "Open", at: time, pinned: false, favorite: false })
  const groups = groupByDay([event("1", at(2026, 10, 26, 15, 0)), event("2", at(2026, 10, 26, 8, 0)),
    event("3", at(2026, 10, 25, 22, 0)), event("4", at(2026, 10, 20, 9, 0))], now, "en-US")
  expect(groups.map(group => [group.label, group.rows.map(row => row.id)])).toEqual([
    ["Today", ["1", "2"]], ["Yesterday", ["3"]], ["Friday, November 20", ["4"]]])
})
