/** Wave 27: simple focus trap for modals */

const FOCUSABLE =
  'a[href],button:not([disabled]),textarea:not([disabled]),input:not([disabled]),select:not([disabled]),[tabindex]:not([tabindex="-1"])'

export function trapFocus(container: HTMLElement) {
  const previously = document.activeElement as HTMLElement | null

  function list() {
    return Array.from(container.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(
      (el) => !el.hasAttribute('disabled') && el.offsetParent !== null,
    )
  }

  const first = list()[0]
  first?.focus()

  function onKey(e: KeyboardEvent) {
    if (e.key !== 'Tab') return
    const els = list()
    if (els.length === 0) return
    const i = els.indexOf(document.activeElement as HTMLElement)
    if (e.shiftKey) {
      if (i <= 0) {
        e.preventDefault()
        els[els.length - 1].focus()
      }
    } else if (i === els.length - 1 || i < 0) {
      e.preventDefault()
      els[0].focus()
    }
  }

  container.addEventListener('keydown', onKey)
  return () => {
    container.removeEventListener('keydown', onKey)
    previously?.focus?.()
  }
}
