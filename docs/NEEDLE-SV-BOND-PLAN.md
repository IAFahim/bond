# Bond: joining Needle (language) to sv (state)

Plan v1 · 2026-11-15

Built only from the two briefs you pasted: sv `v3.0.0-rc.4` and needle-cs (`com.needle.inference 0.2.0`). No repository was opened and nothing was run. Where a brief is silent I made a decision and marked it **VERIFY**. Section 16 lists each one, with what to do if the answer is no. `Bond` and the file names are working names.

Contents: 1 The answer · 2 What already exists · 3 Laws · 4 Architecture · 5 Command language · 6 Your sentences, worked · 7 Four tiers · 8 Who and where · 9 Time · 10 Space · 11 Control · 12 Performance · 13 Proof · 14 Designer workflow · 15 Build plan · 16 VERIFY list · 17 Risks · 18 Where this goes

---

## 1. The answer in one page

**Needle is an input device. sv is the law.**

Treat a sentence as source code, and build a compiler for it.

```
 words or voice          typed command           ops                     state
 ─────────────► Needle ───────────────► Bond ───────────► sv · tl · Gi ────────► digest
                front end                middle            back end
                a guess, locked          pure, total,      records, stat ops,
                to the grammar           table-driven      clips, space requests

            left of the Bond: a guess   │   right of the Bond: law
```

- **Needle** turns words into a small typed command. Its grammar is generated from your pack, so it cannot name a stat, channel, card or template that does not exist.
- **The Bond** checks the command, works out who "he", "this" and "there" are, picks the cheapest way to do it, and turns it into **ops**: the inputs sv, tl and Gi already accept.
- **sv** runs its own compiled rules on those inputs, as it does today. The pack still decides what everything means.

Your house rule gets one more line: tl owns time, sv owns state, Gi owns space, **Needle owns language**. None of them references another. The Bond is host glue plus generated code, the same idea as `sv pack --glue tl`.

What this gives you:

1. **Determinism stays whole.** What the model said is logged as input at a frame. Replay, rewind and other machines read the log. They never run the model.
2. **Speed stays whole.** A sentence costs one inference on another thread, then a few records. The per-entity work is done by sv kernels at the cost you already measured (1,000,000 records in 7.66 ms, about 7.7 ns each). When nobody is talking, the Bond costs two ring checks per frame.
3. **The model can be wrong, but it cannot be invalid.** It cannot go outside the pack's words, outside the limits you set, around the log, or past your permission. What it grants can be removed exactly.
4. **Flexible with no interpreter in the hot path.** A spoken rule goes live through one of four tiers (section 7). The smallest tier that can express it wins.

**On "proven and perfect".** Nobody can prove that a neural model understood a sentence. This design makes that the only unproven step, and puts a confidence gate or a human check exactly there. Every other step has a proof sketch and a machine check (section 13).

---

## 2. What each library already gives us

The Bond is thin because both sides already have the hard parts.

| Need | sv already has | Needle already has |
|---|---|---|
| A safe way in | `Send` and `Sender(i)` records, `Modify(StatOp)`, `Spawn`, `Kill`; one canonical order at Seal; an input log | typed commands from `[NeedleTools]`, filled byte by byte by the grammar; no JSON at run time |
| Never waiting | `Step()` depends on nothing outside | `NeedleHost` with a lock-free `NeedleChannel`, tickets, `Cancel`, 0 B polling, `FrameBudget`, `ThreadPolicy.Game` |
| Effects you can take back | stat ops carry a source id; `RemoveSource` removes everything it added | |
| Conditions | events with enter and stay thresholds, edge rules, card-gated rules, gates on `self.` values | |
| One vocabulary | generated enums, `PackHash` | grammar built from a schema; enum names also bias speech recognition |
| Trust | digest, reference interpreter, scenarios, `sv trace`, fuzzing | confidence, refusal under a threshold, suppressed calls |
| Time travel | `Rewind`, `Late`, `Resolve` | |
| Big vocabularies | | `Embed`, top-K tool shortlist, primed prefix |
| Voice | | Whistle, `VoiceHost`, push-to-talk |
| Unity | `SvStepSystem`, Burst jobs | `NeedleSystem`, Burst-safe channel |

---

## 3. The laws of the Bond

These are to the Bond what `contract/` is to sv. Everything later follows from them.

1. **No cross references.** sv never references Needle. Needle never references sv. `Bond.Core` references neither. Only generated glue in your game references both.
2. **Model output is input.** A command becomes ops. The ops are stamped with a frame and written to the journal, and only then applied. The model is never run twice for the same moment.
3. **No new way to write state.** The Bond changes sv only through `Send`, `Modify`, `Spawn` and `Kill`, at the times sv allows them. It never touches a lane.
4. **Words come from the pack.** Tools, enums and tables are generated from the pack and the manifest, and carry `PackHash`. A mismatch throws at start, as sv's own kernels do.
5. **Default deny.** Only what the manifest lists can be spoken. Nothing else has a code path.
6. **Every lasting effect has an id and can be removed.** A stat effect uses the id as its stat-op source. A flag is a counter (+1, −1). A timed effect is a status entity driven by tl.
7. **Everything is bounded before it runs.** Commands per frame, ops per command, amounts, durations, reactors per edge, chain depth. All are table constants.
8. **Commands are atomic.** All ops of a command land in one frame, or none do. If the record arena has no room, the whole command moves to the next frame.
9. **Unmanaged on the warm path.** Blittable structs, unmanaged slabs, UTF-8 spans, no strings, no delegates, no allocation, C# 9, Burst-safe.
10. **The sim never waits, and the Bond has no clock.** Inference is asynchronous. Durations belong to tl.
11. **Every layer has one job, plain types in and out, a slow reference form, an alone-test and a readable dump.** The same contract as sv's layers.

---

## 4. Architecture

### 4.1 Pieces

| Piece | Job | References |
|---|---|---|
| `Bond.Core` | run time: admit, resolve, lower, journal, apply, observe, reactors; all unmanaged | nothing (no sv, no Needle) |
| `bond` tool | reads the pack and the manifest, emits glue and tables | `Sv.Rules`, to read and check the pack |
| generated glue | joins `NeedleChannel`, `Bond.Core`, `FrameLoop` or `ISvWorld`, tl and Gi | sv host, Needle, `Bond.Core` |
| `Bond.Author` | designer side: rule form, read-back, rules into pack rows, checks, scenarios | `Sv.Rules`; managed code is fine here |
| `com.bond.unity` | systems, editor window, sample | the above |

A third repository keeps both libraries clean. If you later want one tool, the generator can move into `sv pack --glue needle`.

### 4.2 Files

Designers add two files beside the four pack files (**VERIFY** that sv ignores them):

- `speak.bond.json`: what may be spoken. Verbs, who may say them, limits, risk, triggers.
- `words.bond.json`: other names for pack names ("speed" means `MoveSpeed`), and short descriptions.

`bond gen <pack> --out <dir> --namespace <ns> --host dotnet|unity` emits:

| File | Content |
|---|---|
| `BondTools.g.cs` | one `[NeedleTools]` partial interface per verb family, plus small enums that mirror the exposed pack names. Needle's own generator then makes the sink, the command struct and the grammar from it. |
| `BondLower.g.cs` | the lowering: a generated `switch` from command to ops |
| `BondTables.g.cs` | limits, risk classes, who-may-say masks, enum to pack id maps, the safe-pair matrix for reactors, `PackHash`, `BondHash` |
| `bond.words.bin` | the name table: hashed names and aliases, optional int8 embeddings |
| `bond.map.txt` | a readable dump of all of it |
| `primed.<family>.bin` | from `bond prime --model needle3.cact`: the primed prefix per family, so sessions skip prompt priming |

This chain works because `sv pack` already runs before compile. Files written before compile are ordinary source for Needle's Roslyn generator. The generated code is C# 9, so Unity 7 and Burst accept it.

### 4.3 Layers

| Layer | Takes | Gives |
|---|---|---|
| Drain | the reply ring | typed commands with ticket and confidence |
| Admit | command, issuer, confidence | accepted, rejected with a reason, or waiting for "confirm" |
| Resolve | `Who`, `Where`, names, plus the context snapshot | slots and places |
| Lower | a resolved command | ops, never more than the verb's limit |
| Journal | ops | the frame-indexed log, in the order (frame, issuer, seq) |
| Apply | the ops of frame f | `Send`, `Modify`, `Spawn`, `Kill`, tl and Gi calls |
| Observe | sv events, tl edges, Gi edges | reactor ops for f+1, feedback, answers |

### 4.4 One frame

```
frame f
  1  Drain      NeedleChannel.TryReceive                         0 B
  2  Admit      check, resolve, lower, journal (stamped f)
  3  Apply      spawns and kills, then stat ops, then records    before Step
  4  existing   tl outbox to records, Gi to records, game sends
  5  sv.Step()
  6  Observe    edges to reactors (ops for f+1), feedback, answers to questions
  7  game reads state; new sentences are submitted
```

In Unity: Drain, Admit and Apply sit at the end of `InitializationSystemGroup`, so they run before `SvStepSystem` (which is first in `SimulationSystemGroup`). Observe runs right after `SvStepSystem`.

### 4.5 Three doors, one hallway

- **Voice:** Whistle, then Needle.
- **Text:** Needle.
- **Exact:** a console, a script, a UI button or a test builds the same command struct with no model.

All three enter at Admit. So tests and UI never need the model, and the model can be replaced without touching anything to the right of the Bond.

### 4.6 Other machines

Only ops travel. The machine where the sentence was spoken runs the model, stamps the ops with a frame a little ahead (input delay), and sends them. The others apply them at that frame. A server runs Admit again on ops that arrive (permission and limits). Late records can use sv's `Late` and `Resolve`. Late stat ops cannot, because `Late` takes records only, so use input delay or a game-driven `Rewind`.

---

## 5. The command language

Needle 3 is small and fast. It is good at picking a tool and filling simple fields. It is not the tool for deep nested structures. So the language is flat.

### 5.1 Shape rules

- **Flat.** One call has at most about six simple fields. No nesting. A sentence may give several calls, in order.
- **Enums before text.** Use an enum when the choices are few (up to about 32). Use a short text slot (`Utf8Text32`) only for names of things; the Bond resolves it, and an unknown name is rejected.
- **Small.** A reply carries 1,024 bytes of commands. Keep a command at 64 bytes or less, so one sentence can carry up to 16 calls (**VERIFY** the union layout).
- **Units are explicit.** `how` says percent or raw. `seconds` is always seconds.
- **Numbers become integers once.** Lower converts them to sv's integers (basis points, raw units, frames) with one fixed rounding rule. Only the integers are journaled.
- **Defaults live in the manifest.** The `Presence` bits say what was really said.

### 5.2 Verb families

| Family | You say | Call | Becomes |
|---|---|---|---|
| Change | "he unlocks 20% movement speed" | `change_stat(who, stat, how, amount, seconds)` | a stat op whose source is the grant id |
| Grant | "be invisible", "be vulnerable" | `grant(who, what, seconds)` | a flag counter fed by a record, or a status entity |
| Send | "hit him for 30 fire" (dev) | `send(who, channel, amount)` | one record |
| Order | "go there", "shoot him", "target someone else" | `move_to(where)`, `shoot(who)`, `target(who)` | a Gi request, a game action, or a record of kind `Order` |
| Ask | "is a player in this area?", "what is her health?" | `is_in(who, area)`, `read_value(who, value)` | reads after `Step`; changes nothing |
| Rule | "if … then …" | `rule_when`, `rule_if_…`, `rule_then`, `rule_for` | tier 1, 2 or 3 (section 7) |
| Control | "undo", "confirm", "stop that" | `undo()`, `confirm()`, `revoke(what)` | revoke ops |

### 5.3 Rules are flat too

Two words first. An **edge** is a moment: was hit, pressed jump, entered an area. A **level** is true for a while: health is low, is sliding, holds a sword.

A rule is: one trigger (an edge), up to four conditions (levels, joined by AND), up to four effects, who it applies to, and how long it holds. "Or" is two rules. Any yes/no formula can be written as an OR of ANDs, so AND-only rules lose no power. "Not" is a flag on a condition.

```
rule_when      (trigger)                             is_hit · health_drops · input Jump · enters area · gains status
rule_if_value  (value, compare, amount, unit, of)    Health below 20 percent_of MaxHealth
rule_if_has    (thing)                               a card, a weapon, a status, a state
rule_if_in     (area)
rule_then      (effect, what, amount)                unlock · activate · change_stat · grant · send
rule_for       (who, hold, seconds)                  this unit · a template · card holders;  while · once · seconds
```

### 5.4 The op and the journal

```
BondOp, 32 bytes, blittable, little-endian
  u32 frame     the frame it applies at
  u16 issuer    who spoke (index into the issuer table)
  u16 seq       order inside (frame, issuer)
  u8  op        Send · StatAdd · StatRemoveSource · Spawn · Kill · ClipStart · ClipStop · SpaceRequest
  u8  flags
  u16 a         channel · stat · template · clip
  u32 target    slot
  u32 source    slot, or grant id
  i32 amount
  i32 b         hits · shape and layer · frames
  u32 grant     grant id, 0 for none
```

The journal is the Bond's input log: append-only, unmanaged, indexed by frame, in the total order (frame, issuer, seq). It is what you re-apply after `Rewind`, what you send to other machines, and what you read in an audit. One side record per command keeps the ticket (so a reply is applied at most once), the confidence, and a hash of the sentence.

---

## 6. Your sentences, worked

### 6.1 Short ones

| You say | Command | Ops | Note |
|---|---|---|---|
| "He unlocks 20% movement speed." | `change_stat(my_target, MoveSpeed, percent_more, 20)` | `StatAdd(slot, MoveSpeed, Additive, 2000, source g)` | 20% is 2,000 basis points. `RemoveSource(g)` takes it back. |
| "… for ten seconds." | the same, with `seconds = 10` | plus `ClipStart(expire g)` | tl ends it on its own frame. |
| "Be invisible." | `grant(me, Invisible)` | `Send(me, me, Order, GrantInvisible, 1)` | The pack's flow raises the `Invisible` counter. Pack rules say what invisible does. |
| "Be vulnerable." | `grant(me, Vulnerable)` | the same pattern, another channel | |
| "Shoot him." | `shoot(my_target)` | a record of kind `Order` on `Shoot`, plus the game action | A pack gate can refuse it. |
| "Target someone else." | `target(next)` | none | The game changes the context. |
| "Go there." | `move_to(cursor)` | `SpaceRequest` | Gi does the moving. |
| "Is a player in this area?" | `is_in(players, this_area)` | none | Reads the level Gi publishes. The answer comes from a text template. |

### 6.2 Commands are records, so rules can govern commands

Because an order enters sv as a record of kind `Order`, the pack can make rules about orders. "Stunned units ignore orders" is one gate, and it runs in the kernel for a million units. Shape only; the contract is the grammar:

```json
{"name":"stunned_ignores_orders","layer":"gate","priority":200,
 "when":{"and":[{"eq":["record.kind","Order"]},{"gt":["self.Stunned",0]}]},"then":[{"deny":{}}]}
```

So the Bond adds no game meaning. It speaks to sv in sv's own words, and the pack answers.

### 6.3 "If he gets hit, his health is below 20%, and he has this weapon, he can do XYZ."

**Step 1. Needle, rule family, four flat calls.**

```
rule_when      (trigger: is_hit)
rule_if_value  (value: Health, compare: below, amount: 20, unit: percent_of, of: MaxHealth)
rule_if_has    (thing: this_weapon)        the context says "this weapon" is FireSword
rule_then      (effect: unlock, what: XYZ)
```

**Step 2. Read-back.** Code writes it from the commands. The model does not.

`WHEN a unit is hit, IF its Health is below 20% of MaxHealth AND it holds FireSword, THEN it can use XYZ, WHILE that stays true.`

The read-back shows the two things the sentence left open. You fix them by voice or by click:

- "Is hit while already below 20%", or "a hit takes it below 20%"? In sv, gates run before the frame's commit, so these are two different rules. The second one is an event edge.
- How long does XYZ stay unlocked: while true, once, or for some seconds?

**Step 3. Lower picks a tier.**

- Tier 1, if a designer already built this power behind a card: one grant.
- Tier 2, if the pack exposes the triggers it needs: a reactor on the edge, with the checks as data. Live next frame, no compile.
- Tier 3 otherwise, or when baked: pack rows. Shape only. The first and last rows copy the form of your sample rows; the edge rows are my guess at the form:

```json
{"name":"low20","layer":"event","event":"Low20","enter":{"below":["Health","MaxHealth",20,100]},"stay":{"below":["Health","MaxHealth",25,100]}},
{"name":"xyz_on","card":"fire_sword","layer":"edge","on":"Low20.enter","then":[{"emit":{"to":"Self","channel":"GrantXYZ","amount":1}}]},
{"name":"xyz_off","card":"fire_sword","layer":"edge","on":"Low20.leave","then":[{"emit":{"to":"Self","channel":"RevokeXYZ","amount":1}}]},
{"name":"xyz_flow","layer":"flow","then":[{"add":["CanXYZ","GrantXYZ"]},{"subtract":["CanXYZ","RevokeXYZ"]}]}
```

The stay threshold (25%) is added automatically so the unlock does not flicker. sv events have this built in.

**Step 4. Scenarios are generated from the rule.** Health at 21%, 20% and 19%; with and without the sword; with and without a hit. Twelve cases. They run in the reference interpreter (`sv run`). Then the designer approves, and the rows are saved with where they came from: the sentence, the model file hash, the confidence.

The game then asks sv "can he do XYZ?" with `Read(slot, Intrinsic.CanXYZ) > 0`.

### 6.4 "If I space-jump while sliding, activate this power."

- "Jump" is an edge. "Sliding" is a level. This is the same split sv makes between edge rules and event levels.
- Calls: `rule_when(input Jump)`, `rule_if_has(Sliding)`, `rule_then(activate, this_power)`. Read-back: `WHEN Jump is pressed, IF the unit is Sliding, THEN activate Dash.`
- At run time Needle is not involved at all. The input system sends one record per press (kind `Input`, channel `Jump`). The movement code keeps `Sliding` in sv with records on enter and leave. The rule fires in the kernel (tier 3) or in the reactor table (tier 2). The power's tl clip starts on the resulting edge, which the tl glue already supports.
- Cost: one record per key press.

---

## 7. Four tiers: how a spoken rule goes live

sv rules are compiled. Burst and IL2CPP cannot compile new code in a shipped player. So "say a rule at run time and it activates" needs more than one road.

| Tier | Name | What happens | Cost to switch on | Cost per frame after | Where |
|---|---|---|---|---|---|
| 0 | Verb | records and stat ops, now | the ops | none | shipping |
| 1 | Switch | a rule that is already compiled is turned on by data (a card or flag; numbers in lanes) | one grant per unit | the same as any sv rule | shipping |
| 2 | Reactor | a when/if/then held as data; the Bond runs it on edges | one table row | edges that have a reactor | dev; shipping only for pairs marked safe at build time |
| 3 | Pack rows | the sentence becomes real rows; sv compiles them | a compile | the same as any sv rule | design time; live in dev builds |

Lower picks the lowest tier that can say the sentence, and tells you which one and why ("this needs a pack change").

### 7.1 Tier 1: switches

A designer builds powers ahead of time as rules behind a card or a flag. sv already runs such rules only for holders. Numbers a power needs can sit in lanes. At run time, "give him Last Stand" is one grant. This is the main road for a shipped game: the logic is compiled and tested, and speech only chooses and tunes.

### 7.2 Tier 2: reactors

A reactor is one row of data:

```
on     one edge:      an sv event entering or leaving · an input symbol · a tl clip start or end · a Gi area enter or leave
for    a class:       one unit · a template · holders of a card or flag
if     up to 4:       value compared with a number · value compared with a percent of a value · event level · holds
then   up to 4 ops:   send · stat change · grant · start clip
```

The Bond keeps reactors in a table indexed by edge. In Observe it walks this frame's edges. For an edge that has reactors it checks the class and the conditions with `Read` and `Level`, and writes ops for the next frame. That is the same one-frame delay as sv's own edge rules.

In automata terms a reactor is one transition of a finite-state transducer: an edge comes in, levels guard it, ops go out. It has no loops and no memory of its own.

**Admission.** A reactor is accepted only if its tier-3 form would pass the sv compiler (names, cycles, gate ties). In dev builds, call `PackCompiler.Compile` in process. In shipping builds, use the safe-pair matrix: at build time the generator asks the compiler, for every exposed (trigger, effect) pair, whether it can loop. At run time the check is one bit.

**Chain cap.** Reactor ops carry a depth, and a chain stops at 3, like sv. (**VERIFY** that the host can set depth on a record; if not, the Bond counts depth in the journal.)

**A limit you must know.** sv's `Resolve()` replays logged input. A reactor's old output is in that log, and would be replayed even when history changed. With reactors armed, use a game-driven `Rewind` and re-apply (reactors recompute), not `Resolve()`. Or bake first: baked rows have no such limit, because sv recomputes them. (**VERIFY**: tl outbox records raise the same question. Do what tl does.)

### 7.3 Tier 3, live, in dev builds

sv can run any pack with no generated code, through the reference interpreter, and the compiler runs in process. So in a dev build a new rule can run at once on the interpreter (small worlds), and the compiled kernels replace it when the build finishes. sv's differential tests already promise the two agree. State is carried into the new pack by name: the same value name keeps its numbers, new values start at the template default. This carry-over is a new small tool. The simple alternative is to restart and re-apply the journal from frame 0.

### 7.4 Bake: tier 2 to tier 3

`bond bake` turns the reactors of a session into pack rows. The test is the sv way: the reactor is the slow form, the rows are the fast form, and they must give the same digest on every frame of the recorded session. So the loop is: say it in play mode, try it, keep it, bake it, ship it compiled.

**Built (#13, 2026-12-05).** `BondBake` (Bond.Gen `--bake`, `eng/bake-lego.sh`) writes event-edge reactors whose effects are Send verbs on the unit as sv edge rows, and refuses the rest with a reason. `BakeTests` shows the reactor and the rows giving the same sv digest on every frame of a 160-frame recorded session.

### 7.5 The trigger kit

Tier 2 is only as strong as the edges the pack exposes. `bond init` proposes a small set of rows every pack should have: events for hit taken, hit dealt, kill, heal, each status on and off, and thresholds on the main bars; and the kinds `Order`, `Input` and `Space`. It proposes; the designer accepts. The Bond never edits a pack silently.

### 7.6 Why no tier is Turing-complete

| Tier | What kind of language | Why that matters |
|---|---|---|
| 0 | constants | nothing to analyse |
| 1 | a finite choice among compiled programs | tested before ship |
| 2 | guarded transitions with no loops | cost and end are known before running |
| 3 | sv's rule language: layered, no recursion, depth 3 at most | always ends, and order does not matter |

This is on purpose. For a Turing-complete rule language, "will this rule set ever stop?" and almost every other useful question cannot be answered by any program (the halting problem, Rice's theorem). Staying below that line is what lets us put a ceiling on cost and check a rule before it runs.

---

## 8. Who is "he", where is "there"

Needle never sees slots. It emits symbols. The Bond turns symbols into slots.

- **Context snapshot.** When a sentence is submitted, the game fills a small blittable `BondContext` for that ticket: speaker, speaker's target, aimed-at unit, selection, cursor position, current area, held weapon, last attacker. Plain columns, owned by the game or Gi.
- **Symbols.** `Who`: `me`, `my_target`, `aimed`, `selection`, `last_attacker`, `allies`, `enemies`, `everyone`, `named`. `Where`: `cursor`, `my_place`, `target_place`, `named`. "This weapon" is the held weapon. "This area" is the current area.
- **Names.** `named` comes with a short text slot. Resolve in three steps: exact match on the hashed name; an alias from `words.bond.json`; the nearest embedding with a margin (only if the model file has the head, **VERIFY**). Two close matches means ask "which one?", never guess.
- **Stale and reused slots.** Keep (slot, generation). A command older than its verb's maximum age is dropped. sv already drops records to dead targets.
- **Sets.** An sv chunk is 64 rows, so a set of units is one 64-bit mask per chunk. A million units is 15,625 masks, 125 KB. AND, OR and NOT of sets are one pass over that.
- **Do not scan a million units to find "everyone below 20% health".** Send to the class and let a gate test `self.Health` in the kernel, in parallel. Selection by condition belongs in rules.
- **Reaching many units, cheapest first.** (a) A rule keyed on something the units already have (a template, a card): nothing to send per unit. Switching such a rule for a whole class in one write needs a class-level value (**VERIFY**); without it, one record per unit, once. (b) Records in slot order: sv's fastest load shape; a million cost about what sv's load B costs, or spread them over frames. (c) One stat op per unit: only for small sets.

---

## 9. Time and combos (tl)

- **The Bond has no clock.** `seconds` is turned into frames by tl. A timed effect is a tl clip. At its end the outbox sends the revoke, as it does for poison in NorthStar3.
- **A lasting effect with its own data is a status entity driven by a timeline.** sv and tl already work this way. The Bond only spawns it from words. Because the status lives in sv, rewind and digest cover it. The Bond keeps no second copy, only an index it can rebuild.
- **Mass timed effects** should be one rule with one clip, not a million status entities.
- **Combos.** "Jump while sliding" is an edge plus a level (6.4). "A then B within 0.3 s" is a sequence with a window. Sequences of inputs with bounded windows are regular expressions, so they compile to a small state machine. The state is one integer per unit in an intrinsic lane. The window is a tl clip that resets it. One table lookup per input event.
- **Latency.** Rule reactions land next frame, and chains stop at 3. Budget each chain: input, activate, clip start should be two frames or less.

---

## 10. Space (Gi)

- **Orders** ("go there") are `SpaceRequest` ops handed to Gi with a place: the cursor point, a unit, a named area. The Bond has no geometry.
- **Facts** ("is in this area") are published by Gi into sv as records on area enter and leave (kind `Space`), the same way tl's outbox publishes time. sv keeps them as a counter with an event. Then "in area" is a normal level that any rule or reactor can test. It costs work only when a unit crosses a border, not every frame.
- **Named areas** come from Gi's table into `words.bond.json`, or into a generated enum when there are few.

---

## 11. Control: how you stay in charge

**11.1 The manifest.** `speak.bond.json` is the one place that says what can be spoken, by whom, and how far it can go. If a thing is not in it, there is no code path to it. Not everything needs to be there. Start with a handful of verbs. Shape only:

```json
{"schema":1,"rows":[
 {"verb":"change_stat","stat":"MoveSpeed","how":["percent_more","percent_less"],"min":-5000,"max":5000,
  "max_seconds":120,"risk":"medium","who":["me","my_target","selection"],"issuers":["designer","dev"]},
 {"verb":"grant","what":"Invisible","on":"GrantInvisible","off":"RevokeInvisible","max_seconds":30,
  "risk":"low","issuers":["player","dev"],"check":{"level":"Invisible"}},
 {"verb":"order","what":"shoot","needs":"target","risk":"low","issuers":["player","dev"]},
 {"trigger":"is_hit","event":"Hit"},
 {"trigger":"health_low","event":"LowHealth"}
]}
```

**11.2 Who may say what.** Every command has an issuer: designer, dev, player, npc, script, remote. Each issuer class loads its own tool set, so a player's grammar does not even contain dev verbs. Admit checks the issuer's mask again anyway.

**11.3 Risk classes.**

| Class | Examples | What it needs |
|---|---|---|
| read | questions | anything above refusal |
| low | a grant on yourself, orders | confidence above the low threshold |
| medium | a stat change, a grant on someone else | confidence above the medium threshold, inside limits |
| high | many units, kill, spawn, a new rule | the read-back, then an explicit "confirm" |

Thresholds come from measurement (13.3), never from a guess. Keep Needle's own `RefuseBelow` low and let the Bond apply the per-class thresholds, because only the Bond knows the risk of a verb. A refused reply still carries its calls, so the Bond can show "did you mean … ?" and wait for "confirm".

**11.4 Modes.** Off. Shadow: decode and log, apply nothing (this collects real sentences safely). Suggest: show the read-back, apply on confirm. Auto: apply by risk class.

**11.5 Limits.** Per verb: least and most amount, most seconds, most units. Per issuer: commands per second. Per frame: the Bond's share of the record arena. All are table constants (law 7).

**11.6 Undo.** "Undo" revokes the grants of the last command. Instant effects (damage, a kill) cannot be revoked. They can only be rewound while the frame is still in sv's ring (64 frames by default). This is why instant verbs sit in a higher risk class than grants.

**11.7 Stop switches.** One flag stops Admit. Another revokes every grant of one issuer.

**11.8 Check after.** A verb may name a value or event to look at one or two frames later. The Bond then reports "done" or "refused by a rule", using the same reads the game uses.

**11.9 Trace.** `bond trace` joins the sentence to `sv trace`. Illustrative, at 60 frames per second:

```
f1200  say    "give Lyra twenty percent more speed for ten seconds"      ticket 41  issuer dev
f1218  call   change_stat who=named "Lyra" stat=MoveSpeed how=percent_more amount=20 seconds=10   confidence 0.93
f1218  admit  risk medium ok · Lyra -> slot 64 · +2000 bp inside [-5000, 5000]
f1218  ops    StatAdd slot 64 MoveSpeed Additive 2000 source g17
              ClipStart expire g17 after 600 frames
f1218  sv     Stats: MoveSpeed 500 -> 600
f1818  ops    StatRemoveSource slot 64 g17        (tl clip end)
f1818  sv     Stats: MoveSpeed 600 -> 500
```

---

## 12. Performance

### 12.1 The one rule

**Language is paid for once per sentence. Never per entity. Never per frame.**

A sentence is compiled into data (ops, a switch, a reactor row, pack rows). After that, the work is sv's.

### 12.2 Cost model

```
per sentence   Needle: prefill of the query, then decode of the real choices      off the sim thread
               Bond:   Admit over the fields, Lower over the ops
per frame      Bond:   constant when idle + ops this frame + edges this frame (only while reactors are armed)
               sv:     unchanged
```

Nothing the Bond adds grows with the number of entities. To change m cells, any system must write m cells. Here those writes are sv records, so the order of growth is the lowest possible, and the constants are the ones sv already measured.

### 12.3 Targets (measure, then pin)

| Path | Target | Basis |
|---|---|---|
| Bond idle, per frame | under 1 µs, 0 B | two ring checks |
| Admit and Lower, per command | under 5 µs, 0 B | array lookups; the command is already a struct |
| Apply, per record | sv's own `Send` cost | |
| Reactor, per edge that has one | under 100 ns | a bit test and a few reads |
| A command on 1,000,000 units, by records | about sv's load B (7.66 ms measured), or spread over frames | sv bench |
| sv frame p99 while Needle decodes | still inside the 8.3 ms gate | must be measured (12.5) |

Inference time itself is Needle's number. Read p50 and p95 from `NeedleTelemetry`.

### 12.4 Design rules for speed

1. **Typed sink only at run time.** No JSON, no strings.
2. **Stateless sessions with a primed prefix made at build time.** Each command pays only for its own words.
3. **`JumpForward` on.** Commands are mostly enums, so most output tokens are forced by the grammar and skip the model. The model is asked only at real choices: which verb, which enum value, the digits.
4. **Small tool sets.** About eight tools per family in the prompt. The schema plus a 512-byte query must fit the 2,048-token context. Route to a family first (**VERIFY** the typed path with top-K; otherwise route by `Embed` or a one-field router call).
5. **Records in slot order.** sv's chunk-ordered load is 2.3 times faster than random (7.66 ms against 17.64 ms).
6. **Bulk emission from jobs through `Sender(i)`.** The Bond owns one writer index.
7. **Dense arrays indexed by enum** for every table. Hashed names built at build time.
8. **Batch** NPC and tool sentences (`MaxBatchSize`, up to 16).
9. **Separate cores.** Needle and Whistle threads below normal priority on their own cores (`ThreadPolicy.Game`, `WithCpus`). sv workers keep theirs.

### 12.5 The risk to measure: memory bandwidth

sv's Seal, Log and Send are bound by memory bandwidth. Inference streams weights and is memory-heavy too. Running both can slow sv even on separate cores. Benchmark sv load B with Needle idle, with Needle decoding, and with Whistle encoding. If p99 breaks the gate: tighter `FrameBudget` slices, fewer Needle threads, or run Needle in another process through `SharedChannel` (the same lock-free layout over a memory-mapped file). That also isolates crashes.

### 12.6 Memory

Journal: 32 bytes per op. Context: about 100 bytes per waiting ticket. Reactor: about 64 bytes. Name table: about 16 bytes per name, plus optional int8 embeddings. A reply is about 5 KB and is copied once per sentence.

---

## 13. Proof

### 13.1 What can be proven and what cannot

Proven, with a machine check: the boundary. The model's output cannot break determinism, validity, limits, cost ceilings, termination or reversibility.

Not provable by anyone: that the command is what the speaker meant. That is measured (13.3), and for high risk a person confirms the read-back. The read-back is exact, so the person checks meaning and the machine checks everything else.

### 13.2 Claims

| # | Claim | Why it holds | Machine check |
|---|---|---|---|
| P1 | **Replay.** sv state depends only on the start state, the game's inputs and the journal. The model is not in the formula. | `Step` is a pure function of state and canonical input. The Bond adds input only through the journal, in a fixed order. Induction over frames. | Record a session. Replay the journal with Needle switched off. Equal digest every frame. |
| P2 | **Vocabulary.** Every command the decoder can emit is in the generated language. | The mask allows only tokens the grammar accepts. With stack depth 16 at most and bounded lengths, the language is finite. | Random-logit fuzz: replace the model's logits with noise; every output must bind. This holds for any model, even a hostile one. Lower re-checks every range anyway. |
| P3 | **Total lowering.** Any command value, even random bytes, is either rejected with a reason or lowered to ops inside the limits. | A generated switch with a default reject. Every amount passes clamp-or-reject. | Fuzz the raw bytes of the command struct. Generated Lower equals the slow reference Lower, op for op. |
| P4 | **Cost ceiling.** Bond time per frame is at most a + Q·(b + c·B). Q is the cap on commands per frame, B the cap on ops per command. | Both caps are table constants. No loop without a static bound. | Benchmarks with pins. 0 B allocation test. |
| P5 | **Termination.** Every chain a command starts ends within the depth cap. | sv rules are layered and cut at depth 3. Reactors are admitted only if they cannot loop, and are depth-capped too. | Cycle tests, chain-cap test, fuzz of reactor sets. |
| P6 | **Grants reverse exactly.** | A stat is a function of its base and the current set of ops, so removing a source restores it. A flag is a counter in the integers: +1 then −1 is 0. | Apply, revoke: the digest equals the run that never applied. |
| P7 | **Default deny.** There is no path from an unlisted verb, or an out-of-range value, to an sv call. | Lower has cases only for manifest rows. | Static scan of the generated code, plus fuzz. |
| P8 | **Schedule freedom.** Digests do not depend on inference timing, Needle's SIMD tier, thread counts, or sv's worker and storage choices. | P1, plus sv's own scheduling property. | sv's matrix (workers 1/2/4/7/11, parts 16/64, Shared and Dense, ISA modes) with the Bond active; Needle forced to scalar and to its best tier. |
| P9 | **Tier equivalence.** A reactor and its baked rows agree. The live interpreter and the compiled kernels agree. | Same meaning by construction; sv's oracle. | Digest-equal on recorded sessions. sv's differential suite on generated rules. |
| P10 | **Rewind.** `Rewind` then re-applying the journal equals the straight run. | P1. Bond state is the journal plus sv state. | sv's rewind harness, with Bond ops added. |

A caveat on P6: clamps break reversal. A +50 that hits a ceiling cannot be undone by −50. So a grant is never a value change. Damage and healing are instant verbs, and they are not grants.

### 13.3 Measuring meaning

- **Golden sets** per verb: sentences with the expected command. The generator can list every valid command; a large model writes many ways to say each one, offline; a person reviews a sample.
- **Numbers:** exact-command match; wrong-and-accepted rate per risk class; refusal rate; how well confidence matches correctness.
- **Thresholds:** for each risk class, pick the confidence at which wrong-and-accepted is under its limit. To claim "under 1%" with 95% confidence you need about 300 accepted test sentences with zero errors (the rule of three). So each class needs a set at least that large.
- **Same meaning, same bytes:** different wordings of one intent must lower to byte-equal ops. Changing only the context must change only the resolved slots.
- **Pins:** accuracy numbers are pinned like digests and do not move without a decision. A new model file or a new manifest reruns the sets.
- **Shadow mode** collects real sentences without applying anything.

### 13.4 The theory, in one table

| Thing | What kind of object | What that buys |
|---|---|---|
| Tool-call text | a regular language (the stack is bounded at 16, lengths are bounded) | checked in one pass; token masks cached per state; forced runs skip the model |
| Command | a finite data type (enums, bounded numbers, short text) | Lower can be total; fuzzing covers the space |
| Condition | integer comparisons joined by AND, no quantifiers | "can this ever be true?", "does A imply B?", "can A and B both hold?" are decidable, and at this size instant |
| Trigger, combo | a regular expression over events with bounded windows, so a state machine | one integer of state; one lookup per event |
| Reactor | one guarded transition, no loops | cost and end known before running |
| Rule set | layered, no recursion, depth 3 at most | always ends in a fixed number of passes |
| Frame | a pure function; inputs are summed (order does not matter), then clamped once | the same result on any schedule; rewind; replay |
| The whole language | below Turing-complete, on purpose | no halting problem; limits are checked before running |

### 13.5 The proof stack (a copy of sv's)

- **Laws:** each layer alone against its slow form.
- **Differential:** generated Lower against reference Lower; reactor against baked rows.
- **Scheduling:** sv's matrix with the Bond active; Needle tiers.
- **Fuzzing:** random logits, raw command bytes, random manifests, random reactor sets, rewind and replay.
- **Red team:** hostile sentences and hostile contexts; every finding kept as a test.
- **Pins:** digests of recorded sessions, and accuracy numbers.
- **Unity:** Burst paths equal .NET, in the editor and in a player.

---

## 14. The designer's workflow

1. Say or type the rule, in the editor window or with `bond say "…" --pack <folder>`.
2. Needle fills the flat rule calls. The context fills "this" and "he".
3. The read-back appears in exact words. Open points are shown as choices.
4. Static checks on the conditions: never true; always true; already covered by rule N; clashes with rule M (the same value, opposite directions, and both conditions can hold).
5. The tier is shown: "a switch exists", "reactor now", or "needs pack rows".
6. For pack rows: elaborate, run `PackCompiler.Compile`, show diagnostics in plain words.
7. Scenarios are generated at the edge of every number and run in the reference interpreter. On a failure, `sv trace` shows why.
8. Approve. The rows are written through `PackWriter` with their origin. Normal review and CI follow.

Authoring uses a stateful session, so it can ask follow-up questions. It is not on a frame budget, so it may also use a bigger model. Everything after the command is the same, and trusts no model.

Later: **spoken invariants.** "Health is never below zero" and "no unit is invisible and targetable at once" use the same condition form. The fuzzer and the reference interpreter search for a frame where one breaks, and `sv trace` shows the counterexample.

---

## 15. Build plan

Each phase ends with something that runs, and adds its tests to one script (`bash eng/bond-verify.sh`, the same habit as `v3-verify.sh`).

| Phase | Build | Exit gate |
|---|---|---|
| 0 Read and decide | Answer the VERIFY list in the repos. Write `contract/BOND-v0.md`: laws, op layout, journal order, reserved kinds, names. | Every VERIFY item has a written answer. |
| 1 First wire | Manifest reader; generator for one family (hit, heal, change_stat, grant, read_value); glue; Drain, Admit, Lower, Journal, Apply on the .NET host with the Hello pack; the exact-command door. No change to either library. | A typed sentence and the same thing done by direct `Send` and `Modify` give equal digests every frame. Journal replay with Needle off gives equal digests. 0 B on warm frames. |
| 2 Grants and time | Grant ids as stat sources; flag counters; status entities with tl clips; revoke; undo; the Bond side of `Rewind`. | Apply then revoke equals never applied (digest). Rewind and re-apply equals the straight run. Expiry on the exact frame tl gives. sv's worker and storage matrix stays equal with the Bond active. |
| 3 Who, where, control | Context snapshots; `Who` and `Where`; name table; ask-back; issuers; risk classes; confirm; limits; modes; `bond trace`. | Raw-byte fuzz of commands: no crash, no op outside limits. First red-team list (50 or more hostile sentences) contained. Trace links sentence, command, ops and `sv trace`. |
| 4 Speech quality | Golden sets, paraphrases, thresholds, pins, shadow mode; the voice path, with keyword bias from the tool enums. Starts small in phase 1 and grows. | Per risk class: wrong-and-accepted under its limit, with the sample size stated. Numbers pinned. |
| 5 Designer rules | Rule family; read-back; elaboration to pack rows; static checks; generated scenarios; origin records; `bond say`; editor window. | Both sentences from section 6 go from words to compiled rules with passing scenarios. Rows to read-back to rows is stable. |
| 6 Reactors and live rules | Reactor table; safe-pair matrix; Observe firing; chain cap; `bond bake`; live tier 3 in dev. | Reactor and baked rows digest-equal on 30 or more recorded sessions. Chain cap holds under fuzz. |
| 7 Unity | Systems and their order; Burst-safe paths; components; the Needle Playground sample driving an sv world; player smoke. | Unity digests equal .NET for the same journal at 1 and 11 workers. 0 B on the main thread. |
| 8 Scale and network | Coexistence benchmark; core split; out-of-process option; mass commands; op replication; late ops. | sv load B p99 inside the gate while Needle decodes. Two machines, one runs the model, digests equal. |

---

## 16. VERIFY list, and traps

Answer these in phase 0. Each has a fallback, so none of them blocks the plan.

**sv**

| # | Question | If the answer is no |
|---|---|---|
| S1 | Can a card be granted or revoked at run time, as logged input? | Use a flag: an intrinsic counter fed by a channel, and gate rules on `self.Flag > 0`. |
| S2 | Are stat ops, spawns and kills in the input log, and replayed by `Resolve`? | The Bond journal re-applies them after a game-driven `Rewind`. Do not use `Resolve` across them. |
| S3 | How does a record lower an intrinsic: a subtract flow from a second channel, or negative amounts? | Paired channels (`Grant…`, `Revoke…`). |
| S4 | Can `when` compare a value with another value, or with a percent of one, outside events? | Switches use fixed thresholds. A variable threshold needs an event row (tier 3) or a reactor (tier 2). |
| S5 | Can the host set origin and depth on records it sends (`EffectKey.Pack` has both)? | The Bond counts reactor depth in the journal. |
| S6 | Is there a value shared by a whole template or the whole world that rules can read? | Switching a rule for a class costs one record per unit, once. |
| S7 | Bulk read of a lane per chunk, and "template of this slot"? | Selectors use `Read` per unit (fine for small sets). Big sets go through rules. |
| S8 | May jobs call `Read` and `Level` after `Step`? | Observe stays on the main thread. |
| S9 | Unity's `ISvWorld`, as listed, has no `Events`, `Rewind`, `Late` or `Sender`. Are they on `SvWorld<T>`? | Reactors poll `Level` for watched pairs only. Ask for `Events`. |
| S10 | Width and free range of stat-op source ids? | Reserve a range for grant ids. |
| S11 | Does a slot have a generation the host can read? | The Bond keeps its own. |
| S12 | Does `PackReader` ignore extra files in the pack folder? | Keep the two Bond files in a sibling folder. |
| S13 | Can `Sv.Rules` (the compiler) run inside a dev player? | Live tier 3 is editor-only. |

**Needle**

| # | Question | If the answer is no |
|---|---|---|
| N1 | Layout and size of the generated command union? How many fit in the 1,024-byte reply? | If fields are laid end to end: more, smaller families; or ask for an overlapping layout. |
| N2 | Does the typed path work with the top-K shortlist? (The samples set `RetrievalTopK` to the tool count.) | Route first, by `Embed` or a one-field router call, then run the family. |
| N3 | Can one host serve several tool sets on one model and one thread? | One `NeedleSession` per family on a Bond-owned inference thread, sharing one `Model`. |
| N4 | Are several calls in one reply kept in order? How many are reliable? | One clause per sentence in the rule builder. |
| N5 | How big can an enum be before the prompt is too long? Is there a grammar-only enum? | Names go through text slots and the name table. |
| N6 | Does `needle3.cact` have the embedding head? | Exact and alias matching only. |
| N7 | Which languages do Needle 3 and Whistle handle well? | Choose the launch languages; one golden set per language. |
| N8 | Is there a way to drive the decoder with test logits? | Add a test seam. Until then, fuzz with random queries. |
| N9 | Confidence per call, not only per reply? | One reply-level gate for all its calls. It is already the conservative minimum. |

**tl and Gi**

| # | Question |
|---|---|
| T1 | The glue call to start and stop a clip with a run-time duration and target, and how a clip end becomes a record. |
| T2 | How tl outbox records behave under `Resolve()`. Reactors copy that answer. |
| G1 | How Gi publishes enter and leave for an area, and its request format for "move to". |

**Traps already visible in the briefs**

- Both libraries define a type named `HostOptions` (`Sv.Host` and `Needle`). Glue must use full names.
- sv's `Spawn` takes the template index. Scenarios and the reference interpreter take the id. The generator always goes through names and emits both.
- `FrameLoop.Send` is single-threaded per frame. The Bond applies on the main thread or through its own writer.
- `Send` returns false for amount 0, for hits of 0 or less, and for a full arena. The Bond never emits a zero amount and checks room first (law 8).
- `ToolSession.Open<T>` is .NET 7 and later only. In Unity, use `StartTyped` with `Commands.Schema`.
- The rewind ring is 64 frames by default. "Undo by rewind" is short-lived; undo by revoke is not.

---

## 17. Risks and honest limits

- **A small model will misread long or unusual sentences.** The answer is flat verbs, read-back, asking back, golden sets and thresholds. It is not a bigger prompt.
- **Inference takes many frames.** Commands land when they arrive. That is fine for orders and for design work. It is wrong for anything that must react inside a frame. Those things are rules, and rules run in sv.
- **One-frame reaction delay and depth 3** are sv's contract. The Bond inherits both.
- **Reactors and `Resolve()`** do not mix (7.2).
- **Memory bandwidth** is shared by inference and the sim (12.5). This is the main performance unknown.
- **Hard sizes to design around:** 2,048-token context, 512-byte query, 1,024-byte reply, 256 kinds and 256 channels, 22-bit slots.
- **Platform.** The working set today is the overlap of both briefs: Unity 7000.0.0a16, CoreCLR, a Linux player.
- **The pack grows** (kit rows, grant and revoke channels). Keep the manifest small. Not everything needs to be speakable.

---

## 18. Where this goes

You asked what the best version of this is. It is this:

- **Say, try, keep, bake.** A rule is spoken in play mode, runs next frame as a reactor, and ships as a compiled kernel after a digest test.
- **One boundary, any mind.** A designer, a player's voice, a console, a UI button, a scripted director, many NPCs through batched sessions, a larger model offline. All produce the same commands, and none is trusted.
- **A session is a pack hash plus a journal.** A few kilobytes reproduce a million-entity run bit for bit, including everything that was said.
- **Questions get exact answers.** "Why did he die?" is `sv trace` filtered by entity and frame, put into words.
- **Spoken invariants.** "Health is never below zero" becomes a property the fuzzer attacks.

What it will not be: a model that makes up game logic sixty times a second for a million units. Language sets things up. Kernels run them. That split is why it can be both flexible and fast.
