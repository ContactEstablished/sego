/**
 * Suggests a library folder inside `parent`, named after the person and journey.
 * Uses the separator style of `parent` (backslash on Windows, slash on macOS).
 */
export function suggestLibraryPath(parent: string, personName: string, journeyName: string): string {
  const sep = parent.includes('\\') ? '\\' : '/'
  const name = [personName, journeyName]
    .map((s) => s.trim())
    .filter(Boolean)
    .join(' - ')
    // Characters not allowed in Windows or macOS file names.
    .replace(/[<>:"/\\|?*\u0000-\u001f]/g, '')
    .replace(/\s+/g, ' ')
    .replace(/[. ]+$/, '')
    .slice(0, 80)
  const trimmedParent = parent.replace(/[\\/]+$/, '')
  return `${trimmedParent}${sep}${name || 'My Journey'}`
}
