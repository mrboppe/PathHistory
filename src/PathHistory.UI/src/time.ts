const dayMs = 86_400_000

function startOfDay(value: Date) { return new Date(value.getFullYear(), value.getMonth(), value.getDate()) }

/** Calendar days between two local dates, so "yesterday" follows midnight rather than 24 hours. */
export function daysBetween(earlier: Date, later: Date) {
  return Math.round((startOfDay(later).getTime() - startOfDay(earlier).getTime()) / dayMs)
}

export function clockTime(value: Date, locale?: string) {
  return new Intl.DateTimeFormat(locale, { hour: "numeric", minute: "2-digit" }).format(value)
}

/** Short form for lists: relative within the hour, then the day and clock time. */
export function whenUsed(value: string | null, now = new Date(), locale?: string) {
  if (!value) return "—"
  const date = new Date(value)
  const minutes = Math.floor((now.getTime() - date.getTime()) / 60_000)
  if (minutes === 0) return "Just now"
  if (minutes > 0 && minutes < 60) return new Intl.RelativeTimeFormat(locale, { style: "short" }).format(-minutes, "minute")
  const days = daysBetween(date, now)
  if (days === 0) return "Today " + clockTime(date, locale)
  if (days === 1) return "Yesterday " + clockTime(date, locale)
  if (days > 1 && days < 7) return new Intl.DateTimeFormat(locale, { weekday: "short" }).format(date) + " " + clockTime(date, locale)
  if (date.getFullYear() === now.getFullYear())
    return new Intl.DateTimeFormat(locale, { day: "numeric", month: "short" }).format(date) + ", " + clockTime(date, locale)
  return new Intl.DateTimeFormat(locale, { dateStyle: "medium" }).format(date)
}

/** Full date and time to the second, for tooltips. */
export function exactTime(value: string, locale?: string) {
  return new Intl.DateTimeFormat(locale, { dateStyle: "full", timeStyle: "medium" }).format(new Date(value))
}

export function dayHeading(value: Date, now = new Date(), locale?: string) {
  const days = daysBetween(value, now)
  if (days === 0) return "Today"
  if (days === 1) return "Yesterday"
  return new Intl.DateTimeFormat(locale, { weekday: "long", day: "numeric", month: "long",
    year: value.getFullYear() === now.getFullYear() ? undefined : "numeric" }).format(value)
}

/** "21 days", hours below a day, and minutes below two hours. */
export function duration(days: number) {
  if (days >= 1) { const rounded = Math.round(days); return rounded + (rounded === 1 ? " day" : " days") }
  if (days * 24 >= 2) return Math.round(days * 24) + " hours"
  const minutes = Math.max(1, Math.round(days * 1440))
  return minutes + (minutes === 1 ? " minute" : " minutes")
}
