# Findings for Smolt

What building Delve on Smolt (from NuGet) found awkward or missing. Each is worked around in
Delve and is input for a later Smolt release.

1. **Unknown keys are ignored when a map becomes a host object.** `Interop.Build` drops keys the
   type has no place for, so `monster("goblin", { atack: 2 })` would lose the typo silently.
   Delve checks definition keys itself (`Registrar`). An error naming the unused keys would be
   a better default than a strict option: a key nothing takes is never what the script meant,
   and `Build` already keeps the set of keys it `used`.
2. **No completion for the keys of a map literal passed to a host function.** Completion works
   after `.` on a map literal, but `monster("goblin", { | })` offers nothing from the type the
   function expects, and `smolt-host.json` doesn't carry that link.
3. **Named arguments only reach script functions.** `world.spawn("goblin", near: player)` can't
   call a .NET method, so Delve's API has `spawnAt(kind, pos)` and `spawnNear(kind, actor)`.
   `Interpreter.CallNamed` refuses natives, though each `NativeModules.Overload` has its
   parameters' names, so this is a contained change.
4. **`self` can't be a parameter name.** It is a keyword, so a mod's `act(self, world)` is a
   syntax error ("Expect parameter name."). Delve's API uses `act(me, world)`. Natural for a
   mod API to want; a clearer message ("'self' is a keyword; ...") would help. The parser
   reports the generic message at `Parser.Parameters`, so it is a one-check fix.
5. **A host can't tell what a `ScriptValue` holds.** A function, a class and an instance all
   reach the host as `ScriptValue`, whose value is internal, so `act: someObject` can only be
   refused when it is called. A public `IsCallable` (or a type name) would let a host check a
   definition when it is registered. Its only public member is `ToString`; an `IsCallable` and
   a `TypeName` (what `type()` gives) would be enough.
6. **Files run in one `SmoltLang` share the root's globals.** Two mod files that each define
   `fun think()` would replace each other's. Delve runs each file as a host script imported on
   its own (`import "monsters/goblin" as __mod`), which gives it its own globals. Sharing is by
   design (the REPL relies on it), and Delve's pattern is the right one: this wants a section
   in Smolt's `docs/embedding.md`, not a new feature.
7. **A lambda passed to a host function doesn't get typed parameters.** In
   `monster("goblin", { act: (me, world) => world. })` nothing completes after `world.`: the
   editor doesn't know what the host will pass. Delve's mods write hints
   (`fun act(me: Monster, world: World)`), which also check at run time; the host could say
   (through the delegate type or the description) what a callback receives. Note that a
   callback taken as a `ScriptValue` carries no such information: a typed delegate
   (`Func<Monster, World, ...>`) does, and `ScriptCallback` already converts to one at run
   time. What's missing is the host description and tooling using those parameter types.

8. **`Timeout` never fires in a browser, so `sleep` can't be stopped there.** `StartLimits`
   sets the limit with `CancellationTokenSource.CancelAfter`, whose timer needs the JavaScript
   event loop, which can't run while the script holds the only thread: in place, `Timeout` is
   never seen by `CheckCancelled`. `sleep` (in `Builtins.Safe`) shows it worst, as in a browser
   it spins on the clock and counts no steps, so `sleep(100000)` holds the game worker however
   the host sets its limits. Delve withholds `sleep` and relies on `MaxSteps`. The fix belongs
   in Smolt: when running in place, check `Timeout` as a deadline on a clock in
   `CheckCancelled`, and have the browser's sleep loop call it. Leaving `sleep` out of
   `Builtins.Safe` would only remove the most obvious way to hang.
9. **`MaxMemory` can't stop one large allocation inside a host call.** It compares allocation
   after the fact (`CheckCancelled`), so a host constructor a script can call with sizes
   (`GameMap(20000, 20000)`) allocates first. Delve's map constructor is internal; a host must
   check sizes itself. `docs/embedding.md` already warns that one step can build a large value,
   but the guard the standard library uses, `Interpreter.Reserve`, is internal: offering it
   through `IScriptContext` (`Reserve(bytes)`) would let a host check sizes the same way.

## Suggested order for Smolt

1. #8, `Timeout` as a clock deadline when running in place: the safety bug.
2. The small, contained changes: #4 (message), #5 (`ScriptValue.IsCallable`), #1 (error on
   unused keys), #9 (public `Reserve`).
3. #3 (named arguments to .NET methods), and the `embedding.md` section for #6.
4. The tooling work: #7, then #2.

## Measurements

Spike (Task 2), Release publish, headless Chrome 2026-12, Windows 11 laptop: 20 monsters each
calling a Smolt `act` that reads three host members and calls one host method, through
`SmoltLang.Call(ScriptValue, ...)`: **0.90 ms a turn** over 100 turns after 5 warm-up turns. The
budget was 50 ms, so no batching is needed. The trimmed publish (Smolt, Smolt.Modules,
Delve.Engine and Delve.Web rooted) kept every member the script used. `_framework/` is 13 MB
before compression, without the `wasm-tools` workload.

Re-running a file in a live `SmoltLang` replaces its functions; host scripts are imported by
root-relative names from any file; an edited host script is seen by the next run of its
importer; and a `ScriptValue` kept from an earlier run can still be called after the file runs
again (`ReloadSpikeTests`).
