# Findings for Smolt

What building Delve on Smolt (from NuGet) found awkward or missing. Each is worked around in
Delve and is input for a later Smolt release.

1. **Unknown keys are ignored when a map becomes a host object.** `Interop.Build` drops keys the
   type has no place for, so `monster("goblin", { atack: 2 })` would lose the typo silently.
   Delve checks definition keys itself (`Registrar`). A strict option, or an error, would let a
   host rely on Smolt.
2. **No completion for the keys of a map literal passed to a host function.** Completion works
   after `.` on a map literal, but `monster("goblin", { | })` offers nothing from the type the
   function expects, and `smolt-host.json` doesn't carry that link.
3. **Named arguments only reach script functions.** `world.spawn("goblin", near: player)` can't
   call a .NET method, so Delve's API has `spawnAt(kind, pos)` and `spawnNear(kind, actor)`.
