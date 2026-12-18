// The editor's help: a second .NET runtime running Delve.Web's HelpExports, so typing stays
// quick while the game worker runs a turn. Requests are { id, op, ... } with op one of
// builtInFiles, setFiles, setFile, check, complete, hover, signature, format.

import { dotnet } from './_framework/dotnet.js?v=dev';

let exports = null;
const waiting = [];

self.onmessage = ({ data }) => (exports ? answer(data) : waiting.push(data));

function answer(request) {
  let result = null;
  try {
    const json = call(request);
    result = json === undefined ? null : JSON.parse(json);
  } catch {
    // Help that fails has nothing to show; the game is unaffected.
  }
  self.postMessage({ type: 'reply', id: request.id, result });
}

function call({ op, files, path, source, line, column }) {
  switch (op) {
    case 'builtInFiles': return exports.BuiltInFiles();
    case 'setFiles': exports.SetFiles(JSON.stringify(files)); return undefined;
    case 'setFile': exports.SetFile(path, source); return undefined;
    case 'check': return exports.Check(path, source);
    case 'complete': return exports.Complete(path, source, line, column);
    case 'hover': return exports.Hover(path, source, line, column);
    case 'signature': return exports.Signature(path, source, line, column);
    case 'format': return exports.Format(source);
    default: throw new Error(`There's no operation '${op}'.`);
  }
}

try {
  const { getAssemblyExports, getConfig } = await dotnet.create();
  const assembly = await getAssemblyExports(getConfig().mainAssemblyName);
  exports = assembly.Delve.Web.HelpExports;
  self.postMessage({ type: 'ready' });
  for (const request of waiting.splice(0)) answer(request);
} catch (error) {
  self.postMessage({ type: 'failed', message: error?.message ?? String(error) });
}
