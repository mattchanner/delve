# Delve Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A short roguelike that runs in the browser, whose monsters, items, dungeon generator and
hooks are Smolt mods edited live beside the game.

**Architecture:** `Delve.Engine` (plain .NET) holds the game and the mod runtime, one `SmoltLang`
running every mod file. `Delve.Web` (`Microsoft.NET.Sdk.WebAssembly`) exports it to two web
workers, one running the game and one answering the editor's help; `web/` is the page (canvas,
CodeMirror editor, console), no build step.

**Tech Stack:** .NET 10, `Smolt` 0.17.0 from nuget.org, xUnit v2, `Microsoft.NET.Sdk.WebAssembly`,
CodeMirror 6 from esm.sh, GitHub Actions and Pages.

**Spec:** `docs/design.md` (a copy of `smolt/docs/plans/roguelike-showcase.md`).

## Global Constraints

- `Smolt` 0.17.0 as a `PackageReference`, never a project reference. Gaps are worked around here and
  written to `docs/findings.md`.
- `TargetFramework` `net10.0`, `Nullable` enable, `TreatWarningsAsErrors` true
  (`Directory.Build.props`).
- Mods get `Builtins.Safe` less `Random` (runs must be reproducible from the seed; mods use
  `world.random`), and `ImportPolicy.Scripts`.
- Per script call: `MaxSteps` 200,000, `MaxMemory` 64 MB (67,108,864 bytes).
- Five floors; the goal item is on floor 5. The seed is shown on screen.
- A mod file with errors never replaces the live version of that file.
- A failing or limited `act` makes that monster skip its turn; the game goes on.
- Hot reload: behaviour and stats of existing monsters and items follow their kind's current
  definition from the next turn; current hp is kept and clamped to a lowered `maxHp`; a generator
  change applies from the next floor; editing a `lib/` file re-runs every file that imports it.
- Host-script import names are root-relative: `import "lib/ai" as ai;` from any mod file.
- Smolt can't pass named arguments to host methods, so the API has `spawnAt(id, pos)` and
  `spawnNear(id, actor)`, not `spawn(id, at:, near:)` (finding).
- Format C# with CSharpier (`dotnet csharpier format .`).

## Review Focus

1. A mod file that defines nothing, or stops defining a kind that has monsters on the map: those
   monsters stay and do nothing; the game doesn't throw. (Task 6 test.)
2. A typo in a definition key (`atack: 2`) or a wrong value type (`hp: "seven"`): registration
   error naming the key and the allowed keys; previous definitions of that file stay. (Task 6.)
3. A mod whose top level throws or loops forever on first load: the game still starts, with that
   file's problem shown, and other files loaded. (Task 6.)
4. An `act` that calls `world.move` into a wall, off the map, or onto another actor: returns
   false, nothing moves, nothing throws. (Task 5.)
5. Console entries that reassign `player`/`world` globals or set `player.hp` above `maxHp` or
   below 0: the game keeps its own references; hp is clamped by the setter; 0 or less kills the
   player at the end of the turn. (Tasks 5 and 10.)

---

## File structure

```
Delve.slnx
Directory.Build.props                 net10.0, nullable, warnings as errors, Smolt version
.config/dotnet-tools.json             csharpier
src/Delve.Engine/
  Geometry.cs                         Position, Direction, Directions
  GameMap.cs                          Tile, GameMap (tiles, visible, remembered)
  FieldOfView.cs                      shadowcasting
  GameRandom.cs                       seeded random for engine and mods
  Actors.cs                           Actor, Player, Monster, Item
  Kinds.cs                            MonsterKind, ItemKind, GeneratorKind, Content (registry)
  World.cs                            the world API scripts call, and the turn loop
  IModHooks.cs                        what World asks of the mods
  Mods/GameHost.cs                    the one SmoltLang setup (used three ways)
  Mods/Registrar.cs                   monster/item/generator/on, key checks, per-file registrations
  Mods/ModRuntime.cs                  load, reload, call, console, problems
  Mods/ModProblem.cs
  Mods/BuiltInMods.cs                 reads the embedded mods/ files
  Frame.cs                            what the page draws
src/Delve.Web/                        WebAssembly project: GameExports, HelpExports, Program
web/                                  index.html, game.js, game-worker.js, help-worker.js,
                                      editor.js, renderer.js, storage.js, style.css
mods/                                 monsters/, items/, levels/, hooks/, lib/ (embedded)
tests/Delve.Tests/                    xUnit
smolt-host.json                       DescribeHost() output
docs/design.md, docs/plan.md, docs/findings.md
.github/workflows/ci.yml, pages.yml
```

---

### Task 1: Repository and a first script run

**Files:**
- Create: `Delve.slnx`, `Directory.Build.props`, `.gitignore`, `.config/dotnet-tools.json`,
  `src/Delve.Engine/Delve.Engine.csproj`, `tests/Delve.Tests/Delve.Tests.csproj`,
  `tests/Delve.Tests/SmoltReferenceTests.cs`, `docs/findings.md`, `README.md` (one paragraph)

**Interfaces:**
- Produces: the solution; `Delve.Engine` references `Smolt` 0.17.0; tests reference the engine.

- [ ] **Step 1:** Write `Smolt_runs_from_the_package`: `new SmoltLang(output, errors)` runs
  `print(1 + 2)` and `output` is `"3" + Environment.NewLine`.
- [ ] **Step 2:** `dotnet test` — fails until the projects exist; create them; passes.
- [ ] **Step 3:** `docs/findings.md` starts with the two known findings from the design and the
  named-arguments one from Global Constraints.
- [ ] **Step 4:** Commit "Start Delve: solution, engine and tests on Smolt 0.17.0".

### Task 2: Spike in the browser (throwaway measurements, kept as a test page)

Answers the design's three risks before the game is built. Results go in `docs/findings.md`.

**Files:**
- Create: `src/Delve.Web/Delve.Web.csproj` (as `Smolt.Playground`'s, plus
  `<TrimmerRootAssembly Include="Delve.Engine" />`), `src/Delve.Web/Program.cs`,
  `src/Delve.Web/SpikeExports.cs`, `web/spike.html`, `web/spike-worker.js`
- Test: `tests/Delve.Tests/ReloadSpikeTests.cs`

- [ ] **Step 1: Reload on the desktop.** Tests, one `SmoltLang`, `UseBuiltins(Builtins.Safe)`,
  `Imports = ImportPolicy.Scripts`:
  - `Rerunning_a_file_replaces_its_functions`: run `fun act() { return 1 }`, then
    `fun act() { return 2 }`; `Call<int>("act")` is 2.
  - `Host_script_import_is_root_relative`: `AddScript("lib/ai", "fun f() { return 7 }")`, run
    `import "lib/ai" as ai; let r = ai.f();` compiled with path `monsters/goblin.smolt`; `r` is 7.
  - `Changed_host_script_is_seen_by_the_next_run`: `AddScript` again with `return 8`, re-run the
    importer; `r` is 8.
  - `Script_function_stored_by_host_can_be_called_after_rerun`: a host delegate stores a
    `ScriptValue` passed in; after the file re-runs, calling the stored old value still works, and
    the new one returns the new result.
  Run; record any failure as a finding and adjust the Task 6 design before going on.
- [ ] **Step 2: Turn cost.** `SpikeExports.RunTurns(int monsters, int turns)` builds a 40×40 open
  map stand-in with a `SpikeMonster` host class (`Pos`, `Hp`, `MoveTowards(x, y)`), runs a goblin
  `act` (reads 3 members, calls one method) per monster per turn through `Call(ScriptValue, ...)`,
  and returns milliseconds per turn after a 5-turn warm-up.
- [ ] **Step 3:** `dotnet publish src/Delve.Web -c Release -o .publish`; serve `.publish/wwwroot`
  with `web/spike.html` (`npx http-server .publish/wwwroot -p 8340`); open it, run 20 monsters ×
  100 turns. Pass: under 50 ms a turn, and no missing-member error (trimming check).
- [ ] **Step 4:** Write the numbers, browser and machine in `docs/findings.md`. If over 50 ms,
  stop and bring the result back to the design (batching) before Task 5.
- [ ] **Step 5:** Commit "Spike: reload rules and per-turn cost in the browser".

### Task 3: Geometry, map and field of view

**Files:**
- Create: `src/Delve.Engine/Geometry.cs`, `GameMap.cs`, `FieldOfView.cs`, `GameRandom.cs`
- Test: `tests/Delve.Tests/GeometryTests.cs`, `MapTests.cs`, `FieldOfViewTests.cs`

**Interfaces — Produces:**
- `readonly record struct Position(int X, int Y)`: `Position Step(Direction d)`,
  `int DistanceTo(Position other)` (Chebyshev), `Direction DirectionTo(Position other)`.
- `enum Direction { North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest }`;
  `static class Directions { (int Dx, int Dy) Offset(Direction d); }`
- `enum Tile { Wall, Floor, Door, StairsDown }`
- `sealed class GameMap(int width, int height)`: `Width`, `Height`, `bool InBounds(Position)`,
  `Tile TileAt(Position)` (Wall out of bounds), `void SetTile(Position, Tile)`,
  `bool IsWalkable(Position)` (Floor, Door, StairsDown), `bool IsVisible(Position)`,
  `bool IsRemembered(Position)`, `void ClearVisible()`, `void MarkVisible(Position)` (also
  remembers).
- `static class FieldOfView { void Compute(GameMap map, Position origin, int radius); }`
  (recursive shadowcasting, 8 octants; walls are visible but block).
- `sealed class GameRandom(int seed)`: `int Int(int min, int max)` (inclusive),
  `bool Chance(double p)`, `T Pick<T>(IReadOnlyList<T> items)`; scripts see `int`, `chance`, `pick`.

- [ ] **Step 1:** Tests: `Step_moves_by_the_offset` (`(5,5).Step(NorthEast)` is `(6,4)`),
  `Distance_is_chebyshev` (`(0,0)`→`(3,5)` is 5), `Out_of_bounds_is_wall_and_not_walkable`,
  `Fov_sees_open_room_within_radius`, `Fov_wall_blocks_tiles_behind_it` (wall at (5,3) from
  origin (5,5): (5,2) not visible, (5,3) visible), `Fov_remembers_after_clear`,
  `Same_seed_same_numbers` (two `GameRandom(42)` give equal 10-number sequences).
- [ ] **Step 2:** Run — fail. Implement. Run — pass.
- [ ] **Step 3:** Commit "Map, geometry, field of view and the seeded random".

### Task 4: Kinds and the content registry

**Files:**
- Create: `src/Delve.Engine/Kinds.cs`
- Test: `tests/Delve.Tests/ContentTests.cs`

**Interfaces — Produces:**
- `sealed record MonsterKind(string Id, string Glyph, string Colour, int MaxHp, int Attack,
  int Speed, ScriptValue? Act)`
- `sealed record ItemKind(string Id, string Name, string Glyph, string Colour, ScriptValue? OnUse,
  ScriptValue? OnPickUp)`
- `sealed record GeneratorKind(ScriptValue Generate)`
- `sealed record Registrations(IReadOnlyDictionary<string, MonsterKind> Monsters,
  IReadOnlyDictionary<string, ItemKind> Items, GeneratorKind? Generator,
  IReadOnlyList<(string Event, ScriptValue Handler)> Hooks)`, `static Registrations Empty`.
- `sealed class Content`: `void Replace(string file, Registrations registrations)` (drops what the
  file registered before, then adds; a later file registering an id another file has wins, and
  the earlier file's id comes back if the later one stops registering it), `MonsterKind?
  Monster(string id)`, `ItemKind? Item(string id)`, `GeneratorKind? Generator`,
  `IEnumerable<ScriptValue> HooksFor(string evt)`, `IReadOnlyCollection<string> MonsterIds`,
  `ItemIds`.

- [ ] **Step 1:** Tests: `Replace_drops_what_the_file_registered_before`,
  `Two_files_same_id_later_wins_and_earlier_returns`, `Hooks_for_event_in_file_order`,
  `Empty_registrations_remove_a_file` (Review Focus 1).
- [ ] **Step 2:** Run — fail. Implement. Run — pass. Commit "Kinds and the content registry".

### Task 5: Actors, the world API and the turn loop

**Files:**
- Create: `src/Delve.Engine/Actors.cs`, `World.cs`, `IModHooks.cs`
- Test: `tests/Delve.Tests/WorldTests.cs`, `tests/Delve.Tests/FakeHooks.cs`

**Interfaces:**
- Consumes: Tasks 3 and 4.
- Produces:
  - `interface IModHooks { void Act(Monster monster); void Raise(string evt, params object?[] args);
    void Use(Item item, Actor user); void PickedUp(Item item, Actor user);
    void Generate(World world, int level); }`
  - `abstract class Actor`: `Position Pos`, `int Hp` (setter clamps to `0..MaxHp`),
    `abstract int MaxHp`, `abstract int Attack`, `abstract string Glyph`, `abstract string Colour`,
    `abstract string Name`, `bool IsDead => Hp <= 0`,
    `IDictionary<string, object?> State` (a `Dictionary`, so scripts get a live map).
  - `sealed class Player : Actor` (MaxHp 20, Attack 3, glyph `@`, inventory
    `IList<Item> Inventory`, max 9).
  - `sealed class Monster : Actor` — `string Kind`; stats read through `World.Content` each call;
    an unknown kind: `MaxHp` keeps its last known value, `Act` is skipped.
  - `sealed class Item` — `string Kind`, `Position? Pos` (null when carried), `Name`, `Glyph`,
    `Colour` read through the kind.
  - `sealed class World(int seed, Content content, IModHooks hooks)`: `Player Player`,
    `int Level`, `GameMap Map`, `IReadOnlyList<Monster> Monsters`, `IReadOnlyList<Item> Items`
    (on the floor), `int Turn`, `GameRandom Random`, `IReadOnlyList<string> Log`, `bool IsOver`,
    `bool Won`, `string? DeathCause`;
    script-facing: `void Message(string text)`, `Monster? SpawnAt(string kind, Position at)`,
    `Monster? SpawnNear(string kind, Actor near)`, `Item? PlaceItem(string kind, Position at)`,
    `bool Move(Actor actor, Direction direction)`, `bool MoveTowards(Actor actor, Position target)`,
    `bool MoveAway(Actor actor, Position from)`, `bool MoveThrough(Actor actor, Direction d)`
    (ignores walls, stays in bounds), `int Attack(Actor attacker, Actor target,
    int? damage = null)` (scripts: `world.attack`; returns the damage dealt),
    `IReadOnlyList<Monster> MonstersNear(Position pos, int radius)`,
    `IReadOnlyList<Item> ItemsAt(Position pos)`, `bool CanSee(Actor actor, Position pos)`,
    `Actor? ActorAt(Position pos)`;
    engine-facing: `void Start()` (level 1 via `hooks.Generate`), `bool PlayerTurn(PlayerCommand c)`,
    `void Descend()`.
  - `abstract record PlayerCommand`: `MoveCommand(Direction)`, `WaitCommand`, `PickUpCommand`,
    `UseCommand(int slot)`, `DescendCommand`.
- Turn loop (`PlayerTurn`): apply the command (move into a monster attacks it); if no time passed
  (wall, nothing to pick up) return false; else for each living monster in spawn order call
  `hooks.Act` `Speed` times; remove dead monsters (raise `"kill"` with monster and killer), FOV
  radius 8 from the player, `Turn++`, raise `"turn"`; player dead → `IsOver`, `DeathCause`.
  Damage: `damage ?? Random.Int(1, attacker.Attack)`. Descend on floor 5 is refused; picking up
  the item of kind `"amulet"` sets `Won` and `IsOver`.

- [ ] **Step 1:** Tests (with `FakeHooks` recording calls, and a test helper making an open
  20×20 room): `Moving_into_wall_takes_no_turn`, `Move_onto_actor_or_off_map_returns_false`
  (Review Focus 4), `Bump_attacks_monster`, `Monster_acts_speed_times`,
  `Dead_monster_removed_and_kill_raised`, `Player_death_ends_game_with_cause`,
  `Hp_setter_clamps` (Review Focus 5), `Monster_stats_follow_kind_change`
  (replace kind with `MaxHp` 3 while monster has hp 7: hp reads 3), `Unknown_kind_monster_is_skipped`,
  `Picking_up_amulet_wins`, `Fov_updated_after_turn`.
- [ ] **Step 2:** Run — fail. Implement. Run — pass. Commit "Actors, the world API and the turn loop".

### Task 6: The mod runtime

**Files:**
- Create: `src/Delve.Engine/Mods/GameHost.cs`, `Registrar.cs`, `ModRuntime.cs`, `ModProblem.cs`
- Test: `tests/Delve.Tests/ModRuntimeTests.cs`, `RegistrarTests.cs`

**Interfaces:**
- Consumes: Tasks 4 and 5.
- Produces:
  - `static class GameHost { void Configure(SmoltLang smolt, Registrar registrar); }` —
    `UseBuiltins(Builtins.Safe` less `"Random")`, `Imports = ImportPolicy.Scripts`,
    `AddType<Position>()`, `AddType<Direction>()`, `AddType<Tile>()`, `AddType<World>()`,
    `AddType<Actor>()`, `AddType<Monster>()`, `AddType<Player>()`, `AddType<Item>()`;
    `SetGlobal` for `monster`, `item`, `generator`, `on` (delegates into the registrar);
    `MaxSteps = 200_000`, `MaxMemory = 67_108_864`; `RunInPlace` left to its default. Also used
    with a `Registrar` and no world by the help worker and `DescribeHost`.
  - `sealed class Registrar`: `string? CurrentFile`, `void Begin(string file)`,
    `Registrations End()`, and the four functions:
    `Monster(string id, IDictionary<string, object?> definition)` — keys `glyph` (string, 1 char),
    `colour` (string), `hp` (number ≥ 1), `attack` (number ≥ 0), `speed` (number 1..3, default 1),
    `act` (function, optional); `glyph` and `hp` required.
    `Item(string id, IDictionary<string, object?> definition)` — `name`, `glyph`, `colour`,
    `onUse`, `onPickUp`; `name` and `glyph` required.
    `Generator(IDictionary<string, object?> definition)` — `generate` required.
    `On(string evt, ScriptValue handler)` — events `kill`, `enterLevel`, `turn`, `pickUp`, `death`.
    A bad key throws `ScriptError` with exactly:
    `"monster \"goblin\" has no key 'atack'. Keys: glyph, colour, hp, attack, speed, act."`;
    a missing one `"monster \"goblin\" needs 'hp'."`; a wrong type
    `"monster \"goblin\": 'hp' must be a number, not a string."`
  - `sealed record ModProblem(string File, int Line, int Column, string Message,
    IReadOnlyList<string> Stack, bool IsRuntime)`
  - `sealed class ModRuntime : IModHooks`:
    `ModRuntime(IReadOnlyDictionary<string, string> files)` (path → source, paths like
    `monsters/goblin.smolt`); `World World` (set by `NewGame(int seed)`);
    `void NewGame(int seed)` (fresh world, `Start()`);
    `IReadOnlyList<ModProblem> Update(string path, string source)` — compile with
    `SmoltLang.Compile(source, path)`; errors → return them, change nothing; else `AddScript`
    (files under `lib/` only), run it inside `Registrar.Begin/End`, `Content.Replace` only if it
    ran without a runtime error; if the path is under `lib/`, re-run every file whose text imports
    it (`import "lib/name"`), in load order;
    `IReadOnlyList<ModProblem> Problems` (current, per file); `string Evaluate(string entry)`
    (console: runs with `ShowExpressionValues`, returns printed text and errors);
    `IReadOnlyList<string> Files`, `string Source(string path)`.
    Load order: `lib/` first, then the rest by path. `world` and `player` are set as globals
    after each `NewGame` and before each console entry (Review Focus 5).
    `Act(monster)`: `Call(kind.Act, monster, World)`; a `ScriptException` becomes a
    runtime `ModProblem` on the kind's file (shown once per distinct message per turn in the log as
    `"goblin.smolt line 4: <message>"`), and the monster skips.
- Hooks implementations call each registered handler the same way.

- [ ] **Step 1:** Registrar tests for each message above (Review Focus 2).
- [ ] **Step 2:** Runtime tests: `Clean_edit_replaces_behaviour_next_turn`,
  `Edit_with_syntax_error_keeps_old_version_and_reports`,
  `Runtime_error_in_act_skips_monster_and_reports`,
  `Infinite_loop_in_act_hits_step_limit_and_game_goes_on`,
  `File_failing_on_first_load_leaves_others_loaded` (Review Focus 3),
  `Removing_a_kind_leaves_its_monsters_idle` (Review Focus 1),
  `Editing_lib_reruns_importers`, `Console_sees_world_and_player`,
  `Console_reassigning_player_does_not_affect_game` (Review Focus 5),
  `Random_builtin_is_withheld`.
- [ ] **Step 3:** Run — fail. Implement. Run — pass. Commit "The mod runtime: registration, reload, limits, console".

### Task 7: Items, hooks and the generator contract

**Files:**
- Modify: `World.cs`, `ModRuntime.cs`
- Test: `tests/Delve.Tests/ItemsAndHooksTests.cs`, `GeneratorTests.cs`

**Interfaces — Produces:**
- Generator contract: `generate(level)` gets a `LevelBuilder` (`width` 60, `height` 30,
  `setTile(x, y, tile)`, `fill(tile)`, `room(x, y, w, h)` (floor inside walls),
  `corridor(from, to)` (L-shaped), `placePlayer(pos)`, `placeStairs(pos)`,
  `spawn(kind, pos)`, `placeItem(kind, pos)`, `random`, `number` (the floor)).
  `World` validates after: the player is placed on a walkable tile, and on floors 1–4 stairs
  exist; on floor 5 an `amulet` item exists (the engine places one in a random room tile if the
  generator didn't). An invalid or failing generator falls back to a built-in C# room-and-corridor
  layout and a problem is reported.
- `UseCommand(slot)`: calls the kind's `onUse(item, user, world)`; it returns `true` to consume the
  item (else it stays).

- [ ] **Step 1:** Tests: `Use_consumes_when_onUse_returns_true`, `PickUp_raises_hook_and_onPickUp`,
  `Generator_failure_falls_back_and_reports`, `Generator_change_applies_next_floor`,
  `Floor_five_always_has_amulet`, `Enter_level_hook_raised`.
- [ ] **Step 2:** Run — fail. Implement. Run — pass. Commit "Items, hooks and dungeon generation".

### Task 8: Built-in mods, their tests, and the host description

**Files:**
- Create: `mods/lib/ai.smolt` (`chase(self, target, world)`, `flee`, `wander`,
  `keepDistance(self, target, world, range)`), `mods/monsters/{rat,goblin,archer,slime,ghost,ogre}.smolt`,
  `mods/items/{potion,dagger,teleport,bomb,amulet}.smolt`, `mods/levels/generate.smolt`,
  `mods/hooks/examples.smolt` (kill heals the player 1 with 20% chance; a message on entering
  each floor), `src/Delve.Engine/Mods/BuiltInMods.cs` (`IReadOnlyDictionary<string, string> Load()`
  from embedded resources), `smolt-host.json`
- Test: `tests/Delve.Tests/BuiltInModTests.cs`, `HostDescriptionTests.cs`

Each monster has a top-of-file comment saying what it does and one `fun test...()` built on a
test world the runtime provides to tests (`testWorld()`, set only under `TestOptions.Prepare`).
Behaviours: rat wanders and bites when adjacent; goblin chases (the "try this" target); archer
keeps distance 3 and does `attack` from range when it `canSee` the player; slime splits on
taking damage (`state` remembers); ghost moves through walls (`world.moveThrough`);
ogre, floor 4–5 only, speed 1, hits hard.

- [ ] **Step 1:** Tests: `Built_in_mods_load_without_problems`, `Built_in_mod_tests_pass` (each
  file through `TestRunner.RunAsync` with `TestOptions.Prepare` = `GameHost.Configure`),
  `A_seeded_game_with_built_in_mods_plays_100_turns_of_waiting_without_problems`,
  `Smolt_host_json_is_current` (equals `DescribeHost()` of a configured `SmoltLang`).
- [ ] **Step 2:** Run — fail. Write the mods and `smolt-host.json`. Run — pass. Commit "Built-in mods".

### Task 9: Frames and the web exports

**Files:**
- Create: `src/Delve.Engine/Frame.cs`, `src/Delve.Web/GameExports.cs`, `src/Delve.Web/HelpExports.cs`,
  `src/Delve.Web/HelpService.cs` (from `Smolt.Playground`'s `PlaygroundService`, with sources)
- Delete: `SpikeExports.cs`, `web/spike*`
- Test: `tests/Delve.Tests/FrameTests.cs`, `HelpServiceTests.cs` (the test project compiles
  `HelpService.cs` in, as `Smolt.Tests` does with the playground)

**Interfaces — Produces** (JSON, camelCase, source-generated context):
- `Frame`: `width`, `height`, `cells` (array of rows, each a string of glyphs), `colours` (rows of
  colour names, `""` for none; remembered-not-visible cells get `"dim"`), `log` (last 6),
  `status` (`level`, `hp`, `maxHp`, `turn`, `seed`, `inventory` names), `over`, `won`, `cause`,
  `problems` (all current `ModProblem`s).
- `GameExports`: `string Start(int seed, string filesJson)` → Frame; `string Command(string name)`
  (`"n"`, `"ne"`, ... `"wait"`, `"pickup"`, `"use1"`..`"use9"`, `"descend"`) → Frame;
  `string Update(string path, string source)` → `{ problems, frame }`;
  `string Console(string entry)` → `{ output, frame }`.
- `HelpExports`: `Check`, `Complete`, `Hover`, `Signature`, `Format`, each
  `(string path, string source, string filesJson, int line, int column)` as the playground's,
  through `LanguageServiceFor` on a `SmoltLang` set up by `GameHost.Configure`, with the other
  files given by `AddScript` so imports resolve.

- [ ] **Step 1:** Tests: `Frame_hides_unseen_cells`, `Frame_dims_remembered_cells`,
  `Help_completes_world_members` (completing `world.` in an `act` lambda offers `spawnAt`),
  `Help_reports_unknown_import`.
- [ ] **Step 2:** Run — fail. Implement. Run — pass. Commit "Frames and the web exports".

### Task 10: The page

**Files:**
- Create: `web/index.html`, `web/style.css`, `web/game.js` (wiring), `web/game-worker.js`,
  `web/help-worker.js` (both like `smolt/site/play/worker.js`), `web/renderer.js` (canvas,
  monospace glyphs, scales to fit), `web/editor.js` (from `smolt/site/play/editor.js`: tokenizer,
  lint, completion, hover, signature), `web/storage.js`
- Modify: `src/Delve.Web/Delve.Web.csproj` (copy `web/` into the publish output)

Behaviour pinned by the design: editor tabs grouped by folder plus `[+]` (new file in a chosen
folder); a check 300 ms after typing stops, and a clean check sends `Update` to the game worker;
tab marker states `live`, `errors`, `failed`; the "try this" hint under the map; console under the
editor (Enter runs, Up/Down history); keys: arrows, `hjkl yubn`, numpad, `.` wait, `g` pick up,
`1`–`9` use, `>` descend, `n` new run when over; keys go to the game only when the map has
focus. Storage: `localStorage["delve.files"]` = `{ version, files: { path: source } }` holding
only edited files, `version` the game version; an edited file whose built-in differs from the
version it was edited against shows "edited for an older version" with a reset. Reset file and
reset all. Watchdog: if the game worker hasn't answered a command in 5 s, terminate it, start a
new one with the saved files and the same seed, and show "The game stopped responding and was
restarted.".

- [ ] **Step 1:** Build: `dotnet publish src/Delve.Web -c Release -o .publish`, serve, open.
- [ ] **Step 2:** Verify by hand in the browser (and note results in the commit message):
  the game is playable; editing `goblin.smolt` to flee below half health changes goblins next
  turn; a syntax error is underlined and the old goblins keep acting; `while (true) {}` in `act`
  is reported and the game goes on; `world.spawnNear("ogre", player)` in the console spawns one;
  reload the page: edits are kept; reset restores.
- [ ] **Step 3:** Commit "The page: game, editor and console".

### Task 11: CI and GitHub Pages

**Files:**
- Create: `.github/workflows/ci.yml` (restore, `dotnet csharpier check .`, build, test),
  `.github/workflows/pages.yml` (on `main`: publish `Delve.Web`, upload `wwwroot` with
  `actions/upload-pages-artifact`, deploy with `actions/deploy-pages`)

- [ ] **Step 1:** `act`-free check: run the same commands locally; all pass.
- [ ] **Step 2:** Commit "CI and Pages". (Creating the GitHub repository and enabling Pages is the
  owner's step.)

### Task 12: README and findings

**Files:**
- Modify: `README.md` (what it is, a screenshot, the link, "how it embeds Smolt" walking through
  `GameHost`, `Registrar`, `ModRuntime`, and how to run locally), `docs/findings.md`

- [ ] **Step 1:** Write them; check every path the README names exists. Commit "README and findings".
