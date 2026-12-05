/**
 * Grid selection with the usual desktop rules:
 * click = only this one; Ctrl/Cmd-click = toggle this one; Shift-click = range from the anchor.
 */
export interface SelectionState {
  selected: Set<string>
  anchor: string | null
}

export interface ClickModifiers {
  shift?: boolean
  toggle?: boolean
}

export function applyClick(order: readonly string[], state: SelectionState, id: string, mods: ClickModifiers): SelectionState {
  if (mods.shift && state.anchor && order.includes(state.anchor)) {
    const a = order.indexOf(state.anchor)
    const b = order.indexOf(id)
    const [from, to] = a <= b ? [a, b] : [b, a]
    const range = order.slice(from, to + 1)
    const selected = mods.toggle ? new Set([...state.selected, ...range]) : new Set(range)
    return { selected, anchor: state.anchor }
  }

  if (mods.toggle) {
    const selected = new Set(state.selected)
    if (selected.has(id)) selected.delete(id)
    else selected.add(id)
    return { selected, anchor: id }
  }

  if (state.selected.size === 1 && state.selected.has(id)) {
    return { selected: new Set(), anchor: null }
  }

  return { selected: new Set([id]), anchor: id }
}

/** Drops ids that are no longer shown (e.g. after hiding them). */
export function prune(order: readonly string[], state: SelectionState): SelectionState {
  const visible = new Set(order)
  const selected = new Set([...state.selected].filter((id) => visible.has(id)))
  return { selected, anchor: state.anchor && visible.has(state.anchor) ? state.anchor : null }
}
