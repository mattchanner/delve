// The game: .NET's WebAssembly runtime running Delve.Web's GameExports, in a worker so a mod that
// never ends blocks only this thread and the page can end it. Requests are
// { id, op, ... } with op one of start, newGame, command, update, console; each reply's result is
// GameService's JSON, parsed.

import { dotnet } from './_framework/dotnet.js?v=dev';

let exports = null;
const waiting = [];

self.onmessage = ({ data }) => (exports ? answer(data) : waiting.push(data));

function answer(request) {
  let result;
  try {
    result = JSON.parse(call(request));
  } catch (error) {
    result = { error: `The game failed: ${error?.message ?? error}` };
  }
  self.postMessage({ type: 'reply', id: request.id, result });
}

function call({ op, seed, files, name, path, source, entry }) {
  switch (op) {
    case 'start': return exports.Start(seed, JSON.stringify(files));
    case 'newGame': return exports.NewGame(seed);
    case 'command': return exports.Command(name);
    case 'update': return exports.Update(path, source);
    case 'console': return exports.Console(entry);
    default: throw new Error(`There's no operation '${op}'.`);
  }
}

try {
  const { getAssemblyExports, getConfig } = await dotnet.create();
  const assembly = await getAssemblyExports(getConfig().mainAssemblyName);
  exports = assembly.Delve.Web.GameExports;
  self.postMessage({ type: 'ready' });
  for (const request of waiting.splice(0)) answer(request);
} catch (error) {
  self.postMessage({ type: 'failed', message: error?.message ?? String(error) });
}
