import type { Commands, Events } from "./contracts"

export interface Transport {
  postMessage(message: object): void
  addEventListener(type: "message", handler: (message: MessageEvent<unknown>) => void): void
}

declare global {
  interface Window { chrome?: { webview?: Transport } }
}

interface Waiter { resolve: (value: unknown) => void; reject: (error: Error) => void; timer: ReturnType<typeof setTimeout> }

export function createBridge(transport?: Transport, timeout = 12_000) {
  const pending = new Map<string, Waiter>()
  const listeners = new Map<keyof Events, Set<(value: never) => void>>()
  let nextId = 0
  transport?.addEventListener("message", ({ data }) => {
    if (typeof data !== "object" || data === null || !("version" in data) || data.version !== 1) return
    if ("event" in data && "value" in data && typeof data.event === "string") {
      listeners.get(data.event as keyof Events)?.forEach(listener => listener(data.value as never))
    } else if ("id" in data && typeof data.id === "string" && "ok" in data && typeof data.ok === "boolean") {
      const request = pending.get(data.id)
      if (!request) return
      clearTimeout(request.timer)
      pending.delete(data.id)
      if (data.ok && "result" in data) request.resolve(data.result)
      else request.reject(new Error("error" in data && typeof data.error === "string" ? data.error : "The request failed."))
    }
  })
  function invoke<K extends keyof Commands>(command: K, payload: Commands[K][0]): Promise<Commands[K][1]> {
    if (!transport) return Promise.reject(new Error("Open PathHistory from the Windows desktop application."))
    const id = "request-" + ++nextId
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        pending.delete(id)
        reject(new Error("PathHistory stopped responding to this request."))
      }, command === "export" || command === "import" ? Math.max(timeout, 300_000) : timeout)
      pending.set(id, { resolve: result => resolve(result as Commands[K][1]), reject, timer })
      try { transport.postMessage({ version: 1, id, command, payload }) }
      catch (error) { clearTimeout(timer); pending.delete(id); reject(error) }
    })
  }
  function on<K extends keyof Events>(event: K, listener: (value: Events[K]) => void) {
    const callbacks = listeners.get(event) ?? new Set<(value: never) => void>()
    listeners.set(event, callbacks)
    callbacks.add(listener)
    return () => { callbacks.delete(listener) }
  }
  return { invoke, on }
}

export const bridge = createBridge(window.chrome?.webview)
export const errorMessage = (error: unknown) => error instanceof Error ? error.message : "The operation failed."
