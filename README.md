# Bond.Core: the hard part of the Needle + sv bond

This is the core of the plan in `NEEDLE-SV-BOND-PLAN.md`, written out as real code and tested. It is the part I judged an AI agent would most likely get subtly wrong: the deterministic middle between "a typed command" and "what sv is asked to do", with rewind, replay, expiry, reactors and limits.

The second part (section 3b, and the second table of section 4) is the road of a spoken rule: clauses become a checked rule, the rule is read back as exact text, test cases are made from it, and a loop check says ahead of time whether rules can feed each other.

**Status, plainly**

- It compiles for `netstandard2.1` and `net10.0`, C# 9, warnings as errors, no dependencies.
- 84 tests, 4,757,378 checks, all green (2026-12-24, Bond.Bind.Tests adds 14 tests, 15,254 checks), on the normal build and again on the portable code paths that the `netstandard2.1` build uses.
- I broke the code on purpose in 45 different ways. The tests caught 45 of 45 (section 6).
- `Bond.Core` references neither sv nor Needle by design (law 1 of the plan), which is why it can be built and tested alone.
- **Against the real libraries (in .NET only).** `src/Sv.Bond` (sinks and bridges for sv, tl, grid-influence, sa and py), `src/Bond.Gen` (the generator and the cause verifier) and `tests/Bond.Integration.Tests` (167 tests) run against sibling checkouts of `sv`, `tl`, `grid-influence`, `sa`, `needle-cs` and `py`. Two of them tie the .NET run to the rest: `SynergyFrameTests` runs 4,096 units through sv, tl, Gi, SA and Bond in one `BondSession` frame with 0 B warm allocation, rewinds 30 frames to the same state in every library, and prints where the frame time goes (`BondSession.Times`); `UnitySmokeParityTests` plays the sv playground's smoke script in plain .NET, with the Unity package's generated tables, and must print the Unity Editor's `BOND_SV_SMOKE` line. `bash eng/bond-verify.sh integration` runs them against the commits pinned in `eng/siblings.lock`, and it stops if a sibling is missing, dirty or at a different commit. The tl bridge (`TlBridgeState`) raises a `clip NAME starts` or `ends` edge for every timeline id, ticks timelines that feed kinds through tl's `KindStore`, reads them through `PlaybackTable.SystemView` so tl's horizon fast path stays on, and rewinds exactly with tl's `PlaybackTable.Save/Restore` (one native `PlaybackImage` per frame in its window, kind rows, pulses and request queues included). `TlBridgeState` is `IDisposable` and frees those images.
- **Set it up in Unity, step by step:** [the Influence playground](packages/com.bond.unity/README.md#the-influence-playground-a-tl-timeline-leads-a-gi-crowd) (a Tl timeline leads a Gi crowd, built from empty) and [the sv playground](packages/com.bond.unity/README.md#the-sv-playground-bond-on-the-real-lego-pack-for-designers).
- **In Unity.** `packages/com.bond.unity` runs the core under Entities and Burst in a playground scene with a HUD (see its README). Its EditMode and PlayMode tests run in Unity 7000.0.0a22 on Linux and Windows on every push (`.github/workflows`, `eng/unity-gate.py`); on 2026-12-19 that was 83 of 83 EditMode and 14 of 15 PlayMode (1 skipped). Linux players built with CoreCLR and with IL2CPP run the same 600-frame script with Burst on, and give the same state hash as the Editor (see "Player build" in the package README). With sv's Unity packages installed, the package also drives the **real sv world**: Bond applies before sv's `SvStepSystem` and observes after it, and a designer playground on the Lego pack lets a designer say commands, type rules as exact text or words, arm the pack's rules, confirm, and rewind. **To try it, open `unity/BondPlayground` in Unity 7000.0.0a22**: it fetches sv, tl, Gi and SA from GitHub at the commits in its `Packages/manifest.json` (these are the Unity packages' commits and can differ from the .NET checkouts pinned in `eng/siblings.lock`), and its `Assets/BondSvPlayground/Designer Guide.md` says what to change where (the cast, speed, history, colours live in two settings assets). In Unity, tl is wired: `play_tl` and `WHEN clip NAME starts` play and hear an object's own timelines by name when it has a **Bond Unit** (package README, "Rules play your own timelines"). Gi and SA reach the scene too: `place_aura` goes on its target and, with a **Bond Gi Aura** in the SubScene, writes into the scene's own Gi field (package README, "Auras in the scene's Gi field"); `play_motion` plays a Bond Unit's own SA character ("play_motion plays your own SA character"), and `undo`, `stop_motion` and `remove_aura` take them back. Without those scene parts they run in bond's own bridge worlds and still rewind exactly. With py installed (`bash eng/py-unity.sh`) and a *Physics Stage* set, the playground runs py physics too (`launch`, `shove`, `phase`, `slow_time`, `teleport`, touch and trigger rules). Windows and macOS players have not been built. The open work for designers is tracked in issue #41.
- **Needle into Bond.** A recorded Needle reply (a `ChannelReply` filled the way `NeedleHost` fills it) goes through generated dispatch, the confidence gate, read-back and Confirm into the input journal and onto the sv unit (`NeedleReplyConfirmTests`). When `../needle-cs/ref/hf/needle3.cact` is present, the same test runs the real Needle 3 model. The old uncompiled `glue/SvNeedleGlue.example.cs` was deleted (#6): its sv half is `src/Sv.Bond`, its Needle half is these tests. Open work is tracked in the GitHub issues of this repo.
- **Two spoken schemas, one sink.** The generator writes the player tools on the pack's `commandInterface` (`ISayCommands` by default; the Lego test pack's is `IBondGeneratedCommands`, schema `BondGeneratedCommands.Schema`) and, with `includeRuleVerbs`, the ten `rule_*` authoring tools on their own interface, named with `Rule` before `Commands` (`ISayRuleCommands`, `IBondGeneratedRuleCommands` with schema `BondGeneratedRuleCommands.Schema`). `BondSaySink` implements both. A player's session is opened on the player schema and never sees `rule_*` tools; a designer's session is opened on the rule schema (#11). Open the player session with `RetrievalTopK = BondGeneratedCommands.ToolCount`: Needle's default shortlist of 5 dropped the right verb on 10 of 18 test sentences of the Lego pack, and a typed `NeedleHost` refuses a shortlist. The player tools are the pack's spoken verbs only. A verb with `"spoken": false` is left out of them and keeps its id, its HUD button, its rule name and its clips; `maxSpokenVerbs` makes the generator refuse a larger spoken set before Needle sees it. The Lego pack speaks 11 verbs, whose tools prime 829 tokens of Needle's 2,048, and Needle 3 picks the right verb on 16 of 18 with needle-cs f344880 (`LegoPlayerSchemaAtFullRetrievalPicksTheRightVerb`). All 25 player verbs would prime 2,132 tokens, and even with a 3,072-token context only 7 of 18 verbs came out right (#82). `BothLegoSchemasLeaveRoomInNeedlesContextForTheLongestQueryAndFullBudgets` checks that both schemas still fit a 512-byte sentence with the full reasoning and call budgets. Target and `who` arguments carry `[Arg(Inferred = true)]`, so Needle's argument repair leaves them to bond's spoken-target correction. Targets are weaker: a named unit usually becomes `my_target`, and head confidence does not separate those calls from right ones, so the Lego pack keeps `askAt[Low] = 3000` and the read-back catches a wrong target (numbers in #11; the wording work is #12).
- **Rules as pack rows, and in words.** `src/Bond.Gen/BondRuleRows.cs` reads a pack's `rules.bond.json`: each row says what the exact text says, as JSON fields, and is built through the same `RuleDraft` as Needle's rule tools, so a row, its text and its tool calls give the same `RuleForm.Hash` and arm the same reactor (`RuleRowsTests`, and `RuleScenarioRunnerTests` plays the rows' generated cases in sv). `BondRuleRows.Write` turns an armed rule back into a row. `src/Bond.Author/RuleWords.cs` is the friendlier wording a player reads next to the exact text ("When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames."); it parses through the exact text, so the two cannot mean different things.
- **Rules baked into sv rows (tier 3, #13).** `src/Bond.Gen/BondBake.cs` turns a reactor rule into an sv edge row, so sv runs it compiled with no Bond in the loop:
  - an event edge becomes `layer: edge`;
  - the conditions become sv `when` expressions with the same integer math ("Health > 5% of MaxHealth" becomes `Health * 20 > 1 * MaxHealth`);
  - a Send verb aimed at the unit becomes an `emit`.

  Rules an sv row cannot say are refused, with the reason in words:
  - input, clip, area, touch and trigger triggers (sv rows have no edge for them);
  - grants such as `boost_power` (a row only sends records, so the pack would need a card or a channel);
  - `once`, `while`, `for` a unit or a template, and effects on the other unit.

  Each baked rule carries notes. One names the sv rules that can tell the row's record (from the unit, Triggered) from the reactor's (from Bond, Direct). Another says when Bond's loop check cannot prove that its depth cap never cuts the rule.

  `bash eng/bake-lego.sh` (Bond.Gen `--bake`) writes a copy of sv's Lego pack with the rows added, to `tests/Sv.Kernels.LegoBaked/pack`; the Bond never edits the sv pack itself. Of the Lego presets, `second_wind` bakes; the six `boost_power` and input rules are refused.

  `BakeTests` plays one 160-frame recorded session (hits, stuns, a death, ticks, and a unit made low and stunned on the same frame) twice: once with the five baked rules as reactors on sv's Lego kernels, once with the rows compiled into their own kernels. The sv digest is equal on every frame: 28 reactor fires, none cut, and each rule alone changes sv. Two mutations make the digests differ: a ratio moved from 1/20 to 1/19 (at frame 51), and a dropped `not` (at frame 21).

  sv's reference interpreter agrees too since sv 13f1462 (IAFahim/sv#143): an edge reads every event's new level, even one that sv updates after the trigger on the same frame.

Use `../sa` for [SA](https://github.com/IAFahim/sa). The integration gate and performance harness also recognize an existing `../sa-motion` when `../sa` is absent. The checkout supplies both SA.Animation and its SA.Motion dependency.

Run `bash tools/sync-unity.sh --check` to verify the shared source copies, glue, assembly settings and GUIDs. The [Unity package guide](packages/com.bond.unity/README.md#combined-sibling-checkouts) covers local sibling paths and optional playground packages.

## 1. What is in the folder

| Path | Lines | What it is |
|---|---|---|
| `src/Bond.Core/Types.cs` | 526 | ops, commands, context, verb table, config, edges, reactor definitions, the seams to the host |
| `src/Bond.Core/BondLoop.cs` | 1,622 | the Bond itself: Admit (check, resolve, lower), Confirm, Apply, Observe (reactors), Rewind |
| `src/Bond.Core/Journal.cs` | 299 | the frame-indexed log of ops, in canonical order |
| `src/Bond.Core/Ledger.cs` | 333 | everything that can be taken back; rewindable without a log |
| `src/Bond.Core/Reactors.cs` | 431 | when / if / then as data; exact integer conditions |
| `src/Bond.Core/Rules.cs` | 814 | a rule said clause by clause (`RuleDraft`), the canonical form, the hop and chain tests for loops |
| `src/Bond.Core/RuleText.cs` | 708 | a rule as exact text, both ways: the read-back and the typed door |
| `src/Bond.Core/ChunkMask.cs` | 362 | sets of entities as one 64-bit word per sv chunk; a counted mask pool |
| `src/Bond.Core/SpokenTargets.cs` | 122 | a unit the sentence names, used when the model said only `my_target` (#12) |
| `src/Bond.Core/NameTable.cs` | 129 | spoken names to slots; says "ambiguous" instead of guessing |
| `src/Bond.Core/Primitives.cs` | 241 | memory, bits, hashes, and the one place floats become integers |
| `src/Bond.Author/Conditions.cs` | 372 | static checks on rule conditions (authoring time, managed) |
| `src/Bond.Author/RuleChecks.cs` | 240 | whole rules: can it fire, how two rules relate, test cases on the boundaries |
| `src/Bond.Author/Loops.cs` | 338 | the cause list, and the loop report for a set of rules |
| `src/Bond.Author/RuleWords.cs` | 470 | a friendlier wording of the exact text, both ways, for players to read next to it |
| `tests/Bond.Tests/` | 4,678 | the tests, a toy stand-in for sv (`MiniSv.cs`), a hand-written verb table, cause list and name table (`Rig.cs`), benchmarks |
| `eng/bond-verify.sh` | 94 | one command for everything |
| `eng/make-doc.py` | 61 | rebuilds `BOND-CORE.md`: this guide plus every file, complete, in one document |

```bash
bash eng/bond-verify.sh
```

```bash
bash eng/bond-verify.sh bench
```

```bash
bash eng/bond-verify.sh integration   # also 167 sibling integration tests, 27 Elements tests and the replay sample
```

It ends with `bond-verify: all green`. A failed build stops it; it never runs tests from an old binary.

### Elements

Run the [Elements sample](samples/Elements) with the pinned siblings next to bond.

```bash
dotnet run --project samples/Elements -c Release -- packs/elements 900 60
```

Watch wind drive fire through grass, a wet crate resist ignition, ice thaw and a strike travel along the fence into the pond. The sample prints the state and digest every 60 frames, then rewinds 60 frames and checks every replayed digest.

`Bond.Elements` is optional. It joins sv v4 state, Gi fields and py bodies on bond's frame counter. Heat is a Gi spreading layer that drifts with the wind and stops at wet cells. The [designer guide](docs/ELEMENTS.md) covers pack settings and rewind. The integration gate runs the laws, pinned digest, replay and warm allocation checks. The benchmark reports an empty session and costs per entity at 1,000 and 10,000 things.

## 2. One frame, and one rule

```csharp
uint f = (uint)sv.Frame;

// Commands come in whenever they come in: from Needle, a console, a script, a UI button, the network.
AdmitResult r = bond.Admit(ref command, ref context, issuer, confidenceBp, f);   // check, resolve, lower, journal

bond.Apply(f, ref sink);        // hands the host every op of frame f, in canonical order (before sv.Step)
sv.Step();
bond.Observe(f, edges, count, ref reader);   // reactors see the edges of frame f and schedule ops for f + 1

// Rollback:  sv.Rewind(epoch);  bond.Rewind((uint)sv.Frame);   then run the frames again. Nothing else.
```

The sink receives ops (`Send`, `StatAdd`, `StatRemoveSource`, host-defined kinds) and turns them into `host.Send` and `host.Modify`. The reader answers `Read`, `Level`, `TemplateOf`. Both are struct-constrained generics, so there are no virtual calls and no allocation.

A rule, from Needle's flat calls to a live reactor:

```csharp
RuleDraft draft = default;                                        // one per speaker; it lives across sentences
draft.When(EdgeKind.Input, Hit);                                  // rule_when(is_hit)
draft.IfPercent(Health, Cmp.Lt, 20, MaxHealth);                   // rule_if_value(Health, below, 20, percent_of, MaxHealth)
draft.IfHas(FireSword);                                           // rule_if_has(this_weapon)
draft.Then(Verbs.UnlockXyz);                                      // rule_then(unlock, XYZ)
draft.HoldAs(Hold.Frames, 30);                                    // rule_for(seconds), through tl's frame rate

RuleSet rule;
RuleReason why = draft.Build(ref tables, out rule);               // checked against the verb table, canonical form
RuleText.Write(ref rule.On, buffer, ref names);                   // WHEN input Hit IF FireSword > 0 AND Health < 20% of MaxHealth THEN Xyz for 30 frames
int chain = bond.ChainWith(ref rule.On);                          // -1: it would loop. 1 to MaxDepth: the cap can never cut it.

int id = bond.DefineReactor(ref rule.On);                         // after the person confirmed the read-back
bond.Admit(ref armCommand, ref context, issuer, confidenceBp, f); // arming is a command like any other: limits, undo, rewind
```

## 3. What each piece guarantees

**Journal.** Inside a frame, ops are ordered by the key (issuer, seq, sub). The order never depends on when or in what order ops arrived. A command is stored whole or not at all, and at most once. It keeps a window of frames; ops that leave the window are handed to a log visitor in canonical order (that is the replay file).

**Ledger.** One registry for everything that can be taken back: stat grants (the grant id is the stat-op source id), flags (a counter: +1 now, the count back at close), host grants, armed reactors. A closed grant keeps the frame it closed at. So a rewind is exact with no log: born at or after the frame means delete, closed at or after the frame means live again.

**Lowering (in `BondLoop.Build`).** Table-driven recipes. One function serves commands and reactor effects, so both pass the same limits. Every amount is clamped or rejected, every duration is bounded, and a grant that cannot be tracked is dropped together with its effect.

**Admit.** Default deny: unknown verb, unknown issuer, issuer class not allowed, who-symbol not allowed, no target, ambiguous name, too many targets, stale, out of range, rate limit, confidence. Three outcomes: accepted, needs confirm, rejected with a reason. "Confirm" applies exactly the ops that were lowered when the command was read back.

**Reactors.** A start edge, a class, up to 4 conditions and up to 4 effects. Held reactors also listen for the matching end edge. An effect is a verb, so a reactor can never do what the verb table does not allow. Arming a reactor is a grant: it can expire, be undone, and it rewinds. Conditions are exact 64-bit integer math (checked against BigInteger).

**Edges.** Sort and validate edges by `(Slot, Kind, Id, Other)`. Exact ties keep their insertion order.

**Depth cap.** A reactor op marks the slot it lands on for a few frames; an edge on a marked slot inherits the depth; at depth 3 the fire is cut. The marks are read from the journal of reactor ops, which is kept for the whole rewind window, so the cap is exact under rewind.

**Masks.** A command on a big set is one op with a mask id, expanded at apply in ascending slot order (sv's fastest load shape). It counts its targets against the frame budget.

**Conditions (authoring).** "Can this ever be true", "does rule A cover rule B", "can both fire". Exact where it answers, with a real witness on yes; `Unknown` when a hostile input would need a very long search. Never a wrong yes or no (section 4).

## 3b. The road of a spoken rule

**Rule builder (`Rules.cs`, `RuleDraft`).** Needle's flat rule calls land on a draft, one clause at a time, in any order, across sentences. `Build` checks every effect against the verb table (the same checks a fire makes later), turns "for N frames", "once" and "while" into data, and writes the canonical form. "While" arms one held reactor for both edges. The start opens grants and the end closes only grants from that arm and triggering slot. `Open` says what the sentences left open (who, how long). `UndoLast` is "no, not that". The draft is a plain value; nothing goes live until the definition is armed through `Admit`.

**Canonical form (`RuleForm.Canonical`).** The same rule said in another order, with 20/100 for 1/5, or with "at least 1" for "above 0", comes out as the same bytes and the same hash. So "you already have this rule" is a lookup, and two machines can compare a rule by hash. Contradictions that need no solver ("below 5 and above 7", "in X and not in X") are refused when they are said.

**Rule text (`RuleText.cs`).** The read-back, written by code and never by the model. The same text parses back to the same bytes, so it is also a small typed rule language: a designer can type or edit a rule with no model involved. The tested law is `Parse(Write(d)) == Canonical(d)`. It follows that two different rules never read back the same.

```text
rule    :=  WHEN trigger [ON class] [IF cond {AND cond}] THEN effect {AND effect} [ONCE] [HELD]
trigger :=  event NAME (starts|ends)  |  input NAME  |  clip NAME (starts|ends)  |  area NAME (entered|left)
        |   touch NAME (starts|ends)  |  trigger NAME (entered|left)  |  value NAME (drops|rises)
class   :=  unit NUMBER  |  template NAME  |  holders of NAME
cond    :=  NAME cmp NUMBER  |  NAME cmp RATIO of NAME  |  [not] in NAME          cmp: <  <=  >  >=  =  !=
effect  :=  NAME [NUMBER] [for NUMBER frames] [to other] [with NUMBER]             RATIO: 20%  or  3/7
```

`with NUMBER` is the second number of a verb that takes two. A pack marks such a verb `WithIsOpAmount` (recipe `HostOp` with `AmountAsHostId`) and may name the number with `withName`; the generated say method and Needle tool then take it as their own argument. The Lego pack's `seek_tl NAME with FRAME` uses it: the clip is the amount and the frame rides in the op's amount, the shape tl's seek port reads. A frame above 65535 is refused.

**Generated cases (`RuleChecks.cs`).** From the rule itself: the plain case where everything holds, and for each condition the pair on its boundary. For "Health below 20% of MaxHealth" with MaxHealth 100000 that is 19999 (must fire) and 20000 (must not). A wrong "below" for "at most" cannot pass both. A condition that never decides, because the others already imply it, is reported. `Relate` says how two rules stand: same, one inside the other, overlapping, disjoint.

**Loop check and a precise cap (`Loops.cs`, `RuleForm.Feeds`, the marks in `BondLoop`).** A cause list says which verb can raise which edge ("a hit can start LowHealth", "the end of an Invisible grant ends Invisible"). The generator derives it from the pack. With it:

- At authoring time `Loops.Check` reports every loop among a set of rules, with the path as evidence, its kind (fast: runs until the cap cuts it; slow: a pulse that repeats when a timed effect ends; bounded: it passes a ONCE rule), and the longest chain.
- At run time `bond.ChainWith(ref def)` answers "may this rule be added to the ones we have" with no allocation.
- The depth cap follows real chains only. A mark carries the edges its verb can raise, and an edge inherits a mark only when the mark's verb can raise that edge.

The tested claim: **when the check says the longest chain is at most MaxDepth, the cap never cuts a fire.** Without a cause list nothing changes from the first version: every verb counts as "may cause any edge", which is safe and coarse (section 10).

## 4. What the tests check

| Claim of the plan | Test | How |
|---|---|---|
| P1 state depends only on the journal | `P1 replay` | 5 sessions of 600 frames; a second run is fed only the recorded ops (never `Admit`); digest and journal hash equal on every frame |
| P1 arrival order and time do not matter | `P1b arrival order` | the same ops arrive up to 5 frames early, shuffled; equal digests |
| P10 rewind + replay equals straight | `P10 rewind` | random rewinds up to 64 frames back; every frame that runs again gives the same digest, and the same journal bytes |
| P10 a late command + rewind equals on time | `P10b late command` | one command is withheld up to 30 frames, then inserted, rewound, replayed |
| P6 a revoked grant leaves no trace | `P6 grants reverse` | extra grants of every kind are made, then revoked; later frames equal the run that never had them |
| P3 and P7 lowering is total and inside limits | `P3 totality fuzz` | 400,000 commands of random bytes, well-formed ones, and well-formed ones with one byte damaged; every journaled op is checked against its verb row |
| P3 hostile ops from another machine | `P3 hostile remote ops` | 60,000 commands of random op bytes through `AddRemote`; apply, observe and rewind must survive |
| P4 no allocation on warm frames | `P4 zero allocation` | 4,500 busy frames with commands, reactors and rewinds: 0 bytes |
| P5 chains end | `depth cap`, `depth marks after a changed history` | two reactors that feed each other are cut after 3 hops, also after history changes |
| law 8 commands are atomic | `a full frame moves the whole command` | a full frame pushes the whole command to the next one, or refuses it whole |
| every layer against its slow form | `journal`, `ledger`, `name table`, `chunk mask`, `reactor conditions`, `edge sort` | random operations against lists, dictionaries and BigInteger; each test asserts it met every outcome |
| static checks | `conditions` | brute force on 30,000 small systems; 20,000 large systems with a planted solution are never called impossible |

The road of a rule (section 3b):

| Claim | Test | How |
|---|---|---|
| a sentence becomes a live rule | `a sentence becomes a live rule` | four clauses, the read-back string, the same rule typed as text and said in another order (same hash), armed and played; every refusal of the builder; the held reactor opens and closes its own grants |
| canonical form keeps the meaning | `canonical form` | 12,000 random definitions with junk in unused fields; the rule and its canonical form are compared in every state of a small box; every contradiction it reports is real, and without ratios it finds them all; shuffling the conditions gives the same bytes |
| `Parse(Write(d)) == Canonical(d)` | `rule text round trips` | 30,000 random definitions with awkward names (spaces, grammar words, a leading digit, non-ASCII); every one of them with one byte damaged must be refused or be a stable rule; a short buffer is an error and nothing is written past it |
| the words say the same rule as the exact text | `rule words round trip` | the same 30,000 random definitions and awkward names in friendlier words: `Parse(Write(d)) == Canonical(d)`, the words and the exact text turn into each other, damaged words are refused or give a stable rule, and an error points at the word |
| generated cases are right | `generated cases agree with the matcher` | 4,000 random rules; about 20,000 generated states are judged by `Reactors.Matches`, the code that runs in the game |
| the loop report and the run-time chain test | `loop check` | 8,000 random rule sets against plain reachability (Floyd-Warshall): loop or not, kind, witness path, longest chain, and `ChainWith` for one added rule |
| the cap cuts only real chains | `the cap cuts only real chains` | a unit that triggers a rule ten frames in a row: 10 fires and 0 cuts with a cause list; a real loop on the same unit is still cut after 3 |
| a proven rule set is never cut | `a proven rule set is never cut` | 400 random rule sets under 150 frames of random hits, heals, flags and inputs on 8 units; every set the check calls safe has 0 cuts; the same run checks that the toy world's cause list explains every edge the world reports |
| the marks are exact under rewind | `rewind keeps the marks exact` | 60 sessions with rules and loops, about 2,000 rewinds; equal digests on every frame |
| P4 no allocation | `rule code allocates nothing` | 2,000 rounds of build, write, parse, hash, chain test and lookup: 0 bytes |

Your own sentences are in the tests, with numbers worked out by hand:

| You said | Test | What it shows |
|---|---|---|
| "he unlocks 20% movement speed" (for 10 frames) | `stat grant with a duration` | 500 becomes 600 for exactly 10 frames, then 500 |
| "be invisible", "be vulnerable" | `flag grant and its edges` | a counter, its event level, and two holders |
| "if he gets hit, his health is below 20%, and he has this weapon, he can do XYZ" | `the low-health rule`, `a sentence becomes a live rule` | the rule as a reactor, both readings ("hit while low" and "drops low"); and the same rule built from Needle's four flat calls, read back, and armed |
| "be invisible while your health is low" | `a sentence becomes a live rule` | one held reactor grants invisibility when low health starts and closes that grant when it ends |
| "if I space-jump while sliding, activate this power" | `jump while sliding` | an edge (the jump) plus a level (sliding) |
| "go there" | `host ops` | a host op that carries the place; two orders in one frame resolve the same way in any arrival order |
| everyone in a chunk, a million units | `masks`, `a stat change on a whole chunk` | one journal op, expanded in slot order |
| "undo", "stop that", "confirm" | `revoke, undo, stop switch`, `confidence, confirm, modes, rate` | grants close by command, by id, in chunks; high risk waits for confirm |

The sessions are checked to be busy (thousands of accepted commands, hundreds of reactor fires, the depth cap hit, hundreds of expiries), so the equalities are not vacuous.

`MiniSv.cs` is a toy stand-in for sv, about 300 lines. It is not sv. It keeps the laws the Bond relies on: records are summed then clamped once, stat ops carry a source and RemoveSource runs before Add, events are levels with enter and stay thresholds, a frame can be rewound.

## 5. Final run

```text
$ bash eng/bond-verify.sh
portable code paths (BOND_PORTABLE)
Bond.Tests: all green (83 tests, 4,757,121 checks)
built for netstandard2.1 and net10.0
layer alone, against its slow form
  ok    journal                                                  630,999 checks     82 ms
  ok    ledger                                                   929,251 checks    113 ms
  ok    name table                                                64,233 checks     20 ms
  ok    chunk mask                                               226,136 checks     42 ms
  ok    reactor conditions                                       400,000 checks     39 ms
  ok    edge sort                                                    600 checks     10 ms
  ok    numbers and layouts                                           18 checks      0 ms
stories with numbers worked out by hand
  ok    stat grant with a duration                                    16 checks    137 ms
  ok    flag grant and its edges                                      10 checks      2 ms
  ok    revoke, undo, stop switch                                     23 checks      1 ms
  ok    revoke all goes oldest first, in chunks                        9 checks      2 ms
  ok    the low-health rule as a reactor                              16 checks      3 ms
  ok    jump while sliding                                            10 checks      0 ms
  ok    a stat change on a whole chunk                                12 checks      0 ms
  ok    admission is default deny                                     34 checks      2 ms
  ok    confidence, confirm, modes, rate                              30 checks      1 ms
  ok    masks: many units, one op                                     26 checks      3 ms
  ok    depth cap cuts a reaction chain                               11 checks      0 ms
  ok    depth marks follow a changed history                          20 checks      1 ms
  ok    the replay log sees every op once                             84 checks      2 ms
  ok    a full frame moves the whole command                          12 checks      0 ms
  ok    an untracked grant is not applied                             10 checks      1 ms
  ok    host ops and host grants                                       8 checks      0 ms
  ok    reactors are grants                                           38 checks      5 ms
the claims of the plan
  ok    P1   replay needs only the journal                         8,069 checks    208 ms
  ok    P1b  arrival order and time do not matter                  4,320 checks    106 ms
  ok         input delay changes when, not what                      514 checks     19 ms
  ok    P10  rewind and replay equals straight                    10,249 checks    270 ms
  ok    P10b late command plus rewind equals on time               3,080 checks     49 ms
  ok    P6   a revoked grant leaves no trace                         312 checks     17 ms
        reasons: None=119636 UnknownVerb=59424 UnknownIssuer=37592 IssuerNotAllowed=39137 WhoNotAllowed=66000 NoTarget=19799 TooManyTargets=4264 Stale=6 AmountOutOfRange=9114 ZeroAmount=1137 DurationNotAllowed=8893 DurationOutOfRange=9244 BadShape=346 BadArgument=857 LowConfidence=4741 LedgerFull=912 NothingToRevoke=18705 More=193
  ok    P3   lowering is total and inside limits               1,241,097 checks   1218 ms
  ok    P3   hostile remote ops cannot break apply                    11 checks     94 ms
  ok    P4   warm frames allocate nothing                             10 checks     79 ms
static checks on rule conditions
  ok    rules a designer would write                                  19 checks      3 ms
  ok    exact on small boxes (brute force)                        79,989 checks    158 ms
        large ranges: 20000 decided, 0 unknown (budget), 5000 contradictions proven
  ok    never wrong on large ranges                               45,002 checks     98 ms
rules: from clauses to a live, checked rule
  ok    a sentence becomes a live rule                                59 checks     13 ms
  ok    canonical form (brute force)                              45,763 checks    105 ms
  ok    rule text round trips                                     62,927 checks    224 ms
  ok    rule words round trip                                    173,590 checks    776 ms
        19,984 generated cases replayed in the run-time matcher (7,963 boundary pairs), 195 conditions that never decide, 291 dead rules, 0 unknown
        case: Health  19999, MaxHealth 100000, FireSword 1000  -> fires
        case: Health  19999, MaxHealth 100000, FireSword    1  -> fires
        case: Health  19999, MaxHealth 100000, FireSword    0  -> does not fire
        case: Health  19999, MaxHealth 100000, FireSword 1000  -> fires
        case: Health  20000, MaxHealth 100000, FireSword 1000  -> does not fire
  ok    generated cases agree with the matcher                    24,005 checks     60 ms
  ok    loop check (brute force)                                 451,621 checks     89 ms
  ok    the cap cuts only real chains                                 24 checks      2 ms
        283 rule sets proven uncuttable fired 33,427 times with 0 cuts; 95 of 117 unproven sets were cut
  ok    a proven rule set is never cut                            66,764 checks    220 ms
  ok    rewind keeps the marks exact                              29,602 checks    204 ms
  ok    P4   rule code allocates nothing                               2 checks     11 ms
  ok    host ports and wire codec                                     84 checks      0 ms
  ok    chunkmask tail and scalar differential                     2,956 checks      1 ms

Bond.Tests: all green (83 tests, 4,757,121 checks)
bond-verify: all green
```

## 6. Deliberate bugs

To know the tests have teeth, each line below is one bug put into the code on purpose, and the tests that then failed.

```text
caught  M1 rewind forgets to re-link expiry of a resurrected grant                        <- ledger; P10  rewind and replay equals straight (+more)
caught  M2 rewind keeps stale reactor ops                                                 <- depth marks follow a changed history; P10  rewind and replay equals straight (+more)
caught  M3 rewind keeps the depth-mark cache                                              <- depth marks follow a changed history
caught  M4 rewind does not restore the reactor grant counter                              <- depth marks follow a changed history; P10  rewind and replay equals straight (+more)
caught  M5 journal keeps arrival order instead of key order                               <- journal; the replay log sees every op once (+more)
caught  M6 expiry one frame late                                                          <- stat grant with a duration; flag grant and its edges (+more)
caught  M7 upper amount limit not enforced                                                <- admission is default deny; reactors are grants (+more)
caught  M8 depth cap never cuts                                                           <- depth cap cuts a reaction chain; depth marks follow a changed history (+more)
caught  M9 flag closes on the wrong channel                                               <- flag grant and its edges; revoke, undo, stop switch (+more)
caught  M10 issuer class not checked                                                      <- admission is default deny; P3   lowering is total and inside limits
caught  M11 rewind beyond the window allowed                                              <- P10  rewind and replay equals straight
caught  M12 a dropped grant still applies its effect                                      <- an untracked grant is not applied
caught  M13 ledger rewind does not delete grants born later                               <- ledger; masks: many units, one op (+more)
caught  M14 ratio condition uses 32-bit math                                              <- reactor conditions; generated cases agree with the matcher
caught  M15 once reactor may fire twice in a frame                                        <- reactors are grants
caught  M16 a full frame splits the command instead of moving it                          <- journal; masks: many units, one op
caught  M17 solver: strict < treated as <=                                                <- rules a designer would write; exact on small boxes (brute force) (+more)
caught  M18 solver: resultant with a wrong constant                                       <- rules a designer would write; exact on small boxes (brute force)
caught  M19 name removal leaves a hole                                                    <- name table
caught  M20 masked op does not count its targets                                          <- masks: many units, one op
caught  M21 control verbs close grants in memory order                                    <- revoke all goes oldest first, in chunks; P10  rewind and replay equals straight
caught  M22 close by id open to untrusted issuers                                         <- revoke, undo, stop switch
caught  M23 tzcnt fallback off by one (portable path)                                     <- chunk mask; the cap cuts only real chains (+more)
caught  M24 canonical: 'below' bound off by one                                           <- canonical form (brute force); rule text round trips (+more)
caught  M25 canonical: a hole on the low bound is dropped without moving the bound        <- canonical form (brute force); generated cases agree with the matcher
caught  M26 canonical: same value on both sides, negative factor not mirrored             <- canonical form (brute force); generated cases agree with the matcher
caught  M27 canonical: 'in X and not in X' not seen as a contradiction                    <- canonical form (brute force); generated cases agree with the matcher
caught  M28 text: percent written without scaling                                         <- a sentence becomes a live rule; rule text round trips (+more)
caught  M29 text: a name that is a grammar word is not quoted                             <- rule text round trips
caught  M30 text: trailing text accepted                                                  <- rule text round trips
caught  M31 hop: rules for different units still feed each other                          <- loop check (brute force)
caught  M32 marks: the end of a short grant is not counted                                <- the cap cuts only real chains; a proven rule set is never cut (+more)
caught  M33 marks: a verb without a cause list marks nothing                              <- depth cap cuts a reaction chain; depth marks follow a changed history (+more)
caught  M34 marks: every op marks every edge class                                        <- the cap cuts only real chains; a proven rule set is never cut
caught  M35 cause list: a revoke verb does not inherit what closing raises                <- loop check (brute force); the cap cuts only real chains
caught  M36 generated cases: not on the boundary                                          <- generated cases agree with the matcher
caught  M37 chain test: a loop through the new rule is missed                             <- loop check (brute force)
caught  M38 builder: effects are not checked against the verb table                       <- a sentence becomes a live rule
caught  M39 builder: 'for N frames' overrides a said duration                             <- a sentence becomes a live rule
caught  M40 loop report: a slow loop is called fast                                       <- loop check (brute force); the cap cuts only real chains
caught  M41 loop report: longest chain counts arcs, not rules                             <- loop check (brute force); a proven rule set is never cut
caught  M42 a rule may use a verb the rule class is not allowed                           <- a sentence becomes a live rule
caught  M43 marks: an edge that no verb raises inherits a class anyway                    <- a proven rule set is never cut
caught  M44 edge classes: the last caused edge is not found                               <- loop check (brute force); a proven rule set is never cut
caught  M45 hop: a verb without a cause list does not reach an unlisted edge              <- loop check (brute force)

45 of 45 caught
```

M1 to M23 are from the first part. Its first round caught 18 of 20; the two that got through (a stale cache after history changes, and a "once" reactor firing twice in one frame) each got a new test. M24 to M45 are bugs in the rule code of the second part: the canonical form, the text, the hop test, the marks, the cause list, the generated cases. For M36 (generated cases that are valid but not on the boundary) I expected the tests to miss it, so I added checks on the exact boundary values before running it.

## 7. Timings

One 4-core cloud VM, .NET 10, one thread. They show the shape, not the last digit.

```text
bench (.NET 10.0.15, 4 logical cores, single thread)
  idle frame: Apply + Observe, nothing to do                     9.7 ns per frame
  command: Admit + journal + Apply (timed stat grant)          168.1 ns per command   includes opening the grant and its expiry 20 frames later
  command: Admit + journal + Apply (one record)                 75.9 ns per command
  edge of a kind nobody listens to                               1.6 ns per edge
  edge of a listened kind, no reactor on that id                 2.2 ns per edge
  edge with a reactor: class + 2 conditions, no fire            16.9 ns per edge
  edge that fires: lower one verb, journal it, apply it        129.6 ns per fire
  set algebra over 1,048,576 entities: AND of two sets         13.70 us per pass   16,384 words
  count the members of a set of 1,048,576                      15.10 us per pass
  visit every member in slot order (all 1,048,576 set)           1.6 ns per member
  visit every member in slot order (half set, random)            1.6 ns per member
  one command on 1,048,576 units: admit, journal, expand        1.70 ms per command   the journal holds 1 op; the sink is a counter
  rewind 10 frames with 10,000 live grants                    142.00 us per rewind   2,500 of them were born in those 10 frames
  static check: can two rules both fire? (authoring time)       2.95 us per check   BigInteger, managed: never on the frame path
  rule: four clauses to a canonical definition                 209.5 ns per rule   checked against the verb table, sorted, reduced, hashed
  rule: write the read-back text                               255.1 ns per rule   84 bytes
  rule: parse the text back                                    524.9 ns per rule   names are looked up by a linear scan in this test
  rule: may it be added? chain test against 200 rules         143.11 us per test   answer: a chain of 2; 10,000 hops exist among the stored rules
  loop report for the 200 rules (authoring time)              546.90 us per report   0 loops, longest chain 2
```

What matters: nothing here grows with the number of entities. Idle costs nanoseconds. A command costs about what a hash lookup costs. A command on a million units is one journal op, and expanding it costs about 2 ns per unit before sv's own work. Saying a rule (build, read back, chain test) costs microseconds, once, when it is said; a rule that is armed costs what a reactor costs.

## 8. Where the code differs from the plan

I changed these while writing it. Each is deliberate.

1. **`BondOp` is 48 bytes.** A held grant opening records the arm grant ID and the triggering slot.
2. **Timed effects end by frame count inside the Bond.** The plan said tl ends them. The Bond still has no wall clock: it counts sv frames, and the glue turns seconds into frames with tl's rate. If you want tl to end an effect, admit it with no duration and call `bond.Close(grant, ...)` when the clip ends.
3. **The ledger lives in the Bond**, not as sv status entities. It rewinds by frame stamps. A status entity driven by tl is still possible as a host grant.
4. **A reactor effect is a verb, not a raw op.** This makes "default deny" hold for reactors with no extra code.
5. **The frame budget is applied when a command is admitted**, not when it is applied, so every machine sees the same frames. A machine that only replays counts the weight but never refuses.
6. **Edges must be given in canonical order.** `Edges.Sort` does it. Unsorted edges are refused and have no effect.
7. **"Once" means one edge**: the first in canonical order.
8. **"Undo" and "revoke all" close grants in id order**, oldest first, at most 64 per command (`Reason.More` says there are more).
9. **The depth cap is per slot and looks back 4 frames.** A loop that takes 4 frames or more per hop is not cut. It is a pulse, bounded in rate; `Loops.Check` calls it slow and shows it.
10. **The safe-pair matrix of the plan became a cause list.** The plan asked the sv compiler, for each (trigger, effect) pair, whether it can loop, and stored one bit. Here the generator gives the Bond a list of "this verb can raise this edge", and the Bond answers the question for the rules that actually exist: `Loops.Check` at authoring time, `bond.ChainWith` at run time. That is sharper than a fixed matrix (two rules for different units do not feed each other), and the same list makes the run-time cap precise.
11. **The read-back is a strict small language**, not the sentence form of the plan ("WHEN a unit is hit, IF its Health is below..."). Strict text can be parsed back, which gives the round-trip proof and a typed door. The friendlier wording for players (`RuleWords`, Bond.Author) is a display layer on top: it is turned into the exact text before it is parsed, and it must not replace the exact text in the confirm step.
12. **"While" is tied to the trigger.** The matching event, clip, area, touch or trigger end closes grants owned by the arm for that slot. Conditions are evaluated on the start edge. The read-back uses `HELD`. The full meaning ("while all of it stays true") needs tier 3, where sv recomputes.

## 9. What is left for your AI

In this order. Each item is smaller than what is here, and has a clear test.

> **Status as of 2026-11-22.** Items 2, 3, 5, 6 and 8 have .NET code and passing tests: `src/Sv.Bond`, `src/Bond.Gen` (including `CauseVerifier`, which probes every verb against a real sv frame loop), `HostPorts.cs` / `BondWire`, and `tests/Bond.Integration.Tests`. `bash eng/bond-verify.sh integration` runs those tests against pinned sibling commits. Whether every original gate below is met exactly, word for word, has not been re-checked. Item 1 is done: the VERIFY answers in `docs/CONTRACT/BOND-v0.md` were checked against named commits and the wrong rows corrected (#3), and `glue/SvNeedleGlue.example.cs` was deleted in favour of `src/Sv.Bond` and the Needle tests (#6). Item 4 is done for sv: in Unity, Bond applies before `SvStepSystem` and observes after it on the real Lego sv world, and an EditMode test rewinds and replays it to the same digest (`packages/com.bond.unity`, `Runtime/Sv`); tl, gi and sa inside Unity are still open (#1). Item 7 is done as far as Bond goes: `RuleScenarioRunnerTests` plays every generated case of the playground's preset rules through Bond into both the live sv world and sv's reference interpreter (#5); rules can be kept as pack rows (`rules.bond.json`, `BondRuleRows`) and said in friendlier words (`RuleWords`) (#10). Baking a rule into sv's own compiled rows, the plan's tier 3, is open (#13). The list below is the original plan, kept as written.

1. **Answer the VERIFY list of the plan in both repositories**, then make `glue/SvNeedleGlue.example.cs` compile. The lines marked VERIFY in that file are the open ones: the layer argument of `StatOp.Add`, the free range of stat source ids, how to ask sv for the template of a slot.
2. **First wire** (phase 1 of the plan): the Hello pack, one tool family, `NeedleHost.StartTyped`, drain, `Admit`, `Apply`, `Step`. Gate: a typed sentence and the same thing done by direct `Send` and `Modify` give equal sv digests on every frame.
3. **The generator**: `speak.bond.json` plus the pack give (a) the `VerbRow` table, (b) the `[NeedleTools]` interfaces, (c) the handlers that map one to the other, (d) the cause list: one `Cause` row for every (verb, edge) where an event reads a value the verb writes, then `Loops.Fill` and `Loops.CausedEdges`, (e) the names for `RuleText` (`IRuleNames`), (f) the maps of the rule family (trigger to edge, value to lane, power to verb). `tests/Bond.Tests/Rig.cs` shows all of these written by hand for the toy world; the generator writes the same things.
4. **Unity**: map `Mem` to `UnsafeUtility` (one class), put Drain, Admit and Apply before `SvStepSystem` and Observe after it. Run this test suite's logic in an EditMode test against the real sv.
5. **tl and Gi**: choose host op kinds (64 and up) for clip start and stop and for space requests, and feed tl and Gi edges into `Observe`.
6. **Other machines**: send frames through `BondWire` version 1 with 48-byte ops. Send any referenced mask or reactor definition alongside the frame. `GrantClose.B` carries the resolved frame weight so a close can arrive before its open.
7. **Authoring**: rules into pack rows (tier 3), a runner that plays the generated cases of `RuleChecks.Scenarios` in sv's reference interpreter, and a friendlier wording on top of the exact text.
8. **Check the cause list against sv itself**, the way `ChainTests.CheckedFrame` does against the toy world: every edge sv reports must be explained by an op that landed on that unit in that frame.

## 10. Limits you should know

- **One thread.** `Admit`, `Apply`, `Observe` and `Rewind` must be called from the simulation thread. Needle replies are drained there.
- **The 84 core tests run on .NET only.** In Unity, the core copy in `packages/com.bond.unity` runs under Entities and Burst, in the Editor and in CoreCLR and IL2CPP Linux players, but only the package's own Unity tests and the 600-frame smoke script run there. The 84 tests in `tests/Bond.Tests` have not been run on Unity's runtime.
- **Reactors and sv's `Resolve()`** do not mix (plan section 7.2): with reactors armed, roll back with `Rewind` and replay.
- **sv changes made outside Bond are not replayed.** A host that spawns or kills in sv itself between frames cannot go back into the sv epoch that holds that change: `BondDriver.CanGoBack` refuses, changes nothing, says why in `RefusedBy`, and `HostChangedAt` names the last such frame (#32). Spawn before the first tick and go back no further than the epoch after it (the Unity Lego session never goes before frame 1). Records and stat ops sent to sv directly are dropped by a rewind too and are not detected; send them through Bond.
- **The window is anchored at the furthest frame ever run.** `KeepBack` frames behind it can be rewound to; older ones cannot. Set `KeepBack` to sv's ring (64 frames by default).
- **Mask ids and reactor definition ids are local.** A machine that receives an op must register the mask or the definition first (`Masks.Acquire`, `DefineReactorAt`).
- **Without a cause list the depth cap is coarse.** Every verb then counts as "may cause any edge", so a unit that triggers the same rule on several frames in a row is cut after 3 fires, for 4 frames, although nothing loops. The test `the cap cuts only real chains` shows both behaviours side by side. Give the Bond the cause list.
- **A missing row in the cause list is the one unsafe mistake.** A loop through that row is not seen ahead of time and not cut. A row too many only makes the cap more careful. So when in doubt, add the row, and run the check of item 8 above.
- **64 edge classes.** The first 64 edges that verbs can raise get a class each. More than 64 share classes, which is safe and less sharp.
- **`ChainWith` and `Loops.Check` do not look at conditions.** "A feeds B" may need a state that never occurs, so they can report a loop that never happens in play. They cannot miss one. `ChainWith` also does not count ONCE.
- **The builder and the rule text are cold-path code.** They run when a rule is said or shown. They allocate nothing, but they use string constants, so they are not Burst code. A name with a double quote or a control byte cannot be written.
- **The condition checker answers `Unknown` outside its fragment** (a ratio with a negative factor) and when its budget ends. In 20,000 random large systems it never needed to.
