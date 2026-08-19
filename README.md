# Dugout

An Android football management game built in Unity and C#: deep management systems, a real-time
tactical match engine, and a deliberately retro low-poly 3D presentation.

You manage a club. You do not control the footballers. You control the shape they play in, the
instructions they follow, and the decisions that follow from those — and the match engine turns
that into ninety minutes you can watch.

---

## Status

This is the project skeleton and its systems, not a finished game. What exists is real and
connected: there are no placeholder buttons wired to nothing. What does not yet exist is listed
honestly under [Not yet built](#not-yet-built).

**The project has never been compiled.** It was written in an environment with no C# toolchain and
no Unity installation reachable, so it has been checked structurally (see
[Verification](#verification)) but not built. Expect to fix compile errors on first open.

---

## Requirements

- Unity **2022.3.55f1** (any recent 2022.3 LTS should work; the version is pinned in
  `ProjectSettings/ProjectVersion.txt` and in the CI workflow)
- Android Build Support module, including OpenJDK and the Android SDK/NDK
- A device or emulator running Android 7.0 (API 24) or later

## Running it

1. Open the project folder in Unity Hub.
2. Open `Assets/Scenes/Boot.unity`.
3. Press Play. The world generates on first run (a few seconds on a desktop) and you are dropped
   into a mid-table job in a strong league.

## Building an APK

From the Editor: **Dugout → Build Android APK** (or **Build Android App Bundle**).

From the command line:

```
Unity -quit -batchmode -projectPath . -executeMethod Dugout.Editor.BuildScript.BuildApk
```

`DUGOUT_BUILD_PATH`, `DUGOUT_VERSION` and `DUGOUT_BUILD_NUMBER` override the output location and
version if set.

In CI, `.github/workflows/android.yml` does the same through GameCI. It needs a Unity licence in
repository secrets (`UNITY_LICENSE` for Personal, or `UNITY_SERIAL` + `UNITY_EMAIL` +
`UNITY_PASSWORD` for Plus/Pro). Without one it cannot run — Unity has no headless unlicensed build
mode.

---

## Architecture

The single most important decision in this project: **the football simulation contains no Unity
code at all.**

```
Dugout.Core          no engine reference    maths, RNG, calendar, ids, save streams
Dugout.Data          no engine reference    the world: players, clubs, competitions, staff
Dugout.Simulation    no engine reference    tactics, match engine, world simulation, transfers
Dugout.Presentation  UnityEngine            meshes, shaders, cameras, audio
Dugout.UI            UnityEngine            management screens, match HUD
Dugout.App           UnityEngine            bootstrap, save manager
```

The first three assembly definitions set `"noEngineReferences": true`. That is not a convention —
Unity will refuse to compile a `using UnityEngine` in any of them, and CI checks the flag has not
been removed. The consequences are worth the constraint:

- the match engine can be unit-tested without a scene, a device, or a play-mode run
- the same engine drives a watched match at 60fps and resolves a background fixture instantly
- the renderer can be replaced entirely without touching a line of football logic

Detail: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

### The world is data, not GameObjects

A 32,000-player world is about thirty parallel arrays, not 32,000 objects. `PlayerTable` holds
`int[] Club`, `short[] CurrentAbility`, `byte[] Attributes` and so on; a player is an index. The
garbage collector never walks the population, a save is mostly block copies, and sweeping "everyone
in this league" touches contiguous memory.

The world is **generated from a seed** rather than shipped as data. That keeps the APK small, makes
every career different, and means adding a country is one row in `WorldGenerator.NationSource`.

A default world contains roughly:

| | |
|---|---|
| Players | ~40,000 |
| Clubs | ~1,900 |
| Leagues | ~130 |
| Cups and continental competitions | ~90 |
| Nations | 85 |

### Tactics are not cosmetic

88 team instructions, 18 individual instructions per player, 36 player roles with duties, and 20
formations. Every one of them is read by `TacticalModel`, which converts the manager's settings
into concrete simulation quantities — a defensive line in metres, a pressing radius, a pass-length
distribution, channel weights, a shot-distance threshold.

The match engine reads **only** the model. There is no code path where an instruction is stored but
not consumed, which is what makes "raise the defensive line and watch the back four move" true
rather than aspirational. The unit tests assert exactly this, instruction by instruction.

Detail: [`docs/TACTICS.md`](docs/TACTICS.md).

### Training is a real trade

Squad training has a focus and an intensity, plus per-player overrides. Intensity is not a
cosmetic dial: it multiplies development *and* condition drain, and condition is the largest term
in the injury model — so a squad kept on Very Hard all season improves and then spends February in
the treatment room. A Recovery focus restores condition instead of costing it.

AI clubs make the same decision for themselves each week, reacting to squad fatigue and their own
philosophy.

### A transfer is two negotiations

Buying someone means agreeing a fee with his club *and* terms with him, and either can fail on its
own. The offer builder exposes instalments, appearance and goal bonuses and a sell-on clause, and
shows the deal's present value live — because that discounted figure is what the selling club
actually judges, not the headline fee.

The player then decides separately. An ambitious footballer at a bigger club turns down a sideways
move however good the wage; a 33-year-old will not sign for five years; a homesick one resists
going abroad. Rival clubs bid for your squad on the same terms, and the discounting works in both
directions when you are the one being offered a staged deal.

### The dressing room is modelled, and it plays

Relationships form from things that actually happen — shared nationality, time at the club,
playing in the same eleven — and fray from unhappiness or two players competing for one shirt. A
friendship that sours becomes a rivalry without anything deciding that separately.

They aggregate into a squad chemistry figure the match engine reads, so a dressing room that has
turned genuinely passes worse. Senior professionals take young players under their wing, and an
explicit mentoring bond is worth considerably more to development than merely sharing a squad with
a good pro. Selling a popular player costs his friends morale.

Storage follows the career-history pattern: one flat array with a per-player linked list, because
40,000 players with a handful of bonds each would otherwise be 40,000 small collections.

### Continental football has a group phase

The big confederations' primary competition is a real group stage: a seeded draw into groups of
four, six matchdays home and away from September to December, then a knockout for the top two from
each group. Smaller confederations, and every secondary competition, stay as straight knockouts —
there simply are not enough clubs for eight groups in Oceania.

The draw is the one people notice. Entrants are ordered champions-first and strong-leagues-first
inside that, cut into pots, and each group takes one club per pot; two clubs from the same country
are kept apart wherever a swap inside the pot allows it. When the groups finish, winners are drawn
against runners-up from a *different* group, so topping your group is worth something.

A group match is allowed to end level, which sounds obvious and is exactly the kind of thing that
breaks: a group fixture belongs to a knockout competition, so the shoot-out is gated on the fixture's
round rather than on the competition's kind.

### The world keeps moving

Simulating 130 leagues at full detail every week would be impossible on a phone, so detail is
tiered:

| Tier | What | Cost |
|---|---|---|
| Live | The match you are watching | Full 10Hz tick simulation |
| Detailed | Your competitions and your country | Statistical, with full per-player stats |
| Medium | Competitions you could qualify for | Statistical, reduced bookkeeping |
| Background | Everything else | Closed-form result, table update only |

A matchday with 400 fixtures across the world costs about what four fixtures cost, because only the
ones near you get expensive treatment.

### The retro look is a choice, and it is also free

The match renderer generates every mesh in code — players, ball, pitch, markings, goals, stands and
crowd. There are no mesh assets, no textures and no audio files in the project; the crowd noise and
whistle are synthesised into `AudioClip`s at startup.

`Assets/Shaders/RetroVertexLit.shader` does three things that define the late-1990s console look:
vertex snapping to a low-resolution grid, per-vertex lighting only, and distance fog hiding a short
far plane. A footballer is about 190 triangles; the whole pitch is under 5,000.

---

## Android considerations

- **Landscape only**, both orientations, set in player settings and enforced at runtime
- **Safe area** insets applied to the UI root, so notches and gesture bars do not clip content
- **Minimum touch target of 44pt** on every interactive control, scaled by screen density
- **Steppers, not sliders**, for tactical settings — precise dragging on a phone is unpleasant
- **60fps cap** rather than uncapped, to keep the device cool and the battery alive
- **Quality auto-detected** from system memory at launch, overridable in Settings
- **Async saves**: serialisation on the main thread, file write on a background thread, written to
  a temporary file and moved into place so a process kill cannot corrupt a career
- **Autosave on pause**, because Android can kill a backgrounded app at any moment

Offline-first: no account, no server, no timers, no advertisements, no purchases.

---

## Verification

There is no C# compiler in the environment this was written in, so two things stand in for one:

**`tools/cscheck.py`** — a structural checker, run by CI on every push. It parses every `.cs` file
and reports brace/paren imbalance, duplicate member signatures, static access to members that do
not exist, instantiation of unknown types, assembly-layer violations, and identifiers used in a static
method that are not in scope. It is not a compiler and will not catch type errors, but it caught
several real bugs while this was being written — a `Screen` class that silently shadowed
`UnityEngine.Screen`, and a helper call pasted into a method whose signature lacked the arguments
it needed.

**`Assets/Tests/EditMode/`** — NUnit tests for the engine-free layers, runnable in Unity's Test
Runner and in CI. They cover the calendar, RNG determinism, formation validity, save round-trips,
league table ordering, world-generation scale, fixture-list correctness, match determinism, and —
most importantly — that each tactical instruction actually changes the simulation.

```
python3 tools/cscheck.py     # structural check, no Unity needed
```

---

## Not yet built

Named plainly, because a list of what is missing is more useful than a list of what is present:

- **Press conferences and media interaction.** The news system generates stories from real events;
  the manager cannot yet respond to them.
- **International football.** Nations exist; national teams do not.
- **Player animation beyond procedural.** Limbs are driven by a phase counter; there is no
  ball-strike foot placement or contextual animation blending.

---

## Layout

```
Assets/
  Scenes/Boot.unity            the only scene; everything else is built at runtime
  Scripts/
    Core/                      Dugout.Core          engine-free
    Data/                      Dugout.Data          engine-free
    Simulation/                Dugout.Simulation    engine-free
      Tactics/                 options, roles, model
      Match/                   engine, brain, resolver, referee, set pieces
      World/                   scheduler, world sim, transfers, scouting, save format
    Presentation/              Dugout.Presentation
    UI/                        Dugout.UI
    App/                       Dugout.App
  Shaders/                     retro vertex-lit and shadow blob
  Editor/                      build script
  Tests/EditMode/              NUnit tests
tools/cscheck.py               structural checker
docs/                          architecture and tactics notes
```
