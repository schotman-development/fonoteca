import type { BreadcrumbItem } from '@fonoteca/ui-next'

import type { FileEntryKind, FileRecord, FolderPage } from '../../api/files.ts'

const BYTES_PER_KB = 1000
const BYTES_PER_MB = 1_000_000
const BYTES_PER_GB = 1_000_000_000

/** "68.1 MB", "289 KB": what a file manager shows, in the units a disk is sold in. */
export function sizeText(bytes: number | null): string {
  if (bytes === null) return ''
  if (bytes >= BYTES_PER_GB) return `${(bytes / BYTES_PER_GB).toFixed(1)} GB`
  if (bytes >= BYTES_PER_MB) return `${(bytes / BYTES_PER_MB).toFixed(1)} MB`
  if (bytes >= BYTES_PER_KB) return `${Math.round(bytes / BYTES_PER_KB)} KB`
  return `${bytes} B`
}

/** "15 Oct 2026". */
export function modifiedText(modified: string | null): string {
  if (modified === null) return ''
  return new Date(modified).toLocaleDateString('en-GB', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  })
}

const KIND_NAMES: Record<FileEntryKind, string> = {
  Folder: 'Folder',
  Audio: 'Recording',
  Booklet: 'Booklet',
  Cover: 'Cover',
  Image: 'Image',
  Other: 'File',
}

export const kindName = (kind: FileEntryKind): string => KIND_NAMES[kind]

const HERTZ_PER_KHZ = 1000

/** "FLAC 16/44.1 · 34.4 MB": the format, what it carries, and how big. */
export function qualityLine(file: FileRecord): string {
  const rate = file.samplingRate === null ? null : file.samplingRate / HERTZ_PER_KHZ
  const resolution = [file.bitDepth, rate].filter((part) => part !== null).join('/')
  return `${[file.format.toUpperCase(), resolution].filter((part) => part !== '').join(' ')} · ${sizeText(file.size)}`
}

/** The page's trail: the folders above the open one, then the open one, which the title names again. */
export function trailOf(page: FolderPage): readonly BreadcrumbItem[] {
  const files = { label: 'Files', href: '/files' }
  if (page.id === null) return [{ label: 'Fonoteca', href: '/' }, { label: files.label }]
  return [
    { label: 'Fonoteca', href: '/' },
    files,
    ...page.crumbs.map((crumb) => ({ label: crumb.name, href: folderHref(crumb.id) })),
    { label: page.name },
  ]
}

export const folderHref = (id: string): string => `/files/${encodeURIComponent(id)}`

/** Where to go after the open folder is gone: the folder above it, else the roots. */
export function parentHref(page: FolderPage): string {
  const parent = page.crumbs.at(-1)
  return parent === undefined ? '/files' : folderHref(parent.id)
}

/** "25 items", "1 item". */
export const itemCount = (count: number): string => `${count} ${count === 1 ? 'item' : 'items'}`
