# Tactics

## The contract

> If the UI contains "Pressing Intensity", changing it must actually affect player positioning,
> stamina consumption, defensive behaviour, space creation, opponent behaviour and match outcome.

That is enforced structurally rather than by discipline:

1. Every instruction lives in the `Tactic` registry with a name, category, labels and default.
2. `TacticalModel.Rebuild` reads the registry and produces concrete quantities.
3. `MatchEngine` reads **only** `TacticalModel`. It never reads a raw setting.

So an instruction that nothing consumes is a *visible* bug: the model has no field for it and the
engine cannot see it. There is no way to add a slider that does nothing without noticing.

## What the manager gets

- **88 team instructions** across eight categories
- **18 individual instructions** per player, each able to inherit the team default
- **36 player roles**, most with two or three duties
- **20 formations**, plus custom slot positions

## Categories

| Category | Count | Examples |
|---|---|---|
| Shape | 8 | Mentality, Defensive Line, Line of Engagement, Compactness, Attacking Width |
| Defending | 12 | Block height, Marking, Tackling, Offside Trap, Force Play Outside, Double Up |
| Pressing | 8 | Intensity, Trigger, Counter-Press, Press the Goalkeeper, Hunt the Ball |
| Possession | 18 | Directness, Tempo, Risk, Build From Goalkeeper, Overlaps, Inverted Full Backs |
| Attacking | 16 | Approach, Final Third Focus, Cross Type, Through Balls, False Nine, Target Man |
| Transition | 8 | Counter-Attack, Counter Speed, Defensive Transition, Keeper Distribution, Sweeper |
| Set Pieces | 10 | Corner Delivery, Bodies in Box, Free Kicks, Penalty Taker, Long Throws |
| Game Management | 8 | Aggression, Time Wasting, Protect the Lead, Chase the Game, Tactical Fouling |

## Worked examples

### Defensive Line

```
Very Deep → 22m    Deep → 30m    Standard → 38m    High → 47m    Very High → 55m
```

modified by the block setting (±5m), then by mentality (±4m). `UpdatePositioning` hangs the whole
shape off this number, so the back four physically moves within one tick.

Consequences that follow without being coded separately: a high line shortens the distance
attackers must cover, compresses the space in front of the defence, and leaves more grass behind —
which the opposition's through balls and runners then exploit through the ordinary decision model.

### Pressing Intensity

```
radius:      6m → 9m → 12.5m → 17m → 22m
aggression:  0.20 → 0.40 → 0.60 → 0.80 → 0.96
stamina:     0.72 + aggression * 0.75 + tempo * 0.22 (+0.12 if counter-pressing)
```

The radius decides who is close enough to press; the aggression is rolled each tick to decide
whether they do. The stamina multiplier is why a very high press is not free: by seventy minutes a
pressing side is visibly slower, and `MatchEngineTests.PressingHardCostsMoreStamina` asserts it.

Setting the trigger to **Never** caps the radius at 4.5m and cuts aggression to a quarter — the
team genuinely stops pressing rather than pressing a bit less.

### Passing Directness and Tempo

```
pass length:   9m → 13m → 18m → 25m → 33m
time on ball:  1.60s → 1.25s → 0.95s → 0.72s → 0.52s
```

`PlayerBrain` scores each teammate partly on how well the distance matches `PassLengthMean`, so a
short-passing side genuinely looks for short passes rather than being told to. Time on ball shrinks
further under pressure and rises with composure.

### Channel bias

Play Down The Left, Play Down The Right, Play Through The Middle and Final Third Focus combine into
three weights that always sum to one. `PlayerBrain.ChannelWeight` scales every pass option by the
weight of the channel it goes into, so the bias emerges from thousands of small decisions rather
than being imposed.

### Roles

A role is a bundle of biases applied on top of a formation slot:

```csharp
Set(r, Poacher, ..., attacking: 18f, width: 0f, pressing: 0.5f, passRisk: 0.6f,
    dribble: 0.5f, shoot: 1.9f, cross: 0.2f, through: 0.5f,
    discipline: 0.35f, dropDeep: 0f, runBeyond: 1.6f);
```

A Poacher and a False Nine wear the same shirt in the same slot and behave nothing alike: the
Poacher starts 18m further forward, presses at half rate, shoots at nearly twice the weight and
runs beyond the last man constantly; the False Nine drops off, presses more, and looks for the pass.

`Roles.Suitability` scores how well a player's attributes fit a role, shown as a bar on the tactics
screen — so a manager can see that his ball-winning midfielder is, in fact, a playmaker.

## Reacting to the game state

`Protect The Lead` and `Chase The Game` shift mentality without the manager touching anything:

```
leading by 2, Protect on, 80'    → mentality -0.28, line drops, time wasting up
behind by 2,  Chase on,   85'    → mentality +0.42, line pushes up
```

`TacticalModelTests` asserts both directions.

## Mid-match changes

Everything goes through `MatchControl`, which:

1. applies the change to the `TeamTactics`
2. calls `MatchEngine.RefreshModels()`, rebuilding both sides' models
3. records it on the `TacticalTimeline`, snapshotting both teams' xG, shots and possession

Step 3 is what powers the post-match analysis: `TacticalTimeline.BuildAnalysis` compares the twenty
minutes before each decision with the period after and reports the difference in chance creation
and territory. When nothing measurable changed, it says so rather than inventing a narrative.

## Testing the contract

`TacticalModelTests` is the file that keeps this honest. A sample:

| Test | Asserts |
|---|---|
| `HigherDefensiveLinePushesTheBackLineUp` | Very High sits 15m+ above Very Deep |
| `PressingIntensityDrivesRadiusAndStaminaCost` | Radius, aggression and fatigue all rise |
| `NeverPressingAlmostEliminatesClosingDown` | Never < half the radius of Always |
| `PassingDirectnessChangesPassLength` | Very Short < 12m, Very Direct > 28m |
| `ChannelWeightsAlwaysSumToOne` | Bias never leaks probability |
| `WorkBallIntoBoxSuppressesLongRangeShooting` | Threshold and appetite both fall |
| `FalseNineDropsTheStrikerOff` | Striker's base Y is lower with the instruction on |
| `ProtectingALeadMakesTheTeamMoreConservative` | Line drops, time wasting rises |
| `ChangingFormationMovesPlayers` | 5-4-1 → 4-2-4 raises the team's average position on the pitch |

The last one runs a real match, switches shape at minute one, and measures where the players
actually are ninety seconds later.
