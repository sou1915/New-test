# Architecture

## The one rule

`Dugout.Core`, `Dugout.Data` and `Dugout.Simulation` declare `"noEngineReferences": true` in their
assembly definitions. Unity refuses to compile `using UnityEngine` inside them, and
`.github/workflows/checks.yml` fails the build if the flag is ever removed or a reference sneaks in.

Everything else follows from that.

```
                 +---------------------+
                 |     Dugout.App      |  bootstrap, saves
                 +----------+----------+
                            |
              +-------------+-------------+
              |                           |
     +--------v--------+        +---------v---------+
     |    Dugout.UI    |        | Dugout.Presentation|  meshes, camera, audio
     +--------+--------+        +---------+---------+
              |                           |
              +-------------+-------------+
                            |
                 +----------v----------+
                 | Dugout.Simulation   |  <-- no UnityEngine
                 +----------+----------+
                            |
                 +----------v----------+
                 |    Dugout.Data      |  <-- no UnityEngine
                 +----------+----------+
                            |
                 +----------v----------+
                 |    Dugout.Core      |  <-- no UnityEngine
                 +---------------------+
```

Arrows point from dependent to dependency. Nothing below the line knows anything above it exists.

## Why it is worth the constraint

**Testability.** `Assets/Tests/EditMode/` runs a full ninety-minute match, asserts the scoreline is
football-shaped, changes a formation mid-match and checks the players moved — all without a scene,
a camera or a play-mode run.

**One engine, two speeds.** `MatchEngine.Advance(seconds)` is the only entry point. The live view
passes `Time.deltaTime * speed` each frame; a background resolution would pass the whole match at
once. The football is identical either way because the tick is fixed at 10Hz and the caller only
controls how many ticks happen.

**Replaceable presentation.** `MatchPresenter` reads player positions and drains an event queue. It
never writes to the simulation. The retro renderer could be swapped for anything without the
football noticing.

## Data layout

`PlayerTable` is a structure of arrays:

```csharp
public int[]   Club;             // ClubId index, -1 = free agent
public short[] CurrentAbility;   // 1..200
public byte[]  Attributes;       // Count * 45, values 1..20
public byte[]  PositionRating;   // Count * 14, values 0..20
```

A player is an `int`. So is a club, a competition and a nation.

At 40,000 players a class-per-player design would mean 40,000 managed objects for the GC to trace
on every collection, plus per-instance header overhead. Here the population is a few dozen arrays:
the collector never walks it, saving is a block copy, and iterating a league touches contiguous
memory.

Row-major blocks (`Attributes`, `PositionRating`, `HiddenAttributes`) index as
`player * stride + field`, which stays valid across `Array.Resize` because the offset depends only
on the index and the stride, never on capacity.

The one exception is `ClubTable.Squad`, a `List<int>` per club. Squads are genuinely
variable-length and only change on transfer days, so a list is cheaper than maintaining a packed
index — and there are ~1,900 clubs, not 40,000.

## Coordinates

Three coordinate systems, converted in exactly one place each:

| Space | X | Y / Z | Used by |
|---|---|---|---|
| Formation slot | 0..100 across | 0..100 up the pitch, from own goal | `FormationSlot`, tactics screen |
| Simulation | 0..68 metres | 0..105 metres | `MatchEngine`, everything in `Dugout.Simulation` |
| Unity world | X across | Z along, Y up | `MatchPresenter.ToWorld` |

`Pitch.SlotToMetresX/Y` converts the first to the second; `MatchPresenter.ToWorld` converts the
second to the third. A team attacking towards Y=0 is handled by `MatchTeam.ToPitch`, which mirrors,
so a formation is defined once and serves both sides.

`PlayerBrain.AdvancedY` gives "how far forward is this, for this team" regardless of which way they
are kicking — used everywhere the answer should not depend on the half.

## The match tick

`MatchEngine.Tick()`, at a fixed 10Hz:

1. Update possession phase and counter-attack / counter-press timers
2. `UpdatePositioning` — where every player wants to be
3. `MovePlayers` — accelerate towards it, integrate, drain stamina
4. `UpdateBall` — carried, or ballistic with bounce and friction
5. `ResolvePossession` — who, if anyone, controls a loose ball
6. `UpdateOnBallDecision` — brain decides, resolver executes
7. `CheckBoundaries` — throw-ins, corners, goal kicks, goals
8. Referee, stats, period end, periodic model rebuild

10Hz is enough: football decisions do not happen faster than a tenth of a second, and the renderer
interpolates positions at display rate. The presentation layer never sees the tick.

## Positioning is where tactics become visible

`UpdatePositioning` is the heart of it. For each player:

```
lineY   = model.DefensiveLineY + (ballAdvance - 50) * 0.30      // the block tracks the ball
y       = lineY + (slotBase.Y - model.DefensiveLineY) * compression
x       = slotBase.X + (ballX - halfWidth) * lateralShift
```

Distance from the tactical defensive line is preserved and then compressed by the compactness
setting; the whole block slides sideways towards the ball. Then runs, drop-offs, pressing
assignments and marking assignments override it, and attackers clamp to the offside line.

Change `DefensiveLine` on the tactics screen and `model.DefensiveLineY` changes; `lineY` changes;
every outfield player's target changes on the next tick. There is no separate code path to keep in
sync, which is the point.

## Events, not calls

The simulation emits `MatchEvent` structs into a bounded ring buffer. The presenter drains them
each frame and turns them into animation, sound and camera behaviour. The full record also
accumulates in `MatchEventQueue.Log` for the post-match report.

If the renderer falls behind, the oldest *pending* event is dropped rather than the simulation
blocking — the log still has everything.

## Saving

`WorldSerializer` writes the player table column by column:

```csharp
w.IntArray(t.Club, n);
w.ShortArray(t.CurrentAbility, n);
w.ByteArray(t.Attributes, n * Attr.Count);
```

Thirty-odd `Buffer.BlockCopy` calls instead of forty thousand field writes. `JsonUtility` on the
same data would produce a multi-megabyte string and a long GC pause on the UI thread.

Squad lists are **not** saved — they are rebuilt from `Players.Club` on load, which halves the
opportunity for the two to disagree.

`SaveManager` serialises on the main thread (it walks the live world, so it must) and writes on a
background thread, to a temporary file that is then moved into place.
