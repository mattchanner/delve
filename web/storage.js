// The visitor's edits, kept in localStorage: only files they changed or added, each with a hash
// of the built-in text it was edited from, so an edit made before the game changed that file can
// be marked as being for an older version.

const key = 'delve.mods';

export function hash(text) {
  let h = 5381;
  for (let i = 0; i < text.length; i++) h = ((h << 5) + h + text.charCodeAt(i)) | 0;
  return (h >>> 0).toString(36);
}

/** { path: { source, base } }, base null for a file the visitor added. */
export function loadEdits() {
  try {
    return JSON.parse(localStorage.getItem(key) ?? '{}').files ?? {};
  } catch {
    return {};
  }
}

export function saveEdits(files) {
  try {
    localStorage.setItem(key, JSON.stringify({ files }));
  } catch {
    // Storage full or not allowed: edits last as long as the page.
  }
}
