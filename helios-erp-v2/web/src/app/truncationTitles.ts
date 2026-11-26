// Gekürzte Texte (Klasse `truncate`, d. h. `text-overflow: ellipsis`) zeigen beim Darüberfahren
// den ganzen Text als Hinweis. Einmal für die ganze Anwendung im Rahmen angemeldet, damit keine
// Maske das selbst tun muss. Ein `title`, den die Maske selbst setzt, bleibt unberührt.

const autoTitle = 'data-auto-title'

function onPointerOver(event: Event) {
  let element = event.target instanceof Element ? event.target : null
  for (let depth = 0; element && depth < 4; depth++, element = element.parentElement) {
    if (!(element instanceof HTMLElement)) continue
    if (element.hasAttribute('title') && !element.hasAttribute(autoTitle)) return
    if (getComputedStyle(element).textOverflow !== 'ellipsis') continue
    const text = element.textContent?.trim() ?? ''
    if (text !== '' && element.scrollWidth > element.clientWidth + 1) {
      element.setAttribute('title', text)
      element.setAttribute(autoTitle, '')
    } else if (element.hasAttribute(autoTitle)) {
      element.removeAttribute('title')
      element.removeAttribute(autoTitle)
    }
    return
  }
}

/** Meldet den Hinweis für gekürzte Texte an; liefert die Abmeldung. */
export function installTruncationTitles(target: Document = document): () => void {
  target.addEventListener('pointerover', onPointerOver, { passive: true })
  return () => target.removeEventListener('pointerover', onPointerOver)
}
