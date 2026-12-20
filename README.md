# Delve

A short roguelike that runs in your browser, whose monsters, items, dungeon and rules are
[Smolt](https://smolt-lang.org) scripts you edit while you play. Change how goblins behave in the
editor beside the map, and the goblins on screen behave differently on your next turn: no
install, no restart, and your run carries on.

![Delve: the dungeon on the left, goblin.smolt in the editor on the right](docs/screenshot.png)

It is also a worked example of embedding Smolt in a .NET program: the game is C#, compiled to
WebAssembly, and everything a player can change is a script the game runs safely.

## Playing

Arrow keys, `hjkl`/`yubn` or the numpad move (into a monster to attack it), `.` waits, `g` picks
up, `1` to `9` use what you carry, `>` goes down the stairs. Find the Amulet of Delve on the fifth
floor. Enter starts a new run when one ends.

## Modding

The files on the right are the game's own content. Every edit is checked as you type; once a file
checks clean it goes live between turns, and a file with errors leaves the last good version
running.

- `monsters/`: `monster("goblin", { glyph: "g", hp: 7, attack: 3, act: act })`, where
  `fun act(me: Monster, world: World)` runs the monster's turn. Editing a kind changes the
  monsters already on the map.
- `items/`: `item("potion", { name, glyph, onUse: (item, user, world) => true })`; returning true
  uses it up.
- `levels/generate.smolt`: `generator({ generate: (level) => ... })` builds each floor with
  `level.room`, `level.corridor`, `level.placePlayer`, `level.spawn` and so on. Changes apply
  from the next floor.
- `hooks/`: `on("kill", (monster, killer, world) => ...)`, and `enterLevel`, `turn`, `pickUp`,
  `death`.
- `lib/`: helpers the others import, such as `import "lib/ai" as ai`.

`world` has the player, the map, the monsters and items, and what mods do with them: `move`,
`moveTowards`, `moveAway`, `moveThrough`, `teleport`, `attack`, `spawnAt`, `spawnNear`,
`placeItem`, `monstersNear`, `itemsAt`, `canSee`, `message`, and `random` (use it rather than
your own, so a run replays from its seed). The editor completes and explains all of it.

The console under the editor runs Smolt against the live game: `world.spawnNear("ogre", player)`,
`player.hp = 99`. A kind or hook registered there lasts until the next run, or until a file
registering the same kind is edited.

A broken mod can't break the game. A runtime error is shown above the editor with its file, line
and calls, and that kind of monster skips the rest of the turn; a runaway loop stops at 200,000
steps (64 MB of memory, 250 calls deep, and lists and maps nest no deeper); a list that holds
itself prints as `[1, [...]]`; mods can't reach files, the network or .NET, and can't `sleep`. Mods register content only as a file loads, never during play. A file with errors
leaves its last good version running, after a reload too. Your edits are kept in the browser, with
"Reset file" and "Reset all" to go back.

## How it embeds Smolt

The places to read, in order:

- `src/Delve.Engine/Mods/GameHost.cs`: the one place that decides what a mod can reach: the safe
  built-ins less `Random`, imports of other mod files only, the limits, the game's types
  (`AddType<World>()` and friends) and the registration functions. The game, the editor's help
  and `smolt-host.json` all use it, so the editor offers exactly what a run allows.
- `src/Delve.Engine/Kinds.cs`: the definitions mods give, as records (`MonsterDefinition`,
  `ItemDefinition`, `GeneratorDefinition`). Smolt builds them from the script's maps, refusing
  a key they have no place for, and turns `act: (me, world) => ...` into a typed delegate, so the
  editor completes the keys and the lambda's parameters.
- `src/Delve.Engine/Mods/Registrar.cs`: `monster`, `item`, `generator` and `on`, checking the
  ranges Delve allows.
- `src/Delve.Engine/Mods/ModRuntime.cs`: loads each file as a host script in its own globals,
  replaces what a file registered when it runs again, re-runs importers when a `lib/` file
  changes, calls mods for the game (the definitions' delegates, and `SmoltLang.Call` for hooks)
  and turns their errors into problems instead of exceptions.
- `src/Delve.Engine/World.cs`: the game. Its public members are what scripts see; the engine's
  own controls are internal, so the C#/Smolt boundary is the access modifiers.
- `src/Delve.Web/`: `GameService` and `HelpService` (the editor's checks, completion, hover and
  signature help from `SmoltLang.LanguageServiceFor`), exported to two web workers so typing
  stays quick while the game runs a turn.
- `web/`: the page, the workers and the editor (CodeMirror, adapted from Smolt's playground).

`docs/findings.md` lists what building this found awkward or missing in Smolt 0.17.0, all
fixed in 0.18.0, with what changed here, one found later and fixed in 0.19.2, and the
measurements (a turn with 20 scripted monsters takes about 1 ms in
the browser). `docs/design.md` is the design and `docs/plan.md` the build plan.

## Running it

You need the .NET 10 SDK.

```
dotnet test Delve.slnx
dotnet publish src/Delve.Web -c Release -o .publish
```

Then serve `.publish/wwwroot` with any static file server (for example
`npx http-server .publish/wwwroot`) and open it. The page loads CodeMirror from esm.sh.

Mods can carry their own tests: each `fun test...()` in a mod file runs with a small
`testWorld()` (`BuiltInModTests` runs them all). After changing the game's API, run the tests with
`DELVE_WRITE_HOST=1` to refresh `smolt-host.json`, which lets VS Code's Smolt extension complete
the game's API in `mods/`.

C# is formatted with CSharpier (`dotnet tool restore`, then `dotnet csharpier format .`).
