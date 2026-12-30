# Bond for Unity (`com.bond.unity`)

This package runs the Bond core in Unity on Entities and Burst: typed commands, rules written as sentences, the grant ledger, and deterministic rewind. It includes a playground scene with a HUD so you can try all of that by clicking.

The core sources in `Bond.Core` and `Bond.Author` are copies of `src/Bond.Core` and `src/Bond.Author`. Don't edit them here. Edit `src/` and run `tools/sync-unity.sh` (see [Keeping the core copy in sync](#keeping-the-core-copy-in-sync)).

## Requirements

- Unity `7000.0`. Verified on **7000.0.0a22, Linux** (2026-12-02): EditMode and PlayMode tests in `unity/BondPlayground`. The CoreCLR and IL2CPP players for the arena playground were last run on 2026-11-25 (see "Player build" below and the open issues for the rest).
- The package pulls in Entities `7.0.0`, Burst `2.0.0`, Collections `7.0.0` and Timeline `7.0.0`.

### Combined sibling checkouts

Install `com.gi.entities` 0.2.1 or later for the Gi bridges and `com.sa.motion.unity` 0.1.4 or later for the SA bridges. These versions supply the `Gi`, `SA.Motion` and `SA.Animation` source assemblies. When a package is absent or below its minimum, Unity skips its optional bridges and tests. Tl provides `Tl.Core`. Install Motion from the root of `tl.motion`. The Influence clips ship in Bond. Bond's optional bridges still activate through package version defines.

From the Bond checkout, run `python3 tools/unity-siblings.py --check --ui --inbetween` to validate the full local package layout and assembly names. Run it without `--check` to point BondPlayground at sibling sources. The base command selects Gi, Tl, the Motion pack and SA motion. Add `--scene` for the character bridge and its EditMode tests, `--inbetween` for that bridge plus animation interpolation, and `--ui` for both UI packages. Keep local manifest and lock changes out of commits.

| Checkout | Package paths |
|---|---|
| `../grid-influence` | `unity/com.gi.entities` |
| `../tl` | `unity/com.tl.unity` |
| `../tl.motion` | repository root |
| `../tl.unity.ui` | `com.tl.ui`, `com.tl.unity.ui` |
| `../sa` | `packages/com.sa.motion.unity`, `packages/com.sa.unity`, `inbetween/unity/com.sa.inbetween`, `inbetween/unity/com.sa.inbetween.sa`, `inbetween/unity/com.sa.inbetween.sa.timeline` |

For Git installs use `https://github.com/IAFahim/sa.git?path=/packages/com.sa.motion.unity#<sa commit>` and the same repository and commit for the other SA paths. Pin the Timeline runtime and Motion separately. BondPlayground installs Entities Graphics for the Motion bridge and colour rewind. The local resolver accepts the legacy `../sa-motion` folder when `../sa` is absent. Select another source checkout with `--sa-root <path>`.

## Export Bond JSON

Open the asset or component's Inspector menu, choose **Export Bond JSON...** and pick a new `.json` file. Cancel to leave the destination alone. The writer checks the selection and saves UTF-8 to a new file. With `com.iafahim.studio.editor` 0.1.0 or later installed, select one asset or GameObject and use **Studio > Export JSON...** for the same data.

| Select | Studio file | What a host reads |
|---|---|---|
| Bond Playground Config | `playground.json` | Version 1 contains the Inspector's `settings` and `verbs` fields in camel case. Use the unit count, seed, frame time in seconds, HP, history, capacities and verb limits to set up your arena. |
| Bond Sv Lego World Settings | [`lego-world.json`](Documentation~/Exports/lego-world.json) | Version 1 names the Lego pack. Spawn `cast` in array order by template name. An empty name displays the template name. The clock, history, rewind, issuer and confidence in basis points set the starting controls. Parse `starterRule` with `RuleText` or `RuleWords` against the pack. |
| Running Bond Sv Lego Playground | `rules.bond.json` | Choose **Export armed rules JSON...** after arming custom rules and stepping. This uses the existing pack row format and hash names. Revoke duplicates, built-in rules and rules tied to scene clips before exporting. The writer rejects a mixed set as a whole. |
| Bond Elements Stage in Edit mode | `stage.json` | Version 1 holds the active materials, tuning, initial scene and appearance. A thing's Scene ID is its script target. Bind your renderer by that ID and its palette by material name. |

The Lego world needs a matching Lego pack. Its optional `physicsStage` embeds the Bond stage settings in metres with ordered teleport anchors and pack names for ground contact and the pad trigger. A null name disables that contact or trigger. Install the optional physics bridge for assigned stages. A null stage means physics is off. The HUD's local rule file path stays in Unity.

For Elements, pass the raw JSON for `materials`, `glue` and `scene` to `ElementsJson.Materials`, `ElementsJson.Tuning` and `ElementsJson.Scene`. Supply the assigned law separately to `ElementsSession`. Check `lawSha256` against the uppercase SHA-256 of its UTF-8 text. The scene uses the simulation's axis-aligned boxes in metres, ordered commands, wind and water. Appearance holds RGBA colours, flicker and overlay settings. Supply the meshes, shaders and camera in your host.

Run `dotnet test tests/Bond.Tests -c Release` from the Bond checkout. The [Lego example](../../tests/Bond.Tests/ExportTests.cs) resolves the cast, checks the rule's effect against the generated pack and reads the exported row back through the production loader.

## Try it

1. **Add the package.** bond's own project `unity/BondPlayground` already has it (and sv, for the sv playground below). In your own project's `Packages/manifest.json`:

   ```json
   "dependencies": {
     "com.bond.unity": "file:<path to bond>/packages/com.bond.unity"
   }
   ```

   Or use *Window > Package Manager > + > Install package from disk* and pick `packages/com.bond.unity/package.json`.

2. **Build the scene.** Choose *Bond > Build Playground Scene*. This writes `Assets/BondPlayground/`: the scene, a config, a preset library, panel settings, a showcase Timeline and a floor material. It also adds the scene to Build Settings.
   Running it again opens the saved scene. Use *Bond > Rebuild Playground Scene…* to replace it after confirmation,
   or choose *Save a Copy* to generate a separate scene. The config, preset library, Timeline and floor material are shared.

3. **Play.** Open `Assets/BondPlayground/BondPlayground.unity` and press Play. The arena runs at 60 frames per second without any input from you.

*Bond > Bond Studio* opens an editor window. It analyses a rule sentence (canonical form, loop check, scenarios) without entering Play mode.
*Check This Rule* checks the rule by itself. *Names from* picks whose names the rule may use: the arena's (with
its *Playground Config*) or a pack's generated names, such as the sv Lego pack's; with a pack, *Load a pack rule*
puts one of its `rules.bond.json` rules in the box. Use *Check* in the Lego playground to compare against armed rules.

In the arena Timeline, use *Preset by Name* or *Verb by Name* to select what a Bond clip does. For an older
preset clip, select the named preset shown for its saved index before reordering the library. To create a
Timeline with the default showcase tracks, use *Bond > Create Default Showcase Timeline Copy* and assign
the copy to the rig's Playable Director.
A chosen preset's **Subtitle** (from the preset library) shows under the popup. In the playground config,
*Verbs > Invisible Max Frames* caps how long `Invisible` may be asked for (a longer ask is refused with
`DurationOutOfRange`).

## The Elements playground

With URP, `com.sv.columns`, `com.gi.entities` and `com.iafahim.py` installed, choose **Bond > Elements > Build Elements Playground**. The builder creates or opens `Assets/BondElements/ElementsPlayground.unity` and preserves existing assets. Press Play to follow the fire from the torch to the pond and watch the strike light the fence.

The [Elements guide](../../docs/ELEMENTS.md#unity-playground) lists the settings and a test for heat reach. The stage runs the shared simulation on fixed updates. The PlayMode test in `Bond.Unity.Elements.Tests.PlayMode` creates a temporary stage from the package data, checks fire spread and the soaked crate, then checks fixed updates and the overlay texture. A second PlayMode test runs 600 frames, expects the same digest as .NET and gets it again after a 60-frame rewind. The EditMode test in `Bond.Unity.Elements.Tests.EditMode` runs the builder in a project without `Assets/BondElements`, checks the saved scene and its assets, and checks that a designer's edit survives a rebuild.

## The sv playground: Bond on the real Lego pack (for designers)

The playground above runs Bond against its own small arena. This one runs Bond against **sv**, the real
simulation, with the Lego pack: the units, values and events a game would have. sv steps in its own
`SvStepSystem`; Bond applies the frame's commands and rule effects before it and watches sv's events after it.
This is the place to try rules.

**Open it.** bond's own Unity project has everything set up: open `unity/BondPlayground` (Unity 7000.0.0a22,
git installed), then `Assets/BondSvPlayground/BondSvPlayground.unity`, and press Play. What to change where is in
that project's `Assets/BondSvPlayground/Designer Guide.md`.

**In another project.** Add Bond, sv at the commit in bond's `eng/siblings.lock`, and URP to
`Packages/manifest.json` (a `file:` path is relative to the `Packages` folder):

```json
"com.bond.unity": "file:<path to bond>/packages/com.bond.unity",
"com.sv.engine": "https://github.com/IAFahim/sv.git?path=/packages/com.sv.engine#<sv commit>",
"com.sv.unity.v4": "https://github.com/IAFahim/sv.git?path=/packages/com.sv.unity.v4#<sv commit>",
"com.unity.render-pipelines.universal": "17.7.0"
```

Leave out `com.unity.ugui` unless you need it (the URP template adds it): in 7000.0.0a20, with it installed, the
HUD drew its panels and buttons but no text, and removing it alone brought the text back (the cause is not
confirmed; TextMeshPro's missing Essential Resources is the likely one, so *Window > TextMeshPro > Import TMP
Essential Resources* is the thing to try if you keep it). Both sv lines are needed: a Git package cannot pull in
another Git package. Without them the sv playground is
not compiled, and *Bond > Build Sv Lego Playground* says what is missing instead. URP is needed to see anything: in
a Built-in project the cameras of both playgrounds draw nothing in Unity 7. Then choose *Bond > Build Sv Lego
Playground*. It opens the saved scene or creates it and its settings assets in `Assets/BondSvPlayground/Settings`.
Use *Bond > Rebuild Sv Lego Playground…* to regenerate the scene, or *Bond > Edit Lego Cast Settings* to
select the existing cast asset. If the project has URP installed but no pipeline at all, it sets one up.

**Settings.** The playground reads two assets, so nothing a designer changes is in code:

| Asset | Holds |
|---|---|
| `BondSvLegoWorld` (`BondSvLegoWorldSettings`) | the cast (name and Lego template of each unit), steps per second, start paused, rewind history, how far the Rewind and Back buttons go, and what the HUD starts with (issuer, confidence, the rule in the box) |
| `BondSvLegoLook` (`BondSvLegoLook`) | ring radius, body width, how height follows Power, colours for health, hurt, dead, stunned, shield, target and floor |

The HUD's sizes and colours are the `bond-sv-*` classes in `Bond.Unity/UI/BondPanel.uss`. A missing asset reference
is an error that names what to assign, and the playground then starts nothing. sv's capacity follows the cast
(one 64-slot chunk per unit), and Bond's journal window follows the history.

**Two worlds.** `BondSvLegoPlayground.Bind(world)` runs the playground in that ECS world; without it, the
default world. If a bound world closes, the playground ends that session and waits. Call `Bind` with another live world to start again or `Bind(null)` to choose the default world. Each world has its own sv, Bond and systems (`TheSettingsAssetsDriveTheSceneAndTheHudInTwoWorldsSideBySide`).

**What you see.** The cast in a ring; by default eight Lego units: dummy, rifleman, beast, shielded, vampire,
thorny, phoenix and tank.
A unit is green to red with its health, taller with more power, yellow while stunned, grey when dead, with a cyan
ring while it has a shield. The white disc marks the target.

**What you can do.**

| Where | What |
|---|---|
| Top bar | frame, sv digest, rule fires; Pause/Run, one Step, speed (1 to 60 frames per second by default), *Rewind 30 & replay* (proves the replay gives the same world), *Back 30* (go back and stay; running on replays what was said), *Reset* (starts again from frame 0 with the settings as they are now) |
| Units (left) | every unit's Health/MaxHealth, Shield, Power and its events (LowHealth, Stunned, Dead), read from sv every frame. Click a unit to make it the target. *Speaker* is who says the command. |
| Say a command (left) | pick the issuer (Designer, Dev, Player, Script) and the confidence, optionally an amount and a duration, then a verb. A Low-risk verb from an unsure issuer waits for *Confirm pending*; under the ask threshold it is refused. The result shows the verdict and the reason. When `com.tl.unity`, `com.gi.entities`, and `com.sa.motion.unity` are installed, `play_tl`, `place_aura`, and `play_motion` drive their optional host bridges (`Bond.Unity.Sv.Tl`, `Bond.Unity.Sv.Gi`, `Bond.Unity.Sv.Sa`), auto-attached by `BondSvLegoSession` with snapshot and restore on rewind. `place_aura` goes on the target; with a Bond Gi Aura in the scene it writes into the scene's Gi field (see *Auras in the scene's Gi field*). |
| Issuer grants (left) | *Remove My Last Active Grant* and *Remove All My Active Grants* take back the selected issuer's boosts, motions and rules (`play_motion` stops its clip when taken back; `play_motion 2 for 60 frames` stops by itself). Damage and healing stay in the simulation. Auras are taken back with `remove_aura`; `move_aura` and `set_aura_gain` change one, and `stop_motion` stops a clip. |
| Inputs (left) | *Press HitButton* / *Press JumpButton* on the target: an input edge, which rules can trigger on. |
| Rules (right) | type a rule as exact text (`WHEN input HitButton THEN boost_power 35 for 180 frames`) or in words (`When HitButton is pressed, then boost_power 35 for 180 frames.`). *Check* shows the exact text you would confirm, the words, and whether it can loop with the rules already armed. *Arm rule* arms it. |
| Pack rules (right) | the rules in `packs/lego/rules.bond.json`, each with *Arm*. The trace says whether the armed rule has its row's hash. |
| Armed rules (right) | what is live, with *Revoke*. *Export armed rules* adds the armed rules that are not pack rules yet to `rules.bond.json` (the world settings' *Armed Rules File*), named `armed_` and the rule's hash, so a rule saved twice is added once. Rules that name a timeline of this scene stay out, since the pack has none. Run `bash eng/gen-unity-lego.sh` to make them pack rules. |
| Trace (right) | verdicts, rule fires, rewinds, newest first. |

A rule armed on a frame is live from the next frame. The names you can use are the pack's: inputs `HitButton`,
`JumpButton`; events `LowHealth`, `Stunned`, `Dead`; values such as `Health`, `MaxHealth`, `Shield`, `Power`;
verbs as on the buttons.

**Words (Needle).** With needle-cs's Unity package installed, the playground can also be told what to do in a
sentence, the way a player would say it. For interactive inference, run `bash eng/needle-unity.sh add` from Bond with a sibling needle-cs checkout. It checks the source package, fetches missing models, copies the two models to `Assets/StreamingAssets` and adds the local dependency. The `bridge` option installs just the source package. From a Studio
checkout, this script configures only `libs/bond/unity/BondPlayground`. Open that project to use *Say it in words*.
In the standalone project, choose *Bond >
Build Sv Lego Playground*: besides the usual scene it builds `Assets/BondSvPlaygroundWords/BondSvPlaygroundWords.unity`
(not in git, so designers without Needle never see a missing script). Its HUD has a *Say it in words* box at the top
right:

- The sentence goes to Needle 3 with the Lego player schema (`BondGeneratedCommands`, 11 tools, every tool in the
  shortlist, each sentence on its own). Only the pack's spoken verbs are tools: a verb with `"spoken": false` in
  `packs/lego/speak.bond.json` (the timeline, aura, motion-stop and py verbs) keeps its button, rules and clips.
- Needle's call goes to Bond as the issuer chosen on the left, at Needle's confidence. A Designer is trusted; a
  Player's unsure call waits for *Confirm pending*, and under the ask threshold it is refused.
- The box shows what was heard and Bond's read-back of each call: `Player said (Needle: Hit, 1085 bp): hit 30 on
  beast -> NeedsConfirm`. A name no unit has is refused, never guessed. Unit names are the cast's names.
- Needle 3 often answers a named unit with `my_target`. When the sentence never says "target" and names exactly one
  unit of the cast (whole words, any case), Bond takes that unit instead (`SpokenTargets` in Bond.Core) and the
  read-back says so. Measured on two sentence sets with the real model, this took right verb-and-target calls from
  7 to 12 of 16 and from 6 to 11 of 16, and turned no right call wrong (#12).
- Needle's confidence does not tell right calls from wrong ones (both range from under 100 to over 5000 bp), so the
  Lego pack asks for a Player's Low-risk calls from 100 bp up (`askAt[Low]`) instead of refusing under 3000: the
  read-back and *Confirm pending* are the check.
- *Hold to talk* (shown when `whistle.cact` is in StreamingAssets, which `eng/needle-unity.sh` also copies): hold
  the button and speak, let go, and Whistle writes the words into the box off the main thread, biased toward the
  cast's unit names and the verbs in the Needle settings asset. Spoken numbers become digits ("thirty" becomes "30";
  a lone "one" stays a word), because Needle 3 picks heal for "hit the beast for thirty" and hit for "...for 30". The
  box then sends the words to Needle like typed words.
  A microphone is needed for live speech; `BondSvLegoNeedle.HearClip` takes recorded 16 kHz samples the same way.
- *Rule* next to *Say* turns the box to rules, said one part at a time with Needle's rule tools
  (`BondGeneratedRuleCommands`): "when JumpButton is pressed", "then heal 15", "done" (the read-back shows the exact
  rule and its loop check), then "confirm" arms it as the issuer on the left; "cancel" drops the draft. The rule
  tools start a second Needle host the first time *Rule* is ticked.
- Needle's model file and thread count are in `Assets/BondSvPlaygroundWords/BondSvLegoNeedle.asset`. Two threads by
  default: needle-cs#47 (a worker livelock seen at 4 threads) is still open.

The optional words bridge and its tests require `com.needle.inference` 0.2.1 or later. Their assembly definitions reference `Needle.Unity` and `Needle.Inference` by name. Do not commit the manifest while Needle is in it.

### Verify the optional Words bridge on Windows

Use a clean BondPlayground checkout with the Editor closed. Run the following from the Bond root in PowerShell with Git Bash and Python 3 on PATH. Set `NEEDLE_CS` to the absolute path of the clean Needle repository if the checkout is outside `../needle-cs`. The helper checks the sibling pin and package version. For an approved source checkout awaiting a pin, set `$env:BOND_SIBLINGS = "any"` in this PowerShell session before installation. The helper still requires a clean checkout with the source assembly. Use a separate reports directory for every run.

```powershell
bash eng/needle-unity.sh bridge
if ($LASTEXITCODE) { throw "Needle install failed" }
$env:BOND_REPORTS = "artifacts/bond-ci/needle-" + [guid]::NewGuid().ToString("N")
python eng/unity-gate.py test --needle
if ($LASTEXITCODE) { throw "Needle bridge failed" }
```

The bridge command adds the local source dependency without fetching models or building a scene. The gate checks the named recorded call in EditMode and the buffer reuse, binding and sv health change in PlayMode. In a project with Needle enabled, the standard `test` command checks the same bridge. Both phases must report the Needle assembly with passing cases. Only the three named live Words checks may be ignored in the bridge run, in addition to the usual screenshot exception. With Needle absent, the standard gate checks the other installed packages. Both explicit Needle modes fail if the dependency is absent. Run `python -B eng/test_unity_gate.py` to exercise the report checks with synthetic XML without opening Unity.

For live Words coverage use a disposable checkout with the two models already staged in `unity/BondPlayground/Assets/StreamingAssets` under the default filenames `needle3.cact` and `whistle.cact`. Confirm that `tests/audio/hit-the-beast-for-thirty.wav` and `../needle-cs/ref/audio/record.wav` (or the equivalent under `NEEDLE_CS`) are available. Keep the local dependency enabled and close the Editor before starting.

```powershell
$env:BOND_REPORTS = "artifacts/bond-ci/words-" + [guid]::NewGuid().ToString("N")
python eng/unity-gate.py test --words
if ($LASTEXITCODE) { throw "Words scene or inference tests failed" }
```

The Words gate validates the inputs, calls the Editor playground builder, then requires the typed command, recorded command and held-to-talk cases to pass in PlayMode. Inspect `PlayMode.xml` and the `BOND_NEEDLE_READBACK`, `BOND_VOICE_COMMAND` and `BOND_VOICE` lines in `PlayMode.log`. Keep local models, generated scenes and project dependency changes out of commits. After the trial, close Unity and run `bash eng/needle-unity.sh remove` in that disposable checkout. The next Editor import resolves the lock.

**Changing the pack.** The Lego code the scene compiles (`Bond.Unity.SvLego/Generated`) comes from
`packs/lego/*.bond.json` and sv's `packs/lego`. After changing either, run `bash eng/gen-unity-lego.sh` in the
bond repo; a rule row that does not build stops it with the row and the reason.

## Trigger and touch rules on scene bodies

Use the py package with its Entities adapter. The scene bridge reads the physics world from the same SubScene as the bodies. In the Sv Lego playground turn **Use Ecs** on and clear **Physics Stage** on its World Settings. A stage asset selects the private stage instead.

1. In the SubScene add one **py World** with a **py World Settings** asset. Give your moving object a **py Body** with a dynamic body asset and a **Bond Unit**. Pick the playground's World Settings and the cast member that receives the effect.
2. On a second **py Body** add **Bond Py Surface**. For a pad set the body asset's Response to **Raise Trigger Events** and Rule Name to `Pad`. For solid ground use **Collide Raise Events** and `Ground`. The baker checks the name against the Lego rule table for that response.
3. Press Play. Arm `WHEN trigger Pad entered THEN boost_power 50 for 120 frames` or `WHEN touch Ground starts THEN boost_power 30 for 120 frames` before the unit reaches the surface. Move the unit through the pad or onto the ground, then watch that unit's Power. Use `left` or `ends` for the opposite transition.

After py finishes each fixed step, Bond reads that world's trigger and contact transitions once. Only a live py body with a Bond Unit on the same entity can receive an edge. A leave goes to the unit that received the enter only while the same bodies, unit and rule are still bound. Removing a binding, changing the unit or recycling a physics body discards the old leave. Fixed steps between Bond frames feed the next observation together. A paused driver ignores new transitions. Rewind replays recorded inputs in Bond and sv while the scene keeps its own clock and positions. Physics verbs and private stage snapshots still require a Physics Stage.

## Preview Bond commands on a GameObject

Install `com.tl.unity` and add **Tl Director** beside the Playable Director. Add **Tl > Bond > Command** to each actor and assign a **Bond > Playground Config** asset. Bind a **Bond/Command** track to each actor's GameObject. Each actor runs a private Bond arena. **Me** means unit zero. **My Target**, **Aimed** and **Selection** use **Target Slot** inside that arena. **Set** addresses team one.

Select an actor and scrub the Timeline with **Command** clips. Try **Shield** on **Me** for 60 frames, then **Hit** for 25 while the shield is up. Watch HP and shield in the Inspector. Each clip start submits once and each Timeline tick advances one arena frame through gaps. Seeking backward replays from the start. Stopping or disabling restores the actor.

For **Preset**, assign the same **Bond Preset Library** used by the clip. Arena commands and rules run locally. The local time scale affects arena units. Use the playhead for rewind demos and the Bond SV Timeline stage for **Pack Command**. The Inspector reports incompatible clips and rejected commands.

## Rules play your own timelines

With `com.sv.unity.v4`, `com.tl.unity` and `com.tl.pack.motion` installed, a rule can start, stop and listen to a
timeline by its name: `WHEN input HitButton IF Health < 50% of MaxHealth THEN play_tl Retreat`.

**See it.** Open `Assets/BondTimelineUnit/Bond Timeline Unit.unity`, or choose *Bond > Build Timeline Unit
Playground*. That folder's
[`Designer Guide.md`](../../unity/BondPlayground/Assets/BondTimelineUnit/Designer%20Guide.md) has the steps to try it,
change it, and put it on your own object.

**On your own object.** Give it a **Playable Director** with the timeline, put it in a SubScene, and add **Bond > Bond
Unit**: its **World Settings** is the playground's settings asset, and **Unit** is the cast member it is. The file name
of the timeline is the name rules use. Timelines under *Also Plays* and the ones a timeline continues with count too.

What to know:

- `play_tl` with no duration plays to the timeline's own end and leaves no grant behind. `for 40 frames` stops it
  earlier, and so does `stop_tl`.
- `pause_tl NAME` holds a timeline where it is and `resume_tl NAME` lets it go on; `reverse_tl NAME` plays it
  backwards from where it is. With `for N frames` both let go by themselves (paused plays on, reversed plays
  forwards), and both rewind and replay exactly.
- `seek_tl NAME with FRAME` jumps a timeline to that frame and plays on from there, in one command or one rule
  effect: `WHEN value Health drops THEN seek_tl Recoil with 12`. Needle gets it as one tool with a `frame` argument.
- Each unit plays its own timeline of that name. A unit that has none says so in the trace, once. Two different
  timelines with one name on one unit, two objects for one unit, and a unit outside the cast are errors that say what
  to change.
- While the playground runs, every tl timeline in that world follows its clock: pause, speed, *Rewind* and *Back*
  move them all. When it ends, tl runs on its own clock again and the objects are back where they were.
  Bond leaves a group with an existing rate manager to its owner. If a new manager takes over the group during play, Bond stops driving the scene timelines and leaves the current playback and pending requests with the new owner.
- Scene rewind restores Motion's transform and resting spin only for the bound objects. It validates each surviving Bond Unit against the original unit and entity before restoring. A replacement cannot inherit that binding. Playback, the simulation clock, pending commands and generated track effects still belong to the whole world. For independent playback, keep the unrelated players in another host-owned ECS world.
  If a live object's Bond Unit is observed removed or changed, its scene binding is retired for the current session, even if the original Unit is put back. Reset to bind the current cast. The retired binding does not consume the object's pending Pack Commands.
- The playground waits for SubScenes that are still loading. One that loads later joins after *Reset*.
- A rewind cannot go back past a moment when an object with a timeline was loaded or removed. The trace says so, and
  nothing moves.
- A rule that could never act is refused when you check it, with the reason: `stop_tl Retreat for 10 frames`, or
  `play_tl` without a name.
- One playground runs per world. A second one says so in the Console and turns itself off.
- A timeline can also give commands. Add a **Bond/Command** track, set a clip's **Action** to *Pack Command* and
  pick the verb by name (the sv Lego pack's verbs). When the clip starts, its unit says that command as *Script*:
  *me*, *my target* and *aimed* are the unit whose timeline it is. The trace shows `timeline on beast says
  boost_power 80 for 60 frames -> Accepted`. Rewind and Back replay what it said, never say it twice. A clip left
  on *Command* or *Preset* is the arena's and does nothing here; the trace says so, once.
- With no Bond Unit in the scene nothing changes: `play_tl` still drives the 8 numbered stand-ins.

## play_motion plays your own SA character

With `com.sa.unity` installed as well, `play_motion 3` on a unit plays clip 3 of that unit's SA character: the
fourth clip in its **Rig Authoring** list, at that clip's own length and the rig's **Time Scale**.

**On your own character.** Put **Bond > Bond Unit** on the object that has the **Rig Authoring** (the same object
as the Playable Director, if it has timelines), inside a SubScene. **Unit** is the cast member it is.

What to know:

- Bond decides what the character plays. Every frame the rig shows Bond's clips, so pause, speed, *Rewind* and
  *Back* move the character too, and a replay shows the same pose. The clip the rig was playing when the playground
  started keeps playing with its runtime mirror setting, and the rig gets its own clips back when the playground ends.
- The trace lists the characters it found (`SA characters in the scene: unit 2 (14 clips)`), and `play_motion`
  takes any clip number the largest of them has. A number a character does not have plays nothing and says so in
  the trace, once.
- A unit without a character still plays into the 16 one-second stand-ins, as before.
- A rule hears a motion by its number: `WHEN clip motion_2 starts THEN boost_power 20 for 60 frames`. Motions and
  timelines are numbered apart (Bond hears motion N as clip 32768 + N), so `WHEN clip IntroClip starts` hears
  `play_tl IntroClip` only, never `play_motion 1`.
  If a scene timeline has the same canonical `motion_N` name as an SA motion, rules refuse the ambiguous text
  instead of guessing. Rename the timeline to use either clip name in a rule. Selecting the timeline directly or
  specifying its numeric effect ID still works.
- `BondSaClipsShownSystem` copies Bond's clips into the rig's `ClipState` buffer after SA's `PlaybackSystem` and
  before `CpuPoseSystem`.

## Influence on a GameObject

Install Tl Unity Playback alongside Bond. A GameObject can play the clips without a SubScene, a baker, an entity or an ECS world. The Bond package still installs Entities. The optional grid uses the standalone `Gi.World` API from the Gi Entities package, which also installs Entities.

1. Put a Playable Director and a Tl Director on a GameObject. Create a Timeline and turn off **Play On Awake** while you set up the clips.
2. On the actor add **Tl > Influence > Aura** and **Tl > Influence > Mark**. Bind each Timeline track to the actor by dragging it onto the track header. Put simultaneous clips on separate tracks.
3. Add **Influence/Aura**, set Gain to 5 and keep the envelope at 1. While the clip plays, `aura.GainAt(director.Tick)` reads 5. Overlapping tracks add. It reads zero in a gap. A **Mark** leaves a pulse once on the first tick. `mark.Current` holds the count, summed gain and summed duration of marks started since playback began. Seeking backward replays from the start. Stopping or disabling the director clears the contributions.
4. With Gi 0.2.1 or later, add **Bond > Influence Grid** to the actor. Assign the Tl Director that plays its tracks. A director on the actor or a parent is picked automatically on enable. Set **Origin** to the lower left XZ corner of the field. **Width** is the side of the square stamp in cells. **Own Gain** is the emitter's strength between clips. Set it to zero to see only the clips.

After evaluating the Timeline, call `field.Sample(point)` with a world-space Vector3. The result is the signed strength in that cell. Each field owns a 64 by 64 Gi grid with one-unit cells and a separate world. Outside the grid the answer is zero. Multiple queries at the same tick read the same publication. An aura moves with the actor. A mark stays at its original position and fades over its ticks. Same-tick marks use Bond's summed gain and mean duration. A seek across a moving track uses the actor position at each start pulse. Scrubbing does not record a separate history of positions moved by other scripts.

Give each actor one Timeline director. When switching directors, release the previous tracks and assign the new director before evaluating its tracks. An automatically chosen director follows the actor when you reparent it. Changing directors drops the previous publication and pulses. If another system retires the private Gi world, the next sample starts a fresh field, even at the same tick. Previously published pulses require replay.

Disabling the Mark binding clears outstanding pulses. Disabling or destroying the field releases its Gi world. If you re-enable the field while the Timeline is running, seek back to the start to replay earlier marks. The field advances on samples and mark starts, so idle actors need no Update loop. Use the Influence playground below when many emitters must share one crowd field.

## The Influence playground: a Tl timeline leads a Gi crowd

A Leader walks a square. 600 followers crowd round it while it pulls, then go to the marks it left behind.
Three things drive it:

- **A Tl timeline moves the Leader and sets its pull.** Move clips walk it, an Aura clip says how hard it
  pulls, and Mark clips leave marks that fade.
- **Gi holds the field.** The pull, the marks and the followers' footprints are layers on one grid.
- **The followers walk up the field.** Each one reads the slope under it and steps that way.

Tl and Gi never see each other. bond's `BondInfluenceToGiSystem` copies the pull and the marks from Tl into
Gi. It runs by itself when both packages are installed: there is nothing to add.

### Designers: start here (no code)

#### 1. See it run

1. In Unity Hub, click **Add project from disk** and pick `bond/unity/BondPlayground`. It needs Unity
   7000.0.0a22 and Git.
2. In the **Project** window (bottom), open `Assets/BondInfluencePlayground/Influence Playground.unity`.
3. Press **Play** (top middle). The orange Leader walks a square, and the blue followers crowd round it.
4. To see the field, choose **Gi > Field Window** from the menu bar and pick the layer **Steer**.

Or choose **Bond > Play Influence Playground**: it opens the scene and the Field Window and presses Play.

Choose **Bond > Build Influence Playground** to open the existing scene or create it. Use
**Bond > Rebuild Influence Playground…** to regenerate both scenes after confirmation, or choose
**Save a Copy** to generate a separate pair. Use **Bond > Edit Crowd Settings** to select the existing Crowd asset.

#### 2. Change it

Tick the **Influence Playground Objects** checkbox in the **Hierarchy** (the list of objects, top left),
select **Leader**, and open **Window > Sequencing > Timeline**. Each row is a **track** and each block is a
**clip**. Click a clip and its fields show in the **Inspector** (right side):

| Clip (track) | Field | What it means | In the playground |
|---|---|---|---|
| **Move** (Walk the square) | **From**, **To** | where the Leader is when the clip starts and ends, in metres | the corners of a square 51.2 m wide |
| | **Ease** | how it gets from From to To over the clip | a straight line |
| **Aura** (Pull the crowd) | **Gain** | how hard it pulls at the top of the envelope, -16 to 16 | 16 |
| | **Envelope** | how the pull rises and falls over the clip, 0 to 1 | up in the first tenth, down in the last tenth |
| **Mark** (Leave marks) | **Gain** | how strong a mark is when it is left | 16 |
| | **Ticks** | how long it takes to fade, 60 per second | 600 (10 s) |

Drag a clip to move it in time, or drag its right edge to make it longer.

Try it: select `Assets/BondInfluencePlayground/Crowd/Crowd`, set **Speed** to 0 and press Play. Nobody moves.
Set it back to 8.

Every other setting (the crowd size, how far the pull reaches, how far apart followers keep, colours) is in
that folder's [`Designer Guide.md`](../../unity/BondPlayground/Assets/BondInfluencePlayground/Designer%20Guide.md).

#### Bond tells the Leader what to do

With sv installed too, **Bond > Build Influence Playground with Bond** makes
`Assets/BondInfluencePlayground/Influence Playground with Bond.unity`: the same Leader and crowd with the sv
playground's HUD. The Leader carries a **Bond Unit** (unit `leader`) and **Tl Also Plays** with two more
timelines, **Scatter** (an Aura of -32 for 3 s) and **Pull Hard** (16 for 6 s). Aura gains add up while
timelines play, so `When HitButton is pressed, then play_tl Scatter.` turns the pull into a push, and the
HUD's play_tl starts any of the three by name. The Bond clock runs every tl timeline in that world (see
"Rules play your own timelines"); Gi and the followers are not rewound with it. Steps are in that folder's
Designer Guide.

#### 3. Build it yourself, from an empty scene

These are the steps **Bond > Build Influence Playground** runs in code (`BondInfluencePlaygroundBuilder`).
Its PlayMode test checks the result. Use the numbers in the tables: they are the ones that make the crowd
gather.

**a. The project.** Start from Unity 7000.0.0a22 with the **Universal 3D (URP)** template: without URP
nothing draws. Add these lines to `dependencies` in `Packages/manifest.json`, with the commits that
`unity/BondPlayground/Packages/manifest.json` uses:

```json
"com.bond.unity": "file:<path to bond>/packages/com.bond.unity",
"com.gi.entities": "https://github.com/IAFahim/grid-influence.git?path=/unity/com.gi.entities#<gi commit>",
"com.tl.unity": "https://github.com/IAFahim/tl.git?path=/unity/com.tl.unity#<tl commit>",
"com.tl.pack.motion": "https://github.com/IAFahim/tl.motion.git#<tl.motion commit>",
"com.unity.entities.graphics": "7.0.0"
```

The Influence clips (Aura and Mark) come with `com.bond.unity`. If the project still lists `com.tl.pack.influence`, remove that line, or the two assemblies clash. You need every line: a Git package cannot pull in another Git package. On the first load, Tl writes one
menu file per clip into `Assets/Tl Generated/Editor` and recompiles once.

**b. The Gi profile: the space everything shares.**

1. In the **Project** window, right-click and pick **Create > Gi > Profile**.
2. In its Inspector, set **Axes** to **Xz**. Under **Grids**, click **+** and set **Power** 7,
   **Origin** (-64, -64), **Size** 128. That is a 128 m square with 128 cells a side.
3. Click **Add Persistent**, then **Add Transient**, then **Add Sum**, in that order. They start as
   **Persistent 1**, **Transient 1** and **Sum 1**. Open each one and type a new **Name**: **Pull**,
   **Crowding** and **Steer**, as in the playground. The steps below use those names.
4. Open **Steer** and set:

| Field | Value | Why |
|---|---|---|
| **First** | Pull | the Leader's pull |
| **First Weight** | 1 | |
| **Second** | Crowding | the followers' footprints |
| **Second Weight** | -1 | footprints push the others away; more negative keeps them further apart |

**c. Two stamps: the shapes that go into the field.**

1. Right-click in the **Project** window and pick **Create > Gi > Stamp**. Do it twice.
2. Set them up:

| Stamp | Shape | Size (metres) | Value |
|---|---|---|---|
| **Leader Pull** | Cone | Radius 40 | 100 |
| **Footprint** | Box | Width 3, Height 3 | 40 |

3. Drag both into the profile's **Stamps** list. A stamp that is not on the list cannot be used.

**d. The binding: what the followers read.** Nothing to do yet. The follower's **Gi Sensor Authoring**
(step i) shows a red box until the profile has a row that writes the slope it reads, and its
**Fix bindings** button adds the row. Without it, the followers read a slope of 0 and stand still. The
row it adds is:

| Field | Value |
|---|---|
| **Kind** | Gradient |
| **Layer** | Steer |
| **Gradient** | `Gi.Entities.GiSensorGradient`, then `Gradient` |

**e. The scenes.**

1. Choose **File > New Scene** and save it.
2. In the **Hierarchy**, right-click on empty space and pick **New Sub Scene > Empty Scene...**. Save it.
   Everything in steps f to i that says "in the SubScene" goes inside it.
3. In the SubScene, right-click > **Create Empty**, name it **Gi Profile**, click **Add Component** and add
   **Gi Profile Authoring**. Set **Profile** to your profile.

**f. The Leader's timeline.**

1. In the **Project** window, right-click and pick **Create > Tl > Timeline**. Name it **Leader Timeline**.
2. With it selected, set **Tl > When it ends** to **Loop** in the Inspector.
3. Double-click it. The **Timeline** window opens.
4. Click **+** (top left of the track list) and pick **Motion/Move**. Right-click the new track and pick
   **Add Tl Clip**. Do that four times. Set each clip's **Start** and **Duration** in the Inspector:

| Clip | Start (s) | Duration (s) | From | To |
|---|---|---|---|---|
| Side 1 | 0 | 12 | (-25.6, 1.5, -25.6) | (25.6, 1.5, -25.6) |
| Side 2 | 12 | 12 | (25.6, 1.5, -25.6) | (25.6, 1.5, 25.6) |
| Side 3 | 24 | 12 | (25.6, 1.5, 25.6) | (-25.6, 1.5, 25.6) |
| Side 4 | 36 | 12 | (-25.6, 1.5, 25.6) | (-25.6, 1.5, -25.6) |

   On each one, click **Ease** and draw a straight line from (0, 0) to (1, 1).
   **Motion/Step** is the relative form: its clip moves the object by **By** from wherever it stands (a hop back
   is **By** (0, 0, -2)), lands on the full offset on its last frame, and walks the same path back when the
   timeline plays in reverse. It adds to a **Motion/Move** on the same object, after it.
5. Click **+** and pick **Influence/Aura**. Add one clip: **Start** 0, **Duration** 36, **Gain** 16, and an
   **Envelope** with keys at (0, 0), (0.1, 1), (0.9, 1) and (1, 0).
6. Click **+** and pick **Influence/Mark**. Add four clips, at **Start** 6, 18, 30 and 42, each
   **Duration** 0.17, **Gain** 16 and **Ticks** 600.

**g. The Leader.** In the SubScene:

1. Right-click > **3D Object > Capsule**. Name it **Leader** and set its **Scale** to 1.5.
2. **Add Component > Gi Emitter Authoring**:

| Field | Value | Why |
|---|---|---|
| **Profile** | your profile | |
| **Layer** | Pull | |
| **Stamp** | Leader Pull | |
| **Gain** | 0 | the Aura clip adds its gain to this while the game runs; with 0 the Leader pulls only during the clip |
| **Moves** | on | it walks |

3. **Add Component > Playable Director**. Set **Playable** to **Leader Timeline** and tick **Play On Awake**.

**h. The crowd settings.** In the **Project** window, right-click and pick
**Create > Bond > Influence Playground > Crowd Settings**. Leave its numbers as they are (Count 600, Spawn
Radius 30, Speed 8, Wander 0.35, Speed Spread 0.3, Seed 1). You set its prefab in step i.

**i. The follower.**

1. In the main scene (not the SubScene), right-click > **3D Object > Capsule**. Name it **Follower**, set its
   **Position** y to 0.8 and its **Scale** to 0.8.
2. Add these components:

| Component | Field | Value |
|---|---|---|
| **Gi Sensor Authoring** | Profile, Layer | your profile, **Steer** |
| | Gradient, Moves | on, on |
| **Gi Splat Authoring** | Profile, Layer, Stamp | your profile, **Crowding**, **Footprint** |
| | Gain | 1 |
| | Moves | on |
| **Bond Follower Authoring** | Crowd | your Crowd Settings |

   The Gi Sensor shows a red box: the profile has no row that writes the slope. Click **Fix bindings**
   on it, and the box goes away (step d).
3. Drag **Follower** from the **Hierarchy** into the **Project** window to make a prefab. Then delete it from
   the Hierarchy.
4. Select the Crowd Settings and set **Follower Prefab** to the prefab. The Inspector shows no warnings when
   everything is right.
5. In the SubScene, right-click > **Create Empty**, name it **Crowd**, put it at (0, 0, 0) and add
   **Bond Crowd Spawner Authoring** with **Crowd** set to your Crowd Settings. When it is selected, a disc
   shows where followers start.

**j. The camera, then Play.** Select **Main Camera** and set **Position** (0, 128, 0), **Rotation**
(90, 0, 0), **Projection** Orthographic, **Size** 64 and **Far** 256. Press **Play**.

#### 4. Nothing moves? Check these

- **The followers stand still.** The profile has no binding that writes the slope (step d). The follower's
  Gi Sensor shows a red box, and **Fix bindings** adds the row.
- **The followers spread out instead of gathering.** Crowding beats the pull: make **Steer > Second Weight**
  less negative, or lower the footprint's **Gain**.
- **The Leader does not move.** The Playable Director has no Playable, **Play On Awake** is off, or the Leader
  is not in the SubScene.
- **The Leader moves but pulls nothing.** Its Gi Emitter is on the wrong layer, or the Aura clip's Gain is 0. An object
  that plays Influence clips with no Gi Emitter Authoring at all gets a Console warning naming it.
- **A Gain above 16 does nothing more.** Gi stops at 16, counting the clip's Gain plus the emitter's own Gain; the
  Console says so once per object. Raise the **Value** of the Leader Pull stamp instead.
- **The Console says "has no Crowd" or "no Follower Prefab".** Assign what it names. That object bakes nothing
  until you do.
- **Nothing draws at all.** The project has no URP pipeline (step a).
- **Dragging the playhead does not move the Leader.** Tick the SubScene's checkbox in the Hierarchy to open it.

## What you see

**Arena.** 24 units. The capsule is the hero (team 0, blue) and the spheres are enemies (team 1, pink). The colour shows the unit's current state: red flash = hit, green flash = healed, cyan = shielded, orange = thorns.

**Top bar.** Frame number, state hash, time scale, hero HP / shield / thorns, and Burst status:

| Status | Meaning |
|---|---|
| `BURST: ON` | The step jobs ran as Burst-compiled code. |
| `BURST: FALLBACK` | They ran as managed code. Something stopped Burst. |
| `BURST: IDLE` | No step has run yet. |

**Left: presets.** Each button runs one scenario.

| Preset | What it does |
|---|---|
| Fireball Barrage | A Hit command on a set of targets, 45 damage each. |
| Reactive Thorns | Arms `WHEN input Hit THEN Thorns 35 for 180 frames`. Press **Strike Target** afterwards: the hero turns orange and keeps Thorns for 180 frames. |
| Low-HP Shield | Arms `WHEN event LowHealth starts IF Shield = 0 THEN Shield 80 for 45 frames`. Strike the hero below 25% health and it turns cyan. |
| Slow-Mo Timeline | A host grant on `BondPorts.TlSetSpeed`: the arena runs at 0.25x for 120 frames, then returns to 1x. |
| Loop Trap Demo | Arms two rules that would feed each other (LowHealth → Shield → Shielded → Nuke → LowHealth). The loop check reports the cycle. At confidence 7500 the rule waits for **Confirm** instead of arming silently. |
| Rewind -30f & Replay | Rewinds 30 frames, replays them, and checks that the state hash matches. |

**Middle: rules and commands.**

- **Rule box + Analyze & Arm Rule.** Type a rule as exact text, for example `WHEN input Hit IF Health < 50% of MaxHealth THEN Shield 80 for 60 frames`, or in words, for example `When Hit is pressed, if Health is below 50% of MaxHealth, then Shield 80 for 60 frames.` You get back:
  - the canonical form, i.e. how the core reads the rule back (`2/4 of` becomes `50% of`, conditions come in a fixed order);
  - the same rule in words, under it. The words are for reading; what you confirm is the exact text;
  - the loop badge;
  - the rule's id, if the rule armed.
- **Confidence slider.** How sure the issuer is, in basis points. Strike Target is a low-risk verb:
  - at 8500 or above it is applied at once;
  - from 6000 to 8499 it waits for Confirm;
  - below 6000 it is rejected.

  Medium-risk verbs (arming a rule) need 9500 to be applied at once and 6500 to be asked.
- **Strike Target (-25 HP).** Sends a Hit command to the hero.
- **Confirm Pending / Cancel Pending.** Resolves a command that is waiting for a decision.

**Right: state.**

- **Live grants.** Every open grant: what it is, its amount and when it expires. Each one has a **Revoke** button.
- **Trace tape.** Every admit, reaction and rewind, with its verdict and reason.

**Bottom: time.**

| Control | What it does |
|---|---|
| Pause / Play | Stops or resumes stepping. |
| +1f | Steps one frame. |
| -30f Replay | Same as the Rewind preset. |
| Reset | Rebuilds the arena from frame 0. |
| Timeline Scrub | Rewinds to any frame in about the last 500 (the snapshot ring holds 512). |

## Writing rules

The grammar (from `docs/BOND-CORE.md`, section 3b):

```text
rule    :=  WHEN trigger [ON class] [IF cond {AND cond}] THEN effect {AND effect} [ONCE]
trigger :=  event NAME (starts|ends)  |  input NAME  |  clip NAME (starts|ends)  |  area NAME (entered|left)
        |   touch NAME (starts|ends)  |  trigger NAME (entered|left)  |  value NAME (drops|rises)
class   :=  unit NUMBER  |  template NAME  |  holders of NAME
cond    :=  NAME cmp NUMBER  |  NAME cmp RATIO of NAME  |  [not] in NAME          cmp: <  <=  >  >=  =  !=
effect  :=  NAME [NUMBER] [for NUMBER frames] [to other] [with NUMBER]             RATIO: 20%  or  3/7
```

These are the names the playground arena knows:

| Kind | Names |
|---|---|
| Events | `LowHealth`, `Shielded`, `Invisible`, `Enraged` |
| Inputs | `Hit`, `Cast`, `TimelinePulse` |
| Clips | `Intro`, `Barrage`, `SlowMo` |
| Areas | `Arena`, `Center` |
| Lanes | `Health`, `MaxHealth`, `Shield`, `Speed`, `Thorns`, `PosX`, `PosY`, `Invuln` |
| Verbs | `Hit`, `Heal`, `Shield`, `Thorns`, `Speed`, `Invisible`, `MoveTo`, `SlowMo`, `Nuke`, `RevokeShield`, `RevokeAll`, `DamagePulse`, `AreaEnter`, `AreaLeave`, `ArmReactor`, `Undo` |
| Templates | `Hero`, `Knight`, `Turret` |

`value NAME drops` (in words: "When Health drops") fires on a unit whose sv value went down in that frame, and `rises` when it went up: "hit taken" is `WHEN value Health drops`. Bond's sv driver reads only the lanes an armed rule listens to, rewinds and replays them exactly, and never fires a newly armed rule on an older change. The sv playgrounds have it; the arena playground has no sv values to watch.

A rule is refused before it arms if it is malformed, or if it uses a name the arena doesn't have. It is also refused if one of its effects falls outside the verb's limits: each verb has a minimum and maximum amount and a maximum duration, set in `BondPlaygroundConfig`. A rule that closes a loop still arms (the depth cap stops it at run time), but the loop badge shows the cycle before you arm it.

## Layout

| Path | What it is |
|---|---|
| `Bond.Core`, `Bond.Author` | Synced copies of `src/Bond.Core` and `src/Bond.Author`. Don't edit them here. |
| `Bond.Unity/BondArenaRuntime.cs` | The arena: unit lanes, verb table, cause table, the host sink that applies ops, rewind snapshots. All unmanaged. |
| `Bond.Unity/BondBurstJobs.cs` | The Burst jobs that step, observe and rewind the arena. |
| `Bond.Unity/BondLockstepController.cs` | The MonoBehaviour that owns the arena, steps it at a fixed rate, runs presets and draws the units. |
| `Bond.Unity/BondPrestepSystem.cs`, `BondPoststepSystem.cs`, `BondComponents.cs` | ECS path. The systems run only when the controller requests a step, so the arena never advances twice in one frame. |
| `Bond.Unity/BondAuthorHelper.cs` | Managed authoring calls: analyse a rule, arm it, list live grants. |
| `Bond.Unity/UI/` | HUD (`BondPanel.uxml`, `.uss`, `BondPanelController`). |
| `Bond.Unity.Timeline/` | Optional `BOND_TL_UNITY`-gated `tl.unity` track/clip (`BondCommandClip`), Burst `BondCueSystem`, and `BondTlHost : IHostOpHandler` with exact snapshot/restore. |
| `Bond.Unity.Sv.Tl/`, `Bond.Unity.Sv.Gi/`, `Bond.Unity.Sv.Sa/` | Optional isolated host-library bridges (`Bond.Unity.Sv.Tl`, `Bond.Unity.Sv.Gi`, `Bond.Unity.Sv.Sa`), auto-attached by `BondSvLegoSession` with no cross-library coupling. |
| `Bond.Unity.Sv.Py/` | Optional (`com.iafahim.py` installed, `BOND_PY`) py physics bridge `Bond.Unity.Sv.Py`: `BondSvPyBridge` wraps the synced `PyBondBridge.cs` (ports 104 to 110, contact and trigger edges, py snapshots on rewind) and builds the stage from a `BondPyStageSettings` asset (ground, trigger pad, teleport anchors, one box per unit). `BondSvLegoSession` attaches it when the world settings' *Physics Stage* is set, and the playground draws each unit where its py body is. `bash eng/py-unity.sh` adds py to `unity/BondPlayground` (`remove` takes it out; never commit the manifest while it is in). |
| `Bond.Unity.Sv.SaScene/` | `Bond.Unity.Sv.SaScene` (with `com.sa.unity`): `play_motion` on a Bond Unit's own SA character, shown in its `ClipState` buffer. |
| `Bond.Unity.Sv.Tl/BondTlStage.cs`, `BondTlClock.cs` | Rules on the scene's own timelines: the names, the requests, the clip edges and the snapshots; and the rate manager that lets tl run only the ticks Bond's frames allow. |
| `Bond.Unity.SvLego/BondUnitAuthoring.cs`, `Bond.Unity.SvLego.Editor/BondUnit*.cs`, `Bond.Unity.Sv.Tl.Editor/` | The *Bond Unit* component, its baker and Inspector, and *Bond > Build Timeline Unit Playground*. |
| `Tl.Pack.Influence/` | Optional (`com.tl.unity` installed): the Tl clips Influence/Aura and Influence/Mark and their `Emission` column, assembly `Tl.Pack.Influence`. Tests in `Tl.Pack.Influence.Tests`. |
| `Bond.Unity.Tl.Gi/` | Optional (`com.tl.unity` and `com.gi.entities` installed) `BondInfluenceToGiSystem`: Tl drives Gi. An entity with the clips' `Emission` column and a `GiEmitter` gets its emitter's own authored gain plus `Emission.AuraGain` whenever the aura changes (clamped to Gi's ±16, with one Console warning per entity when it clamps; the authored gain is kept in `BondEmitterOwnGain`, so an idle clip leaves the emitter at its own gain). `BondInfluenceWarningSystem` warns once when objects play Influence clips without a `GiEmitter`, and each mark the timeline leaves becomes one Gi pulse at the entity's `LocalToWorld` position (x, z) that fades out over the mark's ticks. Two marks in one tick become one pulse with the summed gain. The clip adds to the emitter's gain; it no longer replaces it. A Tl rewind sends no pulse; rewind Gi alongside Tl (as `BondSvLegoSession` does) when marks must disappear too. |
| `Bond.Unity.Editor/` | *Bond > Build Playground Scene* and *Bond > Bond Studio*. |
| `Bond.Unity.Timeline.Editor/` | Optional `BOND_TL_UNITY`-gated showcase timeline asset builder (`BondShowcaseTimelineBuilder`). |
| `Bond.Unity.InfluencePlayground/` | Optional (`com.tl.unity` and `com.gi.entities` installed) crowd for the Influence playground: `BondCrowdSettings`, the follower and spawner authoring, `BondCrowdSpawnSystem`, `BondFollowSystem` (walks up the sensed Gi slope) and `BondInfluencePlayerSmoke` (`-bondInfluenceSmokeSeconds`). |
| `Bond.Unity.InfluencePlayground.Editor/` | Their bakers and the *Crowd* Inspector; `Bond.Unity.InfluencePlayground.Builder/` holds *Bond > Build Influence Playground*, *Bond > Play Influence Playground* and `BondInfluencePlayerBuild` (also needs `com.tl.unity` and `com.tl.pack.motion`). |
| `*.Tests*` | EditMode and PlayMode tests (see below). |

## Tests

With `com.sv.unity.v4` installed, two more test assemblies run (`Bond.Unity.Sv.Tests.EditMode`, `Bond.Unity.Sv.Tests.PlayMode`):

| Test | What it proves |
|---|---|
| `BondDrivesTheLegoSvWorldAroundSvStepSystem` | Through the ECS systems on the real Lego sv world: Bond and sv count the same frames; a pack rule fires on an input edge and its grant lands in sv; a hit goes through sv's rules; rewind 30 frames and replay gives the same sv digest and Bond state, with an input pressed inside those 30 frames; the timed grant closes after 180 frames. |
| `EveryPackRuleHasItsRowsHashAndArms` | Each rule of `rules.bond.json` parses in Unity to its row's hash and arms. |
| `GoingBackFurtherThanTheStartKeepsTheCast` | Going back further than the start stops at frame 1, with every unit still there, and replays to the same digest. |
| `WordsAndExactTextArmTheSameRule` | A rule in words and in exact text check to the same exact text and arm; an unknown name is refused; the loop trap is reported. |
| `APlayersUnsureCommandWaitsForConfirm` | A Player's hit at 5000 bp waits for Confirm and does nothing until then; at 1000 bp it is refused. |
| `SvPlaygroundSceneRunsAndTheHudDrivesIt` | The built scene runs on its own through the ECS systems; the HUD has a row per unit and a button per verb; a verb button hits a unit in sv; a rule typed in words arms and fires; rewind and replay from the HUD gives the same digest. |
| `TheCastTheSpeedAndTheHistoryComeFromTheWorldSettings` | A three-unit cast with a named unit, 16 frames of history, 7 steps per second and start paused all reach sv and Bond; a rewind reaches exactly the history and replays to the same digest; a 300-frame history grows Bond's window to 512. |
| `AnEmptyCastRefusesCommandsInsteadOfThrowing` | With no units a command is refused (`NoTarget`) and an input does nothing. |
| `DisposingTheEcsWorldReleasesTheDriverItsHandleHeld` | Destroying the ECS world frees the GCHandle the Bond driver was published with. |
| `TheSettingsAssetsDriveTheSceneAndTheHudInTwoWorldsSideBySide` | Changed World and Look assets show in the scene and the HUD (cast, body width, ring radius, healthy colour, issuer, confidence, starter rule, speed range, rewind button). Two playgrounds in two ECS worlds: one paused, the other runs; disposing one world leaves the other running. |
| `AMissingSettingsAssetSaysWhatToAssignAndStartsNothing` | A playground without its World Settings logs an error naming it and starts nothing. |
| `RecordedNeedleCallsGoThroughTheConfidenceGateIntoSv` | Needle installed: recorded calls (`hit beast 30` at 0.62 from a Player waits, then is confirmed and lands on the beast; `my_target` at 0.93 lands on the HUD's target; 0.1 is refused for low confidence; a name no unit has is refused). |
| `ThePlayerSchemaHasEverySpokenVerbAndNoRuleTools` | Needle installed: the schema Needle sees has the 11 spoken verbs, none of the 14 unspoken ones and no `rule_*` tool. |
| `AClipHeldToTalkIsWrittenDownAndSentToNeedle` | Needle and Whistle installed: needle-cs's recorded clip goes through push-to-talk and Whistle (the words contain "speed of sound", as needle-cs's own test checks), lands in the words box and is answered by Needle. Skipped without the models or the clip. |
| `ASpokenCommandHitsTheBeastInSv` | Needle and Whistle installed: `tests/audio/hit-the-beast-for-thirty.wav` (Kokoro 82M, Apache-2.0) goes through push-to-talk; Whistle writes "hit the beast for thirty.", it is sent as "hit the beast for 30.", Needle 3 answers hit, and the beast's health drops while the HUD's target is untouched. |
| `RecordedNeedleReplySurvivesBufferReuseAndHitsTheNamedUnit` | Binds a recorded hit, copies it through a Needle reply buffer, clears the buffer and checks that sv applies the hit to the named unit. Runs without a scene, model or audio clip. |
| `ASentenceTypedInTheHudReachesSvThroughTheRealModel` | Needle and its model installed: "hit the beast for 30" typed into the words scene goes through Needle 3 and Bond and lowers the beast's health. Skipped without the words scene or the model. |
| `SvSmokeRunGivesTheSameLineTwiceAndReplaysExactly` | The scripted sv run a player makes (`BondSvPlayerSmoke`) gives the same `BOND_SV_SMOKE` line twice, and its rewind and replay land on the same sv digest and Bond state. |
| `SvPlaygroundScreenshot` | Not a check. With `BOND_SCREENSHOT=<file>.ppm` and an editor run without `-nographics`, writes a picture of the running playground. |

With `com.tl.unity` installed (`Bond.Unity.Timeline.Tests.EditMode`), and with `com.sv.unity.v4`, `com.tl.unity`, `com.gi.entities`, and `com.sa.motion.unity` installed (`Bond.Unity.SvBridges.Tests.EditMode`):

| Test | What it proves |
|---|---|
| `BondTlHostHandlesEveryVerbAndEmitsClipEdgesAndRewindsExactly` | `BondTlHost` drives `tl.unity` entities across every `BondPorts.Tl*` verb, emits `ClipStart`/`ClipEnd` edges, and snapshot-rewinds bit-exactly. |
| `BondTlWorldReadsTheRealTickOfARowThatStoresItAgainstAClock` | `BondTlWorld.TickOf` and `PlayingSummary` give a timeline's real tick when tl stores it against a clock, as its lazy and packed rows do. |
| `ShowcaseClipBakedInCodeAdmitsAsIssuerTimelineAndRewindsWithoutDoubleSubmit` | Baked `[TlClip("Bond/Command")]` tracks admit via Burst `BondCueSystem` as `IssuerTimeline`, rewind on backward scrub, and replay without double-submitting. |
| `BondCommandClipRegistersMenuStub` | `BondCommandClip` registers its Timeline `+` menu stub through `TlMenuStubFiles.Wanted()`. |
| `SessionAutoAttachesTlGiAndSaBridges` | `BondSvLegoSession` attaches `BondSvTlBridge`, `BondSvGiBridge`, and `BondSvSaBridge` via reflection without cross-library references. |
| `EveryLegoHostVerbIsTakenByABridgeAndAPortNoneTakesIsNot` | Each Lego verb's host port is taken by an attached bridge (`BondDriver.HostTakes`), `GiStamp` included, and `KernelSetParam` is not. py's ports (`launch`, `teleport`) are left to `Bond.Unity.SvPy.Tests.EditMode`: without a *Physics Stage* no bridge takes them. |
| `PlayTlDrivesTlUnityEntitiesRaisesClipEdgesAndRewindsExactly` | `play_tl` drives `tl.unity` entities, raises `ClipStart` edges into `sv`, rewinds prior to execution, and replays to the same hash and tick. |
| `PlaceAuraDrivesGiEntitiesRaisesAreaEnterAndRewindsExactly` | `place_aura` drives `com.gi.entities`, raises `AreaEnter` into `sv`, and restores/replays its Gi world snapshot identically. |
| `WithoutABondGiAuraInTheSceneAurasGoToBondsOwnField` | With no Bond Gi Aura in the scene world, the session attaches the private `BondSvGiBridge`. |
| `ABondGiAuraSendsAurasToTheScenesFieldAndHoldsThemWhileThatFieldIsNotRunning` | With a Bond Gi Aura, the session attaches `BondSvGiSceneBridge`, and an aura sent while the scene has no running Gi field is held back and counted, not written anywhere. |
| `PlayMotionDrivesSaAnimationAndRewindsExactly` | `play_motion` drives `com.sa.motion.unity` `Playback`, rewinds cleanly, and replays to the exact normalized time. |
| `ARuleOnAMotionHearsOnlyTheMotionAndARuleOnATimelineOnlyTheTimeline` | `WHEN clip motion_1 starts` fires on `play_motion 1` and `WHEN clip IntroClip starts` on `play_tl 1`, never the other way round. |
| `UndoStopsTheMotionAndRemoveAuraTakesTheAuraAway` | `undo` takes back a `play_motion` grant and stops its clip; `remove_aura` takes the target's aura out of the field. |
| `MultiLibraryEcsRewindAndReplayIsBitExactAcrossSvTlGiSaAndBond` | Driven through `SvStepSystem`, `BondSvApplySystem`, and `BondSvObserveSystem`, `sv`, `tl.unity`, `Gi`, `SA.Animation`, and `Bond` rewind and replay bit-exactly. |

With `com.tl.unity` and `com.gi.entities` installed (`Bond.Unity.Tl.Gi.Tests.EditMode`):

| Test | What it proves |
|---|---|
| `TheAuraAddsToTheEmittersOwnGainAndMarksReachGisPulseQueueAtTheEntity` | In an ECS world: an aura gain is added to the emitter's own gain in `GiEmitter.Gain` (an idle clip leaves the own gain) and leaves an entity without `Emission` alone; a mark becomes one fading Gi pulse at the entity's x and z with its layer, stamp, gain and ticks; an unchanged column sends nothing. |
| `AMarkLeftOnTheTimelineIsSentToGiOnceAndARewindSendsNothing` | A mark is sent once, a rewind to fewer marks sends nothing, and two marks in one tick become one pulse with the summed gain and the mean ticks. |
| `AnAuraPastGisLimitIsWrittenAsTheLimitAndSaidOnce` | The clip's gain plus the emitter's own past 16 is written as 16 and warned about once. |
| `AnAuthoredEmitterIsNotMissingWhenEnabledOrPaused` | A present `GiEmitter` can be active or paused without triggering the missing authoring warning. |
| `InfluenceClipsWithoutAnEmitterAreSaidOnce` | An object with Influence clips and no `GiEmitter` gets one Console warning naming it. |
| `ATimelineGainPastGisSixteenIsClampedToItNotWrapped` | A timeline gain past Gi's ±16 is clamped to it, never wrapped, so the emitter's gain is the one Gi applies. |

With `com.sv.unity.v4` and `com.iafahim.py` installed (`Bond.Unity.SvPy.Tests.EditMode`):

| Test | What it proves |
|---|---|
| `EveryUnitStandsOnThePyGroundOnItsRing` | With a *Physics Stage*, the session attaches the py bridge and every cast unit has a py body on the ground at its place. |
| `LaunchLiftsTheTargetAndRewindPutsItBack` | `launch` (port 104) lifts only its target, and *Back* puts the body back. |
| `TeleportToTheMiddleEntersThePadAndArmedTriggerRuleFires` | `teleport 0` (port 110) moves a unit into the trigger pad, and an armed `WHEN trigger Pad entered` rule fires. |
| `NoStageNoPhysics` | Without a *Physics Stage* the session runs as before. |

The Influence playground's wiring (`Bond.Unity.InfluencePlayground.Tests.EditMode`, same packages):

| Test | What it proves |
|---|---|
| `TheSpawnerBakesTheCrowdSettingsAndTheFollowerItsSpeedAndWander` | Count, Spawn Radius, Seed and Speed Spread reach the spawner; Speed and Wander reach the follower, with a non-zero random seed. |
| `ASpawnerWithoutCrowdSettingsSaysWhatToAssignAndBakesNothing` | A spawner with no Crowd logs an error naming it and bakes no spawner. |
| `ACrowdWithoutAFollowerPrefabSaysWhatToAssignAndBakesNothing` | Crowd settings with no Follower Prefab log an error naming them and bake no spawner. |
| `AFollowerWithoutAGradientSensorSaysWhatToAddAndBakesNothing` | A follower without a gradient Gi Sensor logs an error and bakes no follower. |
| `TheCrowdInspectorNamesAProfileWithoutTheGradientBindingAndIsQuietWithIt` | The *Crowd* Inspector flags a profile with no binding that writes the sensed slope, is quiet once there is one, and notes Speed 0. |

With `com.sv.unity.v4`, `com.tl.unity` and `com.tl.pack.motion` installed (`Bond.Unity.Sv.Tl.Tests.EditMode`, `Bond.Unity.Sv.Tl.Tests.PlayMode`):

| Test | What it proves |
|---|---|
| `ARulePlaysTheScenesTimelineByNameAndHearsItStartAndEnd` | A baked object's own timeline starts from a rule, moves it, and raises one `ClipStart` and one `ClipEnd`; it lasts as long as it was drawn and leaves no grant; a rule on the clip's end fires. |
| `RewindAndReplayGiveTheSameBits` | At 20, 50, 60 and 120 frames per second, going back and running on gives the same transform, playback, edges and sv digest on every frame, also when the first run was pulled by Unity's fixed step and the replay was not. |
| `AReplayFromBeforeTheStartPlaysItAgain`, `GoingBackBeforeTheStartPutsTheObjectBack` | A rewind past the start puts the object back, and the replay plays it again to the same bits. |
| `AnExactRuleWithSceneNamesChecksToItselfAndToTheSameHash`, `ATimelineWithSpacesInItsNamePlaysAndIsHeard` | Rules with scene names, also with spaces, go to words and back to the same text and hash, and play. The numbered stand-ins are not made. |
| `ARewindAndReplayShowsTheSameTickAsBefore`, `AReplayInsideAReplayKeepsTheOutersTick`, `ARefusedRewindMovesNothing`, `TheOldestFrameOfTheWindowCanStillBeRestored` | A replay ends on the tick that was on screen, not one or two behind; a rewind that another bridge refuses changes nothing; the whole history window works. |
| `ARestartRightAfterTheEndIsHeardAsEndThenStart` | A timeline that ends and starts again between two frames is heard as an end, then a start, so a held grant of the second run stays. |
| `ATimelineWhoseObjectIsGoneEndsAgainInTheReplay`, `ARewindPastTheLoadingOfAnotherObjectIsRefused` | A destroyed object's end comes again in the replay; going back past a load or a removal is refused with the reason. |
| `ARuleWithoutATargetPlaysNothing` | `play_tl Retreat to other` with nobody else involved plays on no unit. |
| `StopTlStopsItAndAGrantedPlayEndsWhenItIsTakenBack` | `stop_tl` and a revoked grant both end it. |
| `ARuleThatNamesATimelineTheSceneDoesNotHaveIsRefusedAndListsTheOnesItHas` | An unknown name is refused with the scene's list; pack rules keep their hashes. |
| `ClosingTheSessionPutsTheSceneAndTheClockBack`, `ClosingPutsTheRestBackWhenOneObjectIsGone`, `ClosingRunsNoTimelineWhenThereIsNothingToStop`, `TheWorldMayCloseBeforeTheSession` | Ending the playground gives back tl's clock and the objects' places; a world that closes first is safe. |
| `ARulePlaysTheDesignersTimelineInTheRealSceneAndRewindPutsItBack` | The built scene in Play mode: SubScene loading, HUD, rule, movement, edges, rewind, pause, *Return* and Reset. |

With `com.sv.unity.v4`, `com.sa.motion.unity` and `com.sa.unity` installed (`Bond.Unity.Sv.Sa.Tests.EditMode`):

| Test | What it proves |
|---|---|
| `PlayMotionUsesTheLengthOfTheCharactersOwnClip` | A unit with an SA character plays at the baked clip's own length, and the stand-in leaves that unit alone. |
| `TheRigShowsWhatBondPlays` | `BondSaClipsShownSystem` puts Bond's clip and phase into the rig's `ClipState` buffer. |
| `ClipEdgesNameTheUnitsSlotAndTheMotionRange` | `ClipStart` comes from the unit's sv slot and in the motion range, so rules about that unit and that motion hear it. |
| `GoingBackShowsTheSamePoseExactly` | After a restore and the same frame again, the rig shows the same clip and the same phase bit for bit. |
| `AMotionTheCharacterDoesNotHaveIsRefusedOnceInTheTrace` | A clip number past the character's list plays nothing and says so once. |
| `EndingThePlaygroundGivesTheRigBackItsOwnClips` | Closing the bridge removes Bond's buffer and puts back the clips the rig had. |

In Play mode, on the built playground (`Bond.Unity.InfluencePlayground.Tests.PlayMode`, also `com.tl.unity`):

| Test | What it proves |
|---|---|
| `TheLeaderTimelineWalksPullsTheCrowdInAndLeavesMarksInGi` | Count followers spawn; the Aura clip's envelope drives the Leader's Gi gain to the clip's Gain and back to 0; the Move clips walk the square; marks reach Gi; under the Leader the field is clip Gain × Leader Pull Value before any mark, and a mark stays after the pull ends; the crowd's median distance to the Leader falls below 0.6 of where it started. |
| `ACrowdSpeedOfZeroLeavesEveryFollowerWhereItSpawned` | Crowd Speed 0: no follower moves. |
| `TheCrowdCountIsHowManyFollowersSpawn` | Crowd Count 100: 100 followers. |
| `AnAuraGainOfZeroNeverRaisesTheLeadersPull` | An Aura clip Gain of 0: the Leader's Gi gain stays 0. |


bond's project `unity/BondPlayground` already lists the package in `"testables"`. In another project, add the package to `"testables"` in its `manifest.json`. Then use *Window > General > Test Runner*, or run them from the command line:

```
Unity -batchmode -nographics -projectPath <project> -runTests -testPlatform EditMode -testResults <abs>/edit.xml -logFile <abs>/edit.log
Unity -batchmode -nographics -projectPath <project> -runTests -testPlatform PlayMode -testResults <abs>/play.xml -logFile <abs>/play.log
```

Leave out `-quit` when you pass `-runTests`. Use absolute paths for the result and log files.

| Test | What it proves |
|---|---|
| `BurstProbeRunsUnderBurstAndNeverFallsBackToManaged` | The step job really runs as Burst code. |
| `EcsSystemsRunUnderBurstWithZeroWarmAllocations` | 32 warm frames through the ECS systems allocate 0 bytes. |
| `Rewind60FramesAndReplayMatchesStateHashExactly` | Rewind plus replay lands on the same state hash. |
| `RuleTextRoundTripAndLoopDetectionMatchCoreAndAuthor` | Parse → write → parse gives the same canonical bytes, the rule typed in words gives the same canonical text, and a 2-rule loop is found. |
| `BuildBatchAssetsExistAndAreValid` | The builder writes every playground asset. |
| `LockstepControllerStepsRewindsAndTriggersAllPresets` | All six presets do what they claim. |
| `EcsModeOnlyStepsWhenTheControllerSteps` | Pause really pauses in ECS mode (no double step). |
| `HudPanelUxmlLoadsAndBindsToController` | The HUD loads and its labels update. |
| `PlaygroundSceneRunsOnItsOwnWhenPlayed` | The built scene runs with nothing else in it: frames advance, units move, the Timeline plays. Skipped if the scene was not built. |
| `SmokeRunMatchesTheScriptedHash` | The fixed 600-frame script that a player runs gives the same state hash twice in the Editor. Its `BOND_SMOKE` line is the number a player build must match. |

## Player build

`BondPlayerBuild.BuildLinux` builds the playground scene as a Linux player. `-bondBackend` is `coreclr` (the default) or `il2cpp`:

```
Unity -batchmode -nographics -quit -projectPath <project> -executeMethod Bond.Unity.Editor.BondPlayerBuild.BuildLinux -bondBackend il2cpp -bondBuildOut /abs/out/BondPlayground.x86_64 -logFile /abs/build.log
/abs/out/BondPlayground.x86_64 -batchmode -nographics -bondSmokeFrames 600 -logFile /abs/run.log
```

Run with `-bondSmokeFrames N`, the player plays the same script as `SmokeRunMatchesTheScriptedHash`, prints one `BOND_SMOKE frame=N hash=... burst=ON|FALLBACK` line and quits. Verified 2026-12-03 on Unity 7000.0.0a22, Linux x86_64: the Editor, the CoreCLR player and the IL2CPP player all printed `frame=600 hash=0x794111515E3590C7 burst=ON ecs=1`. The review fixes of #23 (2026-12-05) changed the arena, and the Editor now prints `frame=600 hash=0x1E9DE3536B59B009 burst=ON ecs=1` (studio, 2026-12-06); the players have not been rebuilt since. Windows and macOS players have not been built.

The sv playground builds the same way with `Bond.Unity.SvLego.Editor.BondSvPlayerBuild.BuildLinux`. Run it with
`-bondSvSmokeFrames N` (at least 60): the player arms two pack rules, says three commands (one a Player's, confirmed),
presses an input, rewinds 30 frames and replays, steps to frame N, prints one line and quits (exit 2 if the replay
differed). The PlayMode test `SvSmokeRunGivesTheSameLineTwiceAndReplaysExactly` prints the same line in the Editor.
Verified 2026-12-03 on Unity 7000.0.0a22, Linux x86_64, with the default settings assets:

| Run | Output |
|---|---|
| Editor | `BOND_SV_SMOKE frame=300 digest=0xF952A19D3FFBFB14 bond=0xBAD7036EDAA1BA42 replay=same rules=hash-ok fires=1 burst=ON clr=10.0.10` (expected for the 50-tick stun fixture, verified in .NET) |
| CoreCLR player | the same line |
| IL2CPP player (`GameAssembly.so`) | the same line |
| Plain .NET, no Unity (`tests/Bond.Integration.Tests`, `UnitySmokeParityTests`) | the same `frame`, `digest`, `bond`, `replay`, `rules` and `fires` |

The Influence playground builds with `Bond.Influence.Playground.Editor.BondInfluencePlayerBuild.BuildLinux`. Run it
with `-bondInfluenceSmokeSeconds S`: the player plays S game seconds at 4x speed once the Leader and the followers
have streamed in, prints one line and quits (exit 2 if the crowd did not gather or Burst fell back). It checks the
same thing as the PlayMode test: the followers' median distance to the Leader while it pulls at full gain is under
0.6 of what it was when the pull started. Verified 2026-12-03 on Unity 7000.0.0a22, Linux x86_64, Gi 46fde3f:

| Run | Output |
|---|---|
| CoreCLR player | `BOND_INFLUENCE_SMOKE followers=600 gain_max=16 median_start=40.4 median_pulling=9.0 gathered=yes burst=ON clr=10.0.10` |
| IL2CPP player | the same, with `median_start=40.8` (the first frame that sees the pull lands at a slightly different time) |

Build players under your home folder, not `/tmp`: an IL2CPP build with its `_BackUpThisFolder_ButDontShipItWithYourGame`
folder is about 2.6 GB, and where `/tmp` is a RAM disk the copy fails with `Disk quota exceeded`. The half-copied
player then starts and prints only `Failed to load il2cpp` or `Failed to load mono`.

A build sets the scripting backend for the build and sets the previous one back afterwards. A build also makes Unity
re-save the URP template's settings assets and add `ProjectSettings/Packages`; in bond's project, revert those
(`git checkout -- unity/BondPlayground`), and delete `Library/Bee` (an IL2CPP build leaves about 5 GB there).

IL2CPP on Arch-based distros: Unity's bundled clang 15 needs `libncurses.so.6` and `libxml2.so.2`, which Arch no longer ships under those names. Without them the build fails at compile or link time. Put two symlinks in a private folder and pass it to the build only:

```
mkdir -p ~/.local/lib/unity-ncurses-shim
ln -sf /usr/lib/libncursesw.so.6 ~/.local/lib/unity-ncurses-shim/libncurses.so.6
ln -sf /usr/lib/libxml2.so.16    ~/.local/lib/unity-ncurses-shim/libxml2.so.2
LD_LIBRARY_PATH=$HOME/.local/lib/unity-ncurses-shim Unity -batchmode ... -bondBackend il2cpp ...
```

The linker prints `no version information available` for `libxml2.so.2`. That is a harmless warning.

## Auras in the scene's Gi field

`place_aura` writes into bond's own small Gi field unless the scene has a Gi field of its own to write into. To
make it write into the scene's field, so the **Field Window**, Gi sensors and a crowd see the aura:

1. In the SubScene that has the **Gi Profile Authoring**, add an empty object with **Bond > Bond Gi Aura**.
2. Set its **Profile** to that profile, **Layer** to a Persistent layer of it, and **Stamp** to one on its Stamps
   list. **Gain** is the aura's strength when the command or rule gives no amount (-16 to 16); **Area Threshold**
   is the field value at which a unit counts as inside the area (`WHEN area ... entered`).
3. Give the units that should carry an aura a **Bond Unit** in the SubScene: the aura goes where that object is.

The trace says `gi: place_aura writes into the scene's Gi field` when it is wired. A Bond Gi Aura with a field
missing logs an error naming it and bakes nothing.

What an aura does:

- With no place (a rule, a button, a sentence that names none), it goes on its unit. It never moves the unit.
- Its amount is its gain. With no amount it takes the Bond Gi Aura's Gain. Gi stops at 16: a bigger amount is
  written as 16 and the trace says so; raise the stamp's **Value** for a stronger aura.
- *Rewind* and *Back* put bond's own auras back as they were. The rest of the scene's field (emitters, splats, the
  crowd) is the scene's and is not rewound, so a replay can see a different crowd than the first run did.
- While the scene's field is not running (no profile yet, or the layer or stamp left the profile) auras wait and
  the trace says so; a rewind is refused until it runs.

## Host ports nothing takes

A verb's `hostKind` (and `hostUndoKind`) must be a port one of bond's bridges handles: tl 64-71, gi 72-76
(`GiPlace`, `GiMove`, `GiRemove`, `GiStamp`, `GiSetGain`), sa 80-83, py 104-110, or a port from 128 up for a host
of your own. `eng/gen-unity-lego.sh` and `Bond.Gen` stop on any other port (`KernelSetParam`, `KernelTrigger`
and `WireControl` have no handler yet) and name the verb.

In Unity a port can still go untaken when its package is not installed. The session's trace then says, at start,
`play_motion does nothing here: no host bridge takes its port 80`, and each time such an op is applied, how many
reached no bridge and which verb sent them. `BondDriver.UntakenOps` counts them.

`GiStamp` leaves a new mark each time (at the place said, or on its unit), where `GiPlace` moves and re-strengthens
the unit's one aura. As a `HostGrant` with `hostUndoKind: GiRemove` the mark goes when the grant ends; as a
`HostOp` it stays.

## Borrowing a Gi world

A world bond only writes into, and that its owner processes (the ECS `GiFrame` world), is
`new GiBridgeState(world, grid, layer, stamp, ..., sharedWithOwner: true)`: bond never processes it, its snapshots
hold only bond's own sources, and a restore puts back only those. `Rebind` moves bond's sources into a world the
owner rebuilt.

When borrowing a Gi world whose whole image bond should rewind, give `GiBridgeState` an `IGiWorldHistory` implementation. It captures the full Gi image at the start of each frame and prepares the requested image in a separate world before sv and Bond rewind. The owner publishes the prepared world on commit and releases it on cancellation. A missing hook is reported in `BondDriver.RefusedBy`.

## Keeping the core copy in sync

From the repo root:

```
bash tools/sync-unity.sh          # refresh shared sources, assembly settings and Elements data
bash tools/sync-unity.sh --check  # verify the mirror and asset identities without writing
```

Edit shared code under `src/`. The two `Host/Mem.cs` files implement the memory operations for .NET and Unity. The Unity adapter uses persistent allocations from Unity Collections. The sync script lists each shared bridge and Elements file explicitly. ECS systems, editor scripts, generated Lego tables and Unity tests live outside those mirrored directories. For each file in `src/Bond.Core/Host/`, maintain a matching path below `Bond.Core/Host/`. Sync checks adapter names and keeps each host's implementation separate. Import new assets once in Unity, commit the generated metadata, and record their GUIDs in `eng/unity-guids.txt`. Review stale assets before removing them together with their metadata.

`SOURCE_COMMIT` holds the last commit that touched the copied sources. It gets a `-dirty` suffix when the sources have uncommitted changes.
