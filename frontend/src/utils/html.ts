import DOMPurify from 'dompurify'

export interface SanitizeHtmlOptions {
  /** Převede YouTube odkazy a YouTube ql-video iframe v obsahu na bezpečná vložená iframe videa */
  embedYoutube?: boolean
}

const YOUTUBE_VIDEO_ID_PATTERN = /^[A-Za-z0-9_-]{11}$/
const YOUTUBE_HOSTS = new Set([
  'youtube.com',
  'www.youtube.com',
  'm.youtube.com',
  'music.youtube.com',
  'youtube-nocookie.com',
  'www.youtube-nocookie.com',
])
const YOUTUBE_SHORT_HOSTS = new Set(['youtu.be', 'www.youtu.be'])
const YOUTUBE_HINT_PATTERN = /(?:youtube\.com|youtube-nocookie\.com|youtu\.be)/i
const YOUTUBE_URL_IN_TEXT_REGEX =
  /https?:\/\/(?:(?:www|m|music)\.)?(?:(?:youtube\.com|youtube-nocookie\.com)\/(?:watch\?[^\s<>"']+|(?:embed|shorts|live|v)\/[A-Za-z0-9_-]{11}[^\s<>"']*)|youtu\.be\/[A-Za-z0-9_-]{11}[^\s<>"']*)/gi
const TRAILING_PUNCTUATION_REGEX = /[.,;:!?)\]]+$/
const SKIP_TEXT_PARENTS = new Set(['A', 'CODE', 'PRE', 'SCRIPT', 'STYLE', 'IFRAME'])

let hookRegistered = false

function ensureTargetBlankHook() {
  if (hookRegistered) return
  DOMPurify.addHook('afterSanitizeAttributes', (node) => {
    if (node instanceof Element && node.getAttribute('target') === '_blank') {
      const rel = new Set((node.getAttribute('rel') ?? '').split(/\s+/).filter(Boolean))
      rel.add('noopener')
      rel.add('noreferrer')
      node.setAttribute('rel', Array.from(rel).join(' '))
    }
  })
  hookRegistered = true
}

function parseYoutubeStartSeconds(value: string | null): number | null {
  if (!value) return null
  const trimmed = value.trim()
  if (/^\d+$/.test(trimmed)) {
    const seconds = Number.parseInt(trimmed, 10)
    return seconds > 0 ? seconds : null
  }
  const match = trimmed.match(/^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$/i)
  if (!match || (!match[1] && !match[2] && !match[3])) return null
  const hours = match[1] ? Number.parseInt(match[1], 10) : 0
  const minutes = match[2] ? Number.parseInt(match[2], 10) : 0
  const seconds = match[3] ? Number.parseInt(match[3], 10) : 0
  const total = hours * 3600 + minutes * 60 + seconds
  return total > 0 ? total : null
}

function resolveIframeTitle(rawText: string | null | undefined): string {
  const cleaned = rawText?.trim() ?? ''
  if (
    !cleaned ||
    /^https?:\/\//i.test(cleaned) ||
    /^(?:www\.|m\.|music\.)?(?:youtube\.com|youtu\.be|youtube-nocookie\.com)/i.test(cleaned)
  ) {
    return 'YouTube video'
  }
  return cleaned.slice(0, 200)
}

function createYoutubeEmbedElement(
  doc: Document,
  embedUrl: string,
  tagName: 'div' | 'span',
  title = 'YouTube video',
): HTMLElement {
  const wrapper = doc.createElement(tagName)
  wrapper.className = 'youtube-embed'

  const iframe = doc.createElement('iframe')
  iframe.setAttribute('src', embedUrl)
  iframe.setAttribute('title', title)
  iframe.setAttribute('loading', 'lazy')
  iframe.setAttribute('referrerpolicy', 'strict-origin-when-cross-origin')
  iframe.setAttribute(
    'allow',
    'accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share',
  )
  iframe.setAttribute('allowfullscreen', '')

  wrapper.appendChild(iframe)
  return wrapper
}

function isStandaloneInParagraph(node: Node): HTMLParagraphElement | null {
  const parent = node.parentElement
  if (!parent || parent.tagName !== 'P') return null

  for (const child of Array.from(parent.childNodes)) {
    if (child === node) continue
    if (child.nodeType === Node.TEXT_NODE && (child.textContent ?? '').trim() === '') continue
    if (child.nodeType === Node.ELEMENT_NODE && (child as Element).tagName === 'BR') continue
    return null
  }

  return parent as HTMLParagraphElement
}

function hasSkippedAncestor(node: Node, root: HTMLElement): boolean {
  let current = node.parentElement
  while (current && current !== root) {
    if (SKIP_TEXT_PARENTS.has(current.tagName)) return true
    current = current.parentElement
  }
  return false
}

/**
 * Před sanitizací převede YouTube <iframe src="..."> (např. z Quill ql-video)
 * na běžný <a> odkaz s ověřenou embed URL. Ostatní iframe odstraní DOMPurify.
 */
function replaceYoutubeIframesWithLinks(dirtyHtml: string): string {
  if (!/<iframe\b/i.test(dirtyHtml)) {
    return dirtyHtml
  }

  const doc = new DOMParser().parseFromString(dirtyHtml, 'text/html')
  const iframes = Array.from(doc.body.querySelectorAll('iframe[src]'))
  let changed = false

  for (const iframe of iframes) {
    if (iframe.closest('code, pre')) continue

    const embedUrl = getYoutubeEmbedUrl(iframe.getAttribute('src'))
    if (!embedUrl) continue

    const link = doc.createElement('a')
    link.setAttribute('href', embedUrl)
    link.textContent = resolveIframeTitle(iframe.getAttribute('title'))
    iframe.replaceWith(link)
    changed = true
  }

  return changed ? doc.body.innerHTML : dirtyHtml
}

function convertYoutubeLinksToIframes(sanitizedHtml: string): string {
  if (!YOUTUBE_HINT_PATTERN.test(sanitizedHtml)) {
    return sanitizedHtml
  }

  const doc = new DOMParser().parseFromString(sanitizedHtml, 'text/html')

  // 1. Převod <a> odkazů směřujících na YouTube (včetně převedených ql-video iframe)
  const anchors = Array.from(doc.body.querySelectorAll('a[href]'))
  for (const anchor of anchors) {
    if (anchor.closest('code, pre')) continue

    const embedUrl = getYoutubeEmbedUrl(anchor.getAttribute('href'))
    if (!embedUrl) continue

    const title = resolveIframeTitle(anchor.textContent)
    const standaloneParagraph = isStandaloneInParagraph(anchor)
    if (standaloneParagraph) {
      standaloneParagraph.replaceWith(createYoutubeEmbedElement(doc, embedUrl, 'div', title))
    } else if (anchor.parentElement === doc.body) {
      anchor.replaceWith(createYoutubeEmbedElement(doc, embedUrl, 'div', title))
    } else {
      anchor.replaceWith(createYoutubeEmbedElement(doc, embedUrl, 'span', title))
    }
  }

  // 2. Převod prostých YouTube URL v textových uzlech (např. vložených přímo do editoru)
  const textNodes: Text[] = []
  const walker = doc.createTreeWalker(doc.body, NodeFilter.SHOW_TEXT)
  let currentNode = walker.nextNode()
  while (currentNode) {
    if (
      currentNode.nodeValue &&
      YOUTUBE_HINT_PATTERN.test(currentNode.nodeValue) &&
      !hasSkippedAncestor(currentNode, doc.body)
    ) {
      textNodes.push(currentNode as Text)
    }
    currentNode = walker.nextNode()
  }

  for (const textNode of textNodes) {
    const text = textNode.nodeValue ?? ''
    const parts: Array<{ type: 'text'; value: string } | { type: 'embed'; embedUrl: string }> = []
    let lastIndex = 0
    let embedCount = 0

    for (const match of text.matchAll(YOUTUBE_URL_IN_TEXT_REGEX)) {
      const matchIndex = match.index ?? 0
      const rawMatch = match[0]

      if (matchIndex > 0 && !/[\s([{"']/.test(text[matchIndex - 1]!)) {
        continue
      }

      const cleanedUrl = rawMatch.replace(TRAILING_PUNCTUATION_REGEX, '')
      const trailingPunct = rawMatch.slice(cleanedUrl.length)
      const embedUrl = getYoutubeEmbedUrl(cleanedUrl)
      if (!embedUrl) continue

      if (matchIndex > lastIndex) {
        parts.push({ type: 'text', value: text.slice(lastIndex, matchIndex) })
      }
      parts.push({ type: 'embed', embedUrl })
      embedCount += 1

      if (trailingPunct) {
        parts.push({ type: 'text', value: trailingPunct })
      }
      lastIndex = matchIndex + rawMatch.length
    }

    if (embedCount === 0) continue

    if (lastIndex < text.length) {
      parts.push({ type: 'text', value: text.slice(lastIndex) })
    }

    const hasNonWhitespaceText = parts.some(
      (part) => part.type === 'text' && part.value.trim().length > 0,
    )
    const standaloneParagraph =
      embedCount === 1 && !hasNonWhitespaceText ? isStandaloneInParagraph(textNode) : null

    if (standaloneParagraph) {
      const embedPart = parts.find((part) => part.type === 'embed')!
      standaloneParagraph.replaceWith(createYoutubeEmbedElement(doc, embedPart.embedUrl, 'div'))
      continue
    }

    const fragment = doc.createDocumentFragment()
    for (const part of parts) {
      if (part.type === 'text') {
        fragment.appendChild(doc.createTextNode(part.value))
      } else {
        fragment.appendChild(createYoutubeEmbedElement(doc, part.embedUrl, 'span'))
      }
    }
    textNode.replaceWith(fragment)
  }

  return doc.body.innerHTML
}

/**
 * Bezpečně vyčistí HTML výstup z OpenVue Editoru před vykreslením přes v-html
 */
export function sanitizeHtml(
  dirtyHtml: string | undefined | null,
  options?: SanitizeHtmlOptions,
): string {
  if (!dirtyHtml) return ''
  ensureTargetBlankHook()

  const preparedHtml = options?.embedYoutube ? replaceYoutubeIframesWithLinks(dirtyHtml) : dirtyHtml
  const sanitized = DOMPurify.sanitize(preparedHtml, {
    USE_PROFILES: { html: true },
    ADD_ATTR: ['target', 'rel'],
  })

  return options?.embedYoutube ? convertYoutubeLinksToIframes(sanitized) : sanitized
}

/**
 * Převede běžný YouTube odkaz (watch?v=, youtu.be/, shorts/, live/, embed/) na embed URL pro <iframe>
 */
export function getYoutubeEmbedUrl(url: string | undefined | null): string | null {
  if (!url) return null
  const trimmed = url.trim()
  if (!trimmed) return null

  const normalized = trimmed.startsWith('//')
    ? `https:${trimmed}`
    : /^https?:\/\//i.test(trimmed)
      ? trimmed
      : /^(?:(?:www|m|music)\.)?(?:youtube\.com|youtube-nocookie\.com|youtu\.be)\//i.test(trimmed)
        ? `https://${trimmed}`
        : trimmed

  let parsed: URL
  try {
    parsed = new URL(normalized)
  } catch {
    return null
  }

  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    return null
  }

  const host = parsed.hostname.toLowerCase()
  const segments = parsed.pathname.split('/').filter(Boolean)
  let videoId: string | null = null

  if (YOUTUBE_SHORT_HOSTS.has(host)) {
    videoId = segments[0] ?? null
  } else if (YOUTUBE_HOSTS.has(host)) {
    const first = segments[0]?.toLowerCase()
    if (first === 'watch') {
      videoId = parsed.searchParams.get('v')
    } else if (first === 'embed' || first === 'shorts' || first === 'live' || first === 'v') {
      videoId = segments[1] ?? null
    }
  }

  if (!videoId || !YOUTUBE_VIDEO_ID_PATTERN.test(videoId)) {
    return null
  }

  const startSeconds = parseYoutubeStartSeconds(
    parsed.searchParams.get('start') ?? parsed.searchParams.get('t'),
  )

  return startSeconds
    ? `https://www.youtube.com/embed/${videoId}?start=${startSeconds}`
    : `https://www.youtube.com/embed/${videoId}`
}
