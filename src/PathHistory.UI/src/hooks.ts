import { useEffect, useState } from "react"
import { bridge, errorMessage } from "./bridge"
import type { Commands } from "./contracts"

export function useRequest<K extends keyof Commands>(command: K, payload: Commands[K][0], refresh = 0, delay = 0) {
  const key = JSON.stringify(payload)
  const identity = command + " " + key
  const [state, setState] = useState<{ identity?: string; data?: Commands[K][1]; error?: string; loading: boolean }>({ loading: true })
  useEffect(() => {
    let active = true
    const timer = window.setTimeout(() => {
      bridge.invoke(command, JSON.parse(key) as Commands[K][0]).then(data => {
        if (active) setState({ identity, data, loading: false })
      }).catch(error => {
        if (active) setState({ identity, error: errorMessage(error), loading: false })
      })
    }, delay)
    return () => { active = false; window.clearTimeout(timer) }
  }, [command, delay, identity, key, refresh])
  return state.identity === identity ? state : { loading: true }
}

/** The current time, refreshed periodically so relative timestamps stay correct. */
export function useNow(interval = 30_000) {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), interval)
    return () => window.clearInterval(timer)
  }, [interval])
  return now
}
