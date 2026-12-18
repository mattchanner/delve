// The page: the game on the left, the mod files on the right. Two .NET workers do the work: the
// game worker runs the game and the mods (game-worker.js), the help worker answers the editor
// (help-worker.js). A file whose check comes back clean is sent to the game, which runs it
// between turns; a file with errors stays as the visitor left it and the old version stays live.

// Every script the page loads carries ?v=dev, which the Pages build replaces with the commit, so a
// browser never pairs a cached script with a newer runtime.
import { WorkerClient } from './worker-client.js?v=dev';
import { createEditor } from './editor.js?v=dev';
import { createRenderer } from './renderer.js?v=dev';
import { hash, loadEdits, saveEdits } from './storage.js?v=dev';

const $ = id => document.getElementById(id);
const status = $('status');
const canvas = $('map');
const renderer = createRenderer(canvas);

const game = new WorkerClient('game-worker.js?v=dev');
const help = new WorkerClient('help-worker.js?v=dev');

// The game must answer a command within this long, or it is taken to be stuck and restarted.
const stuckAfter = 5000;

let builtIns = {};          // path -> the game's own text
let files = {};             // path -> the text in use (built-in or edited)
let edits = loadEdits();    // path -> { source, base, live } for files the visitor changed or added
let checks = {};            // path -> 'errors' when its last check had errors
let problems = [];          // the game's mod problems, from the last frame
let seed = Number(new URLSearchParams(location.search).get('seed')) || randomSeed();
let over = false;
// path -> the text the game has: the last version of each file that checked clean. A restart or
// a reload starts the game with these, not with drafts, so a half-typed edit never loses content.
let sent = {};

function randomSeed() {
  return Math.floor(Math.random() * 1_000_000) + 1;
}

function setStatus(text, state = 'ready') {
  status.textContent = text;
  status.dataset.state = state;
}

// ---- Asking the game, with a watchdog ---------------------------------------------------------

let busy = Promise.resolve();

/** Asks the game worker, one request at a time; a request that takes too long restarts it. */
function askGame(op, request) {
  const run = busy.then(() => withWatchdog(op, request));
  busy = run.catch(() => {});
  return run;
}

async function withWatchdog(op, request) {
  let timer;
  const stuck = new Promise((_, reject) => {
    timer = setTimeout(() => reject(new Error('stuck')), op === 'start' ? 60000 : stuckAfter);
  });
  try {
    return await Promise.race([game.ask(op, request), stuck]);
  } catch (error) {
    if (error.message !== 'stuck') throw error;
    await recover();
    throw error;
  } finally {
    clearTimeout(timer);
  }
}

/** Restarts a stuck game with the live files; if that sticks too, with the game's own files. */
async function recover() {
  game.restart();
  setStatus('The game stopped responding and was restarted.', 'failed');
  try {
    show(await withTimeout(game.ask('start', { seed, files: sent }), 60000));
    addLog('The game stopped responding and was restarted.');
  } catch {
    game.restart();
    sent = { ...builtIns };
    show(await game.ask('start', { seed, files: sent }));
    const message = 'The game got stuck starting with your edits, so it was started without them.';
    setStatus(message, 'failed');
    addLog(message);
  }
}

function withTimeout(promise, ms) {
  let timer;
  const late = new Promise((_, reject) => { timer = setTimeout(() => reject(new Error('stuck')), ms); });
  return Promise.race([promise, late]).finally(() => clearTimeout(timer));
}

// ---- Drawing ----------------------------------------------------------------------------------

function show(frame) {
  if (!frame || frame.error) {
    if (frame?.error) setStatus(frame.error, 'failed');
    return;
  }
  renderer.draw(frame);
  problems = frame.problems;
  over = frame.over;
  const s = frame.status;
  const carried = s.inventory.length ? s.inventory.map((name, i) => `${i + 1} ${name}`).join(', ') : 'nothing';
  $('stats').textContent = `Floor ${s.level}   HP ${s.hp}/${s.maxHp}   Turn ${s.turn}   Carrying: ${carried}`;
  const log = $('log');
  log.replaceChildren(...frame.log.map(line => {
    const item = document.createElement('li');
    item.textContent = line;
    if (/^[\w/]+\.smolt line \d+:/.test(line)) item.className = 'problem';
    return item;
  }));
  if (frame.over) {
    const item = document.createElement('li');
    item.textContent = frame.won ? 'You won! Press Enter for a new run.' : `${frame.cause ?? 'You died.'} Press Enter for a new run.`;
    log.append(item);
  }
  $('seed').textContent = `Seed ${s.seed}`;
  showFiles();
}

function addLog(line) {
  const item = document.createElement('li');
  item.textContent = line;
  $('log').append(item);
}

// ---- Files ------------------------------------------------------------------------------------

function stateOf(path) {
  if (checks[path] === 'errors') return 'errors';
  if (path in files && sent[path] !== undefined && files[path] !== sent[path] && path !== editor.path) return 'errors';
  if (problems.some(p => p.file === path && p.isRuntime)) return 'failed';
  if (problems.some(p => p.file === path)) return 'errors';
  return 'live';
}

function isOld(path) {
  const edit = edits[path];
  return edit && edit.base !== null && builtIns[path] !== undefined && hash(builtIns[path]) !== edit.base;
}

function showFiles() {
  const nav = $('files');
  const groups = new Map();
  for (const path of Object.keys(files).sort()) {
    const slash = path.lastIndexOf('/');
    const folder = slash < 0 ? '' : path.slice(0, slash + 1);
    if (!groups.has(folder)) groups.set(folder, []);
    groups.get(folder).push(path);
  }
  const order = ['lib/', 'monsters/', 'items/', 'levels/', 'hooks/'];
  const folders = [...groups.keys()].sort((a, b) => (order.indexOf(a) + 99) % 99 - (order.indexOf(b) + 99) % 99);
  nav.replaceChildren(...folders.map(folder => {
    const group = document.createElement('span');
    group.className = 'group';
    const label = document.createElement('span');
    label.className = 'folder';
    label.textContent = folder;
    group.append(label);
    for (const path of groups.get(folder)) {
      const button = document.createElement('button');
      button.type = 'button';
      button.textContent = path.slice(folder.length).replace(/\.smolt$/, '');
      button.title = path;
      button.dataset.state = stateOf(path);
      button.dataset.edited = String(path in edits);
      if (path === editor.path) button.setAttribute('aria-current', 'true');
      button.onclick = () => openFile(path);
      group.append(button);
    }
    return group;
  }), addButton());
  showFileState();
}

function addButton() {
  const button = document.createElement('button');
  button.type = 'button';
  button.textContent = '+';
  button.title = 'New file';
  button.onclick = newFile;
  return button;
}

function showFileState() {
  const path = editor.path;
  const element = $('file-state');
  if (!path) return;
  const state = stateOf(path);
  const words = { live: 'Live', errors: 'Has errors: the last good version is running', failed: 'Failed while running' };
  element.textContent = `${path}: ${words[state]}${isOld(path) ? ' (edited for an older version of the game)' : ''}`;
  element.dataset.state = state;
  showProblems(path);
}

// The open file's errors from running it, with the script's calls, each line a link to its place.
// They are marked in the editor too while its text is the version that ran.
function showProblems(path) {
  const list = $('file-problems');
  const found = problems.filter(p => p.file === path && p.isRuntime);
  list.hidden = found.length === 0;
  list.replaceChildren(...found.flatMap(problem => [
    link(`line ${problem.line}: ${problem.message}`, problem.line, problem.column, 'message'),
    ...problem.stack.map(frame => {
      const at = /^in .* \((.+) line (\d+)\)$/.exec(frame);
      return at && at[1] === path ? link(frame, Number(at[2]), 1, 'frame') : text(frame, 'frame');
    }),
  ]));
  if (sent[path] === files[path]) {
    editor.mark(found.map(p => ({ line: p.line, column: p.column, length: 1, severity: 'error', message: p.message })), files[path]);
  }
}

function link(words, line, column, className) {
  const item = text('', className);
  const button = document.createElement('button');
  button.type = 'button';
  button.textContent = words;
  button.onclick = () => editor.goTo(line, column);
  item.append(button);
  return item;
}

function text(words, className) {
  const item = document.createElement('li');
  item.className = className;
  item.textContent = words;
  return item;
}

function openFile(path) {
  editor.open(path, files[path]);
  showFiles();
}

const templates = {
  'monsters/': name => `// A new monster.
import "lib/ai" as ai

fun act(me: Monster, world: World) {
    if (world.canSee(me, world.player.pos)) ai.chase(me, world.player, world)
    else ai.wander(me, world)
}

monster("${name}", { glyph: "${name[0]}", colour: "pink", hp: 5, attack: 2, act: act })
`,
  'items/': name => `// A new item.
item("${name}", {
    name: "${name}",
    glyph: "&",
    colour: "pink",
    onUse: (item, user, world) => {
        world.message("Nothing happens.")
        return true
    },
})
`,
  'hooks/': () => `// Runs when something happens: kill, enterLevel, turn, pickUp or death.
on("turn", (number, world) => {
})
`,
};

function newFile() {
  const name = prompt('New file, such as monsters/bat.smolt or hooks/rules.smolt:');
  if (!name) return;
  const path = name.endsWith('.smolt') ? name : `${name}.smolt`;
  if (!/^[a-z]+\/[A-Za-z0-9_-]+\.smolt$/.test(path)) {
    alert('Give a folder and a name, such as monsters/bat.smolt.');
    return;
  }
  if (!(path in files)) {
    const folder = path.slice(0, path.indexOf('/') + 1);
    const base = path.slice(folder.length, -'.smolt'.length);
    files[path] = (templates[folder] ?? (() => ''))(base);
    edits[path] = { source: files[path], base: null, live: undefined };
    saveEdits(edits);
  }
  openFile(path);
}

async function resetFile(path) {
  if (!(path in edits)) return;
  delete edits[path];
  saveEdits(edits);
  editor.forget(path);
  if (builtIns[path] === undefined) {
    // A file the visitor added: empty it, so what it registered goes, then let it go.
    delete files[path];
    sent[path] = '';
    show((await askGame('update', { path, source: '' })).frame);
    openFile('monsters/goblin.smolt');
    return;
  }
  files[path] = builtIns[path];
  if (editor.path === path) editor.open(path, files[path]);
  help.ask('setFile', { path, source: files[path] });
  sent[path] = files[path];
  show((await askGame('update', { path, source: files[path] })).frame);
}

// ---- The editor -------------------------------------------------------------------------------

const editor = createEditor($('editor'), {
  ask: (op, request) => help.ask(op, { path: editor.path, ...request }),
  onEdit(source) {
    const path = editor.path;
    files[path] = source;
    edits[path] = {
      source,
      base: edits[path]?.base ?? (builtIns[path] !== undefined ? hash(builtIns[path]) : null),
      live: edits[path]?.live ?? sent[path],
    };
    if (builtIns[path] === source) delete edits[path];
    saveEdits(edits);
    help.ask('setFile', { path, source });
  },
  async onChecked(source, found) {
    const path = editor.path;
    if (found.some(p => p.severity === 'error')) {
      checks[path] = 'errors';
      showFiles();
      return;
    }
    delete checks[path];
    if (sent[path] === source) return showFiles();
    sent[path] = source;
    if (edits[path]) {
      edits[path].live = source;
      saveEdits(edits);
    }
    try {
      const result = await askGame('update', { path, source });
      show(result.frame);
    } catch {
      // Restarted: show() already ran with the new game.
    }
  },
});

$('format').onclick = async () => {
  const result = await help.ask('format', { source: editor.text });
  if (result && result.source !== editor.text) editor.setText(result.source);
};
$('reset-file').onclick = () => {
  if (confirm(`Put ${editor.path} back as the game has it?`)) resetFile(editor.path);
};
$('reset-all').onclick = async () => {
  if (!confirm('Put every file back as the game has it, removing files you added?')) return;
  for (const path of Object.keys(edits)) await resetFile(path);
};
for (const link of document.querySelectorAll('[data-open]')) {
  link.onclick = event => {
    event.preventDefault();
    openFile(link.dataset.open);
    editor.view.focus();
  };
}

// ---- Keys -------------------------------------------------------------------------------------

const moves = {
  ArrowUp: 'n', ArrowDown: 's', ArrowLeft: 'w', ArrowRight: 'e',
  k: 'n', j: 's', h: 'w', l: 'e', y: 'nw', u: 'ne', b: 'sw', n: 'se',
  Numpad8: 'n', Numpad2: 's', Numpad4: 'w', Numpad6: 'e',
  Numpad7: 'nw', Numpad9: 'ne', Numpad1: 'sw', Numpad3: 'se', Numpad5: 'wait',
  '.': 'wait', g: 'pickup', '>': 'descend',
};

canvas.addEventListener('keydown', async event => {
  if (event.ctrlKey || event.altKey || event.metaKey) return;
  if (over && event.key === 'Enter') {
    event.preventDefault();
    newRun();
    return;
  }
  const name = event.code.startsWith('Numpad') && moves[event.code] ? moves[event.code]
    : moves[event.key] ?? (/^[1-9]$/.test(event.key) ? `use${event.key}` : null);
  if (!name) return;
  event.preventDefault();
  try {
    show(await askGame('command', { name }));
  } catch {
    // Restarted.
  }
});

async function newRun() {
  seed = randomSeed();
  show(await askGame('newGame', { seed }));
  canvas.focus();
}
$('new-run').onclick = newRun;

// ---- The console ------------------------------------------------------------------------------

const history = [];
let historyAt = 0;
const input = $('console-input');

input.addEventListener('keydown', async event => {
  if (event.key === 'ArrowUp' && historyAt > 0) {
    input.value = history[--historyAt];
    event.preventDefault();
  } else if (event.key === 'ArrowDown' && historyAt < history.length) {
    input.value = history[++historyAt] ?? '';
    event.preventDefault();
  } else if (event.key === 'Enter' && input.value.trim()) {
    const entry = input.value;
    history.push(entry);
    historyAt = history.length;
    input.value = '';
    const output = $('console-output');
    const line = document.createElement('div');
    line.className = 'entry';
    line.textContent = `> ${entry}`;
    output.append(line);
    try {
      const result = await askGame('console', { entry });
      if (result.output) {
        const text = document.createElement('div');
        text.textContent = result.output.trimEnd();
        if (/\[line \d+\]/.test(result.output)) text.className = 'error';
        output.append(text);
      }
      show(result.frame);
    } catch {
      // Restarted.
    }
    output.scrollTop = output.scrollHeight;
  }
});

// ---- Starting ---------------------------------------------------------------------------------

async function start() {
  try {
    await Promise.all([game.ready, help.ready]);
  } catch (error) {
    setStatus(`.NET didn't start: ${error.message}`, 'failed');
    return;
  }
  builtIns = await help.ask('builtInFiles');
  files = { ...builtIns };
  sent = { ...builtIns };
  for (const [path, edit] of Object.entries(edits)) {
    files[path] = edit.source;
    if (edit.live !== undefined) sent[path] = edit.live;
  }
  await help.ask('setFiles', { files });
  setStatus('Loading the mods...');
  show(await askGame('start', { seed, files: sent }));
  openFile('monsters/goblin.smolt');
  setStatus('Ready');
  canvas.focus();
}

// For trying things from the browser console (and the page test).
window.delve = { editor, askGame, files: () => files };

start();
