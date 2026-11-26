import { Slot } from "@radix-ui/react-slot"
import { clsx } from "clsx"
import { cva } from "class-variance-authority"
import { twMerge } from "tailwind-merge"
import { Clock3, FileText, Folder, FolderOpen, PanelTop, Pin, Search, Star } from "lucide-react"
import type { ComponentProps, ReactNode } from "react"
import type { Location } from "./contracts"
import { exactTime, whenUsed } from "./time"

const buttonVariants = cva("button", {
  variants: { variant: { primary: "button-primary", secondary: "button-secondary", ghost: "button-ghost", danger: "button-danger" } },
  defaultVariants: { variant: "secondary" }
})

type ButtonProps = ComponentProps<"button"> & { variant?: "primary" | "secondary" | "ghost" | "danger"; asChild?: boolean }

// shadcn/ui Button with PathHistory's Windows theme.
export function Button({ asChild = false, className, variant, type = "button", ...rest }: ButtonProps) {
  const Component = asChild ? Slot : "button"
  return <Component {...rest} type={asChild ? undefined : type} data-slot="button"
    className={twMerge(clsx(buttonVariants({ variant }), className))} />
}

export function SearchField({ value, onChange, placeholder = "Search paths or applications", inputRef, ...props }:
  { value: string; onChange: (value: string) => void; placeholder?: string; inputRef?: React.Ref<HTMLInputElement> } &
  Pick<ComponentProps<"input">, "onKeyDown" | "role" | "aria-controls" | "aria-expanded" | "aria-activedescendant">) {
  return <label className="search-field"><Search size={17} /><input {...props} ref={inputRef} value={value}
    aria-label={placeholder} placeholder={placeholder} onChange={event => onChange(event.target.value)} spellCheck={false} /></label>
}

export function LocationIcon({ location }: { location: Pick<Location, "kind"> }) {
  return <span className={"location-icon " + location.kind}>{location.kind === "directory" ? <Folder size={18} /> : <FileText size={17} />}</span>
}

type Labelled = Pick<Location, "kind" | "name" | "path"> & Partial<Pick<Location, "pinned" | "favorite">>

/** The end of a long path, where project folders differ, for example "…\projects\1101907". */
export function tailPath(path: string, max = 44) {
  if (path.length <= max) return path
  const parts = path.split("\\")
  let tail = parts.pop() ?? ""
  while (parts.length && ("…\\" + parts.at(-1) + "\\" + tail).length <= max) tail = parts.pop() + "\\" + tail
  return "…\\" + tail
}

/** Compact labels show the end of the parent folder under the name, for narrow lists. */
export function LocationLabel({ location, compact = false }: { location: Labelled; compact?: boolean }) {
  const separator = location.path.lastIndexOf("\\")
  const parent = separator > 2 ? location.path.slice(0, separator) : location.path
  return <div className="location-label"><LocationIcon location={location} /><div className="location-text">
    <div className="location-name"><span title={location.name}>{location.name}</span>
      {location.pinned && <Pin size={12} aria-label="Pinned" />}{location.favorite && <Star size={12} aria-label="Favorite" />}</div>
    <div className="location-path" title={location.path}>{compact ? tailPath(parent) : location.path}</div>
  </div></div>
}

export function EmptyState({ title = "No locations yet", description = "Open or save a file in a supported Windows dialog to start your history.",
  icon = "folder" }: { title?: string; description?: string; icon?: "folder" | "clock" | "app" }) {
  const Icon = icon === "clock" ? Clock3 : icon === "app" ? PanelTop : FolderOpen
  return <div className="empty"><span className="empty-icon"><Icon size={22} /></span><strong>{title}</strong><p>{description}</p></div>
}

export function ErrorText({ children }: { children: ReactNode }) {
  return <div className="error" role="alert">{children}</div>
}

export function Heading({ title, description, children }: { title: string; description: string; children?: ReactNode }) {
  return <header className="page-heading"><div><h1>{title}</h1><p>{description}</p></div>{children}</header>
}

/** When a location was used: a short form, with the exact date and time on hover. */
export function TimeStamp({ value, now, className }: { value: string | null; now?: Date; className?: string }) {
  return value ? <time className={className} dateTime={value} title={exactTime(value)}>{whenUsed(value, now)}</time>
    : <span className={className}>—</span>
}

export function shortDate(value: string | null) {
  return value ? new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "—"
}
