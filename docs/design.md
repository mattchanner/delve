# A moddable roguelike in the browser

Status: designed, not started. The game lives in its own repository; this plan is kept here
beside `host-showcase.md` because what it finds feeds Smolt's next plans.

## Why

`samples/shop` shows Smolt as a business-rules language inside a web service. Nothing yet shows
the other thing an embedded language is for: **mods**, code that players write to change a
program while it runs. A roguelike is the clearest case there is, and it is fun, so people will
actually try it.

The point of the project is one moment: someone opens a web page, a small dungeon game is
already running, an editor beside it holds the game's own Smolt scripts, they change how goblins
behave, and the goblins on screen behave differently on the next turn. No install, no restart,
no lost run. Everything after that (more content, tests, the console) supports that moment.

It is also a second real host for Smolt, written the way an outside .NET developer would write
one, against the published `Smolt` package. Whatever is awkward is a finding for Smolt (see
**Findings**).

## Goals

- Playable in a browser from a static page (GitHub Pages), nothing to install.
- A mod editor beside the game with Smolt's live errors, completion, hover and signature help,
  which know the game's own API (`world.`, `monster.`).
- Edits go live immediately: a script that checks clean replaces the old one between turns, and
  the current run carries on.
- A broken or runaway mod never breaks the game or freezes the tab.
- The game's own content (monsters, items, dungeon generation) is written as mods, so the
  built-in game is the reference for how to mod it.
- The boundary between C# and Smolt is easy to read in the repository: a .NET developer should
  be able to see how to embed Smolt by reading it.

## Non-goals

- Multiplayer, accounts, servers, a mod marketplace.
- Graphics beyond coloured glyphs; sound.
- Touch controls (keyboard only at first).
- Mods that change the engine's core rules: the turn loop, line of sight, movement and
  collision, saving.
- Depth: this is a short game (a few floors, a few minutes a run), not a long roguelike.

## Anti-goals (it fails if...)

- A mod can freeze the tab, crash the game or corrupt a run.
- The C#/Smolt boundary is hidden behind clever plumbing, so the repository teaches nothing
  about embedding.
- Seeing it work needs anything installed or a server running.
- Editing feels laggy: typing must stay responsive while the game runs a turn.

## Constraints

- **Smolt from NuGet** (`Smolt`, 0.17.0), not a project reference. The game is built on 0.17
  as it is: what Smolt lacks is worked around in the game and recorded as a finding, not
  added to Smolt first. Only a gap that blocks the game outright goes to Smolt before it.
- **The browser gives .NET one thread per worker.** Smolt runs in place there
  (`SmoltLang.RunInPlace`), so a script blocks its worker until it ends or a limit stops it.
- **Call depth is capped at 250 in the browser** (`SmoltLang.InPlaceMaxCallDepth`), measured in
  the playground. Mods must not need deep recursion; a recursive dungeon generator would be the
  first to hit it.
- **No JIT in WebAssembly.** Smolt's member invokers (`Runtime/Modules/Invokers.cs`) compile
  expression trees on a member's second use; in the browser these run interpreted. It works,
  but host-member calls are slower than on the desktop, which matters for per-turn cost.
- **Trimming.** The playground roots `Smolt` and `Smolt.Modules` and suppresses trim warnings
  because it never uses reflection over host types. The game does (`AddType`, its objects'
  members), so the game's own assembly must be rooted too, or members scripts call vanish in a
  Release publish.
- **Download size**: .NET's WebAssembly runtime plus Smolt is a few MB. The page shows progress
  while it loads, as the playground does.

## Approaches

**A. The whole game in C#, compiled to WebAssembly, running in a web worker. Chosen.** The engine
and the Smolt interpreter live in one .NET WebAssembly project, as `Smolt.Playground` does; the
page draws what the worker sends and hosts the editor. This is how a .NET developer would embed
Smolt (`AddType`, `Call`, `DescribeHost`), the same engine runs in plain .NET for tests, and it
deploys to GitHub Pages for nothing. The costs are the download and the single thread, which a
second worker for editor help (below) and per-call limits deal with.

**B. Engine in TypeScript, Smolt in WebAssembly only for mods.** Familiar to web developers, but
it doesn't show .NET embedding at all, every script call crosses JavaScript interop, and the
editor's knowledge of the game API would be written by hand. Rejected: it misses half the point.

**C. Game on an ASP.NET Core server, browser over a WebSocket.** Real threads and no download,
but someone pays for and runs a server, edits feel laggy, and it can't be a static page.
Rejected: it works against "open the page and start modding".

## The experience

The page (glyphs drawn on a canvas; editor and console are CodeMirror, as in the playground):

```
+-------------------------------------+---------------------------------------+
|  ######.....#####                   | [goblin.smolt] [rat.smolt] [items] [+]|
|  #....g.....#...#   Floor 2         |                                       |
|  #..@.......+...#   HP 14/20        | // Goblins chase the player and hit.  |
|  #......r...#...#   Dagger, Potion  | monster("goblin", {                   |
|  ########...#####                   |     glyph: "g", colour: "green",      |
|                                     |     hp: 7, attack: 2,                 |
|  The goblin hits you (2).           |     act: (self, world) => {           |
|  You hit the rat (3).               |         ...                           |
|                                     |     }                                 |
|  Try: make goblins flee below half  | })                                    |
|  health. Edit act() on the right.   +---------------------------------------+
|                                     | > world.spawn("goblin", near: player) |
|                                     | > player.hp = 99                      |
+-------------------------------------+---------------------------------------+
```

- **First minutes.** The page opens on a run already under way on floor 1, with `goblin.smolt`
  open and a short "try this" hint under the map. The hint suggests one change with a visible
  effect (goblins flee below half health). Further hints can come later; one is enough to start.
- **Live edits.** As the visitor types, the help worker checks the file (debounced, about
  300 ms, as the Smolt editor does). When it checks clean, the game worker runs the new version
  between turns and the change takes effect on the next turn. A file with errors never goes
  live: the previous version keeps running, and the errors are underlined. A small marker on
  the file's tab says whether what's on screen is live, has errors, or failed at run time.
- **Runtime failures.** A mod's runtime error is shown in the console with its file, line and
  Smolt stack trace; the monster (or item, or hook) whose script failed does nothing that turn,
  and the game goes on. A runaway loop or allocation hits the per-call limit and is reported the
  same way. Showing this is part of the demo.
- **The console** under the editor is a REPL against the live game: `world`, `player` and the
  registration functions are in scope, a bare expression prints its value, and `help(world)`
  works.
- **Keeping work.** Edited files are saved in the browser's `localStorage`; each file has
  "reset to the original", and there is "reset all". Saved files are tagged with the game's
version; after a deploy changes a built-in file, the visitor's copy is kept and still loads,
but its tab is marked "edited for an older version" with a one-click reset (my call). Sharing mods (a URL or a file download) is
  a stretch goal.
- **The run.** A new game starts a fresh run with the current mods. Death shows the cause and
  offers a new run; mods are kept.

## The game

A short, classic roguelike, all my calls, to be tuned by the builder:

- Turn-based on a grid; the player moves with arrow keys, `hjkl`/`yubn` and the numpad, waits
  with `.`, picks up with `g`, uses an item from a short inventory (`i` or number keys), goes
  down with `>`.
- Line of sight and remembered tiles, as is usual.
- Five floors; the goal is an item on the last one. Deterministic from a seed shown on screen,
  so a run can be repeated after changing a mod.
- Bump to attack; simple combat (attack against hp, a little randomness).
- Starting content, all in Smolt: four to six monsters (rat, goblin, archer, slime that splits,
  a ghost that walks through walls, a boss), a handful of items (potion, dagger, scroll of
  teleport, bomb), one dungeon generator (rooms and corridors), and a couple of hooks as
  examples.

## Mods

### Files

The editor shows the game's mod files, grouped by kind:

```
monsters/rat.smolt  monsters/goblin.smolt  ...
items/potion.smolt  ...
levels/generate.smolt
hooks/examples.smolt
lib/ai.smolt         (helpers the others import: chase, flee, wander)
```

Visitors can add files (`[+]`) in any group. Each file is registered with the `SmoltLang` as a
host script (`SmoltLang.AddScript`), so `import "lib/ai.smolt" as ai;` works with the import
policy set to scripts only.

### How a mod defines content

Files register content by calling host functions, rather than the game calling functions by
convention, so one file can define several things and the names never collide:

```js
import "lib/ai.smolt" as ai;

monster("goblin", {
    glyph: "g", colour: "green",
    hp: 7, attack: 2, speed: 1,
    act: (self, world) => {
        if (self.hp < self.maxHp / 2) return ai.flee(self, world.player, world);
        ai.chase(self, world.player, world);
    },
})
```

- `monster(id, definition)`, `item(id, definition)` (`onUse(item, user, world)`,
  `onPickUp`), `generator(definition)` (`generate(level)`), and `on(event, handler)` for hooks
  (`"kill"`, `"enterLevel"`, `"turn"`, `"pickUp"`, `"death"`).
- The definition is a map the host reads into its own records (Smolt's `Interop.Build`).
  Smolt 0.17 ignores keys a record has no place for, so the game checks the map's keys itself
  in C# before building, and a typo (`atack: 2`) is an error at registration naming the key and
  the keys allowed. The editor does not complete these keys at launch: Smolt doesn't complete
  map-literal keys from the host type a function expects. Both go on the **Findings** list as
  the first two entries (strict building in `Interop.Build`; expected-type key completion in
  `LanguageService` and the host description), for a later Smolt release, after which the
  game's own check can go.
- Registrations are kept per file. When a file runs again, everything it registered last time
  is replaced by what it registers now; anything it no longer registers is removed (a monster
  kind removed while some are on the map: those monsters stay but do nothing; my call).

### What a change affects (hot reload)

- **Behaviour** (`act`, `onUse`, hooks): every existing monster and item, from the next turn.
  Monsters look up their kind's definition each turn rather than holding the old function.
- **Stats** (`maxHp`, `attack`, `speed`, `glyph`, `colour`, ...): every existing monster too,
  from the next turn, so an edit is visible at once. Actors refer to their kind's definition
  rather than copying stats; only state that is the actor's own (current `hp`, `pos`, `state`)
  lives on the actor. Current hp is kept and clamped to a lowered `maxHp`. Items on the floor
  and in the inventory follow the same rule. (My call, from the goal that edits show at once.)
- **The generator**: from the next floor down. Rebuilding the floor the player stands on would
  be jarring.
- **Library files** (`lib/`): every file that imports one runs again, in dependency order, so
  importers get the new version (Smolt caches an import per run; re-running the importers is
  what picks the change up).

### What scripts can reach

Kept small and readable, all host types added with `AddType` or objects passed in:

- `world`: `player`, `level` (number), `map` (`tile(x, y)`, `isWalkable`, `isVisible`,
  `width`, `height`), `monsters`, `monstersNear(pos, radius)`, `itemsAt(pos)`,
  `spawn(id, at:/near:)`, `attack(attacker, target, damage?)`, `move(actor, dx, dy)`,
  `moveTowards(actor, pos)`, `message(text)`, `random` (the run's seeded generator), `turn`.
- `Monster`/`Player` (`Actor`): `pos`, `hp`, `maxHp`, `attack`, `kind`, `state` (a map the
  script may keep its own data in, kept with the monster across turns and reloads).
- `Position`, `Direction` (a host enum), `Tile` (a host enum).
- Built-ins: `Builtins.Safe` only. No `File`, `Http`, `Shell` or .NET namespaces.

The exact names are the builder's; the rule is that everything a mod needs is on `world` or the
actor, and nothing gives a script a way out of the game.

## Architecture

### Repository

```
src/Delve.Engine/      plain .NET class library: the game, the host API, the mod runtime.
                       No browser code, so tests and a terminal host use it.
src/Delve.Web/         Microsoft.NET.Sdk.WebAssembly: [JSExport]s for the two workers.
src/Delve.Terminal/    optional: the game in a console window, for development and headless runs.
web/                   index.html, the workers, the canvas renderer, the editor (from the
                       playground's editor.js), styles. No build step, ES modules.
mods/                  the built-in mods, embedded into Delve.Engine as resources.
tests/Delve.Tests/     xUnit: engine, mod runtime, reload rules, every built-in mod's tests.
.github/workflows/     build and test; publish to GitHub Pages from main.
smolt-host.json        DescribeHost() of the game API, committed, checked current by a test,
                       so VS Code users editing mods/ get completion too.
```

`Delve` is a working title.

### One host setup, used three ways

`Delve.Engine` has one method that sets up a `SmoltLang` for the game: `Builtins.Safe`, the
import policy, `AddType`s, the registration functions, the limits. It is used by:

1. the game's interpreter, with a live `World`;
2. the help worker's interpreter, with no game running, through `LanguageServiceFor`, so the
   editor's completion and errors know the game API exactly as a run sees it;
3. `DescribeHost()`, for `smolt-host.json`.

### Two workers

- **The game worker** holds the `World` and one `SmoltLang` (running in place). It takes the
  player's input, runs the turn (calling each monster's `act` through `Call` on the stored
  `ScriptValue`), and posts a frame: the visible grid as glyphs and colours, the message log,
  the status. It also takes "file changed" (re-run that file between turns), "console entry"
  and "new run".
- **The help worker** answers check, complete, hover, signature and format, as the playground's
  worker does, so typing stays responsive while the game worker is busy.

A clean check in the help worker sends the file to the game worker; the game worker's own run of
the file is the final word (it can still fail at run time, and then the old registrations stay).

### Limits

Each script call from the engine (an `act`, a hook, a file's top level) runs under per-call
limits: steps (a starting point of 200,000 a call, to be tuned so a normal turn is far under
it), memory (`MaxMemory`, 64 MB a call), and the browser's call depth. A call that hits a limit
is a runtime error like any other: reported, and that actor skips its turn. A file whose top
level hits a limit doesn't replace its previous registrations.

As a last line of defence, if the game worker stops answering (something the limits don't
catch), the page ends it and starts a new run from the same seed with the saved mods, and says
so. The run's progress is lost; restoring it would need an input log and mod-version history,
which isn't worth it for a path that should never run. (My call.)

### Testing

- Engine tests in plain .NET: turns, combat, line of sight, the reload rules (what replaces
  what, what an edit with errors leaves alone, a failing `act`, a runaway loop).
- Each built-in mod may have `fun test...()`s using a small test world; the test project runs
  them with `TestRunner.RunAsync`, with `TestOptions.Prepare` doing the host setup.
- A test that `smolt-host.json` matches `DescribeHost()`.
- A browser smoke test (Playwright or similar) that the published page loads, a turn runs, and
  an edit to `goblin.smolt` changes behaviour. The builder decides whether it runs in CI.

## Risks to try first

Before building the game, a spike in the browser should settle:

1. **Per-turn cost.** Twenty monsters each calling `act` with a few host-member reads, in
   interpreted WebAssembly with expression trees interpreted: is a turn comfortably under
   ~50 ms? If not, the engine batches (one script call per turn handing over all monsters) or
   the API gets coarser.
2. **Trimming.** A Release publish with `AddType` over the game's types: do the members scripts
   use survive, with the game assembly rooted?
3. **Re-running a file in a live `SmoltLang`** and replacing what it registered, with imports
   between files, behaves as described under **Hot reload**.

## Findings

Like `host-showcase.md`, the build keeps a list of what was awkward in Smolt (API gaps,
confusing errors, things a mod author tripped on, tooling that didn't know the game API) and
turns it into issues or the next plan in this repository. Known before starting:

1. `Interop.Build` ignores keys the host type has no place for; a strict option (or an error)
   would catch typos in definitions without the host checking them.
2. Completion doesn't offer the keys of a map literal passed to a host function from the type
   it expects, and `smolt-host.json` doesn't carry that link.

## Left to the builder

Names (the game's, the API's), the colour palette and font, combat numbers and balance, the
exact monster and item list, the hint text, how the canvas scales, the worker message format,
and whether `Delve.Terminal` is worth building.
