import { ClipboardPaste, Ellipsis, FolderOpen, Copy, Pin, Star, Trash2, FileUp, FolderInput, File, PanelTop, RefreshCw } from "lucide-react"
import { useId, useRef, useState } from "react"
import { Button } from "./components"
import type { Collection, Location, Action } from "./contracts"

export function LocationMenu({ row, collections = [], currentCollection, clipboard, onAction, onFlag, onDelete, onMembership, dialog = false, pasteTarget }:
  { row: Location; collections?: Collection[]; currentCollection?: number; clipboard: boolean; dialog?: boolean; pasteTarget?: string
    onAction: (action: Action) => void; onFlag: (flag: "pin" | "favorite") => void
    onDelete?: () => void; onMembership?: (collection: number, add: boolean) => void }) {
  const [open, setOpen] = useState(false)
  const menuId = useId()
  const menu = useRef<HTMLDivElement>(null)
  const button = useRef<HTMLButtonElement>(null)
  const run = (callback: () => void) => { menu.current?.hidePopover(); callback(); button.current?.focus() }
  return <div className="row-menu" onKeyDown={event => {
    if (event.key === "Escape" && open) { event.stopPropagation(); menu.current?.hidePopover(); button.current?.focus() }
  }}>
    <button className="button button-ghost icon-button" type="button" ref={button} aria-label={"Actions for " + row.name}
      aria-expanded={open} popoverTarget={menuId}><Ellipsis size={19} /></button>
    <div className="menu-panel" popover="auto" id={menuId} ref={menu}
      onToggle={event => setOpen(event.currentTarget.matches(":popover-open"))}>
      {pasteTarget && <Button variant="ghost" onClick={() => run(() => onAction("paste"))}><ClipboardPaste size={15} />Paste into {pasteTarget}</Button>}
      <Button variant="ghost" onClick={() => run(() => onAction("open"))}><FolderOpen size={15} />{row.kind === "file" ? "Open file" : "Open in Explorer"}</Button>
      {row.kind === "file" && <><Button variant="ghost" onClick={() => run(() => onAction("parent"))}><FolderOpen size={15} />Open containing folder</Button>
        <Button variant="ghost" onClick={() => run(() => onAction("select"))}><File size={15} />Select file in Explorer</Button></>}
      {dialog && <><Button variant="ghost" onClick={() => run(() => onAction("navigate"))}><FolderInput size={15} />Navigate dialog to folder</Button>
        <Button variant="ghost" onClick={() => run(() => onAction("insert"))}><FileUp size={15} />Insert path into filename</Button></>}
      {clipboard && <><Button variant="ghost" onClick={() => run(() => onAction("copy"))}><Copy size={15} />Copy full path</Button>
        {row.kind === "file" && <><Button variant="ghost" onClick={() => run(() => onAction("copyParent"))}><Copy size={15} />Copy parent directory</Button>
          <Button variant="ghost" onClick={() => run(() => onAction("copyName"))}><Copy size={15} />Copy file name</Button></>}</>}
      {!dialog && onDelete && <Button variant="ghost" onClick={() => run(() => onAction("check"))}><RefreshCw size={15} /> Check availability</Button>}
      <hr />
      <Button variant="ghost" onClick={() => run(() => onFlag("pin"))}><Pin size={15} />{row.pinned ? "Unpin" : "Pin location"}</Button>
      <Button variant="ghost" onClick={() => run(() => onFlag("favorite"))}><Star size={15} />{row.favorite ? "Remove from favorites" : "Add to favorites"}</Button>
      {onMembership && collections.map(collection => <Button key={collection.id} variant="ghost" onClick={() =>
        run(() => onMembership(collection.id, collection.id !== currentCollection))}><PanelTop size={15} />
        {collection.id === currentCollection ? "Remove from " : "Add to "}{collection.name}</Button>)}
      {onDelete && <Button variant="ghost" className="danger-text" onClick={() => run(onDelete)}><Trash2 size={15} />Remove from history</Button>}
    </div>
  </div>
}
