// @vitest-environment jsdom
import { describe, expect, it, vi } from "vitest"
import { createBridge } from "./bridge"
import type { Transport } from "./bridge"

function fixture() {
  let receive: ((message: MessageEvent<unknown>) => void) | undefined
  const postMessage = vi.fn<Transport["postMessage"]>()
  const bridge = createBridge({ postMessage, addEventListener: (_, callback) => { receive = callback } }, 10)
  const send = (data: unknown) => receive?.(new MessageEvent("message", { data }))
  return { bridge, postMessage, send }
}

describe("WebView2 bridge", () => {
  it("correlates replies and ignores other protocol versions", async () => {
    const { bridge, postMessage, send } = fixture()
    const result = bridge.invoke("integrity", {})
    expect(postMessage).toHaveBeenCalledWith({ version: 1, id: "request-1", command: "integrity", payload: {} })
    send({ version: 2, id: "request-1", ok: true, result: "ignored" })
    send({ version: 1, id: "request-1", ok: true, result: "ok" })
    await expect(result).resolves.toBe("ok")
  })
  it("reports native errors and timeouts", async () => {
    const { bridge, send } = fixture()
    const request = bridge.invoke("action", { id: 99, action: "copy" })
    send({ version: 1, id: "request-1", ok: false, error: "Location was removed." })
    await expect(request).rejects.toThrow("Location was removed.")
    await expect(bridge.invoke("stats", {})).rejects.toThrow("stopped responding")
  })
  it("subscribes and unsubscribes from host events", () => {
    const { bridge, send } = fixture()
    const listener = vi.fn()
    const remove = bridge.on("notice", listener)
    send({ version: 1, event: "notice", value: "copied" })
    remove()
    send({ version: 1, event: "notice", value: "hidden" })
    expect(listener).toHaveBeenCalledExactlyOnceWith("copied")
  })
})
