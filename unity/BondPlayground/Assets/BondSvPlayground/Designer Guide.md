# Designer guide: the Bond sv playground

Try commands and rules on the real Lego simulation (sv) and watch the units react.

## Open it

1. Install Unity 7000.0.0a22 and git (Unity fetches sv from GitHub the first time).
2. Unity Hub: *Add project from disk*, pick `bond/unity/BondPlayground`. The first open takes a few minutes.
3. Open `Assets/BondSvPlayground/BondSvPlayground.unity` and press Play.

If the scene is missing, choose *Bond > Build Sv Lego Playground*. It rebuilds the scene and keeps your settings.
In Studio, use that menu to open the demo and make this guide available on its card. Use
*Bond > Rebuild Sv Lego Playground…* to regenerate the scene, or *Bond > Edit Lego Cast Settings* to select the cast.

What each part of the screen does: the package README, section "The sv playground"
(`packages/com.bond.unity/README.md` in the bond repo).

## What to change, and where

| I want to change | Open | Field | Shows |
|---|---|---|---|
| which units there are, their names, how many | `Settings/BondSvLegoWorld` | Cast | on Reset or the next Play |
| how fast the world runs | `Settings/BondSvLegoWorld` | Steps Per Second, Fastest Steps Per Second | on Reset |
| start paused | `Settings/BondSvLegoWorld` | Start Paused | on Reset |
| how far back a rewind reaches | `Settings/BondSvLegoWorld` | History Frames | on Reset |
| how far the Rewind and Back buttons go | `Settings/BondSvLegoWorld` | Rewind Button Frames | on Reset |
| who speaks, at what confidence, the rule in the box | `Settings/BondSvLegoWorld` | HUD starts with | on Reset |
| which file *Export armed rules* adds to | `Settings/BondSvLegoWorld` | Armed Rules File (relative to the Unity project folder) | at once |
| unit colours (health, hurt, dead, stunned) | `Settings/BondSvLegoLook` | Colour shows Health | at once |
| how tall power makes a unit | `Settings/BondSvLegoLook` | Height shows Power | at once |
| ring size, body width, shield and target rings, floor | `Settings/BondSvLegoLook` | Where the units stand, Rings and floor | on Reset |
| HUD panel sizes and colours | `Packages/Bond Runtime & Playground/Bond.Unity/UI/BondPanel.uss` | the `bond-sv-*` classes | on Play |

The World settings Inspector warns about values that cannot work together (an empty cast, buttons that go back
further than the history).

These need a programmer, because they change generated code (`bash eng/gen-unity-lego.sh` in the bond repo):

| I want to change | File |
|---|---|
| the verbs, their limits, defaults and risk | `packs/lego/speak.bond.json` |
| the pack rules in the HUD's list | `packs/lego/rules.bond.json` (*Export armed rules* in the HUD adds the rules you armed there) |
| unit stats, events and sv's own rules | sv's `packs/lego` |

## Rules you can type

Exact text: `WHEN input HitButton IF Health < 50% of MaxHealth THEN boost_power 80 for 60 frames`

Words: `When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames.`

When a unit takes a hit: `WHEN value Health drops THEN boost_power 20 for 60 frames` (words: `When Health drops, then
boost_power 20 for 60 frames.`). Any value works, and `rises` is the other way.

*Check* shows both forms, the test cases on each boundary and whether the rule can loop with the armed ones.
Rules armed in the HUD last until Reset. To keep them, press *Export armed rules*: it adds them to the pack's
`rules.bond.json`, and `bash eng/gen-unity-lego.sh` makes them pack rules. *Bond > Bond Studio* checks a rule
without Play: set *Names from* to the sv Lego pack.
Names you can use: inputs `HitButton`, `JumpButton`; events `LowHealth`, `Stunned`, `Dead`; values such as
`Health`, `MaxHealth`, `Shield`, `Power`; the verbs on the buttons.

## Physics (py)

With py's Unity package in the project (`bash eng/py-unity.sh` in the bond repo, then *Bond > Build Sv Lego Playground*),
each unit gets a py body: it stands on a ground, can be pushed, passes through a trigger pad in the middle and can be
teleported. The bodies are drawn where py has them.

| I want to change | Open | Field | Shows |
|---|---|---|---|
| use physics or not | `Settings/BondSvLegoWorld` | Physics Stage (empty: no physics) | on Reset |
| ground size, unit box size and mass, gravity | `Settings/BondPyStage` | Ground, Unit bodies, World | on Reset |
| where the pad is and how big | `Settings/BondPyStage` | Trigger pad | on Reset |
| where `teleport N` sends a unit | `Settings/BondPyStage` | Teleport: Anchors (N is the index) | on Reset |

Verbs: `launch` (up, in thousandths of a newton-second), `shove` (along x), `phase` (passes through everything for a
while), `slow_time` (py runs at this many thousandths of normal speed for a while), `teleport N`.
Rule names: `WHEN touch Ground starts` / `ends` (a unit lands on or leaves the ground), `WHEN trigger Pad entered` /
`left`. Example: `WHEN trigger Pad entered THEN boost_power 50 for 120 frames`.

## Say it in words (Needle)

Commands can also be typed as a sentence, the way a player would say them ("hit the beast for 30", "heal me",
"stun my target"). This needs needle-cs next to bond and one command in the bond repo. From a Studio checkout,
the script configures only `libs/bond/unity/BondPlayground`. Open that project to use *Say it in words*.

1. `bash eng/needle-unity.sh` (builds Needle for Unity, downloads the model the first time, adds it to this project).
2. In Unity: *Bond > Build Sv Lego Playground*.
3. Open `Assets/BondSvPlaygroundWords/BondSvPlaygroundWords.unity` and press Play. The words box is at the top right.

The sentence is spoken by the issuer chosen on the left, and the HUD starts with *Designer*. A Designer is trusted:
what Needle picks happens at once, even for an off-topic sentence (Needle sometimes picks a tool anyway).
*Player* is what a real player gets: Needle is rarely sure (its confidence is often under 3000 of 10000), so a
Player's command waits for *Confirm pending* with a read-back of what Bond understood. Each answer shows what Needle
picked and what Bond did with it. Unit names are the names in the cast; when Needle answers "my_target" but your
sentence names one unit, that unit is used and the read-back says so. Model file and threads: `Assets/BondSvPlaygroundWords/BondSvLegoNeedle`.
Tick *Rule* to say a rule instead, one part per sentence: "when JumpButton is pressed", "if Shield is 0",
"then heal 15", "done" (the box shows the exact rule), then "confirm" to arm it or "cancel" to drop it.
With a microphone you can also speak: hold *Hold to talk*, say the command, let go; the words appear in the box and
go to Needle. `bash eng/needle-unity.sh remove` takes Needle out again; do not commit `Packages/manifest.json` while it is in.

## When something looks wrong

- Nothing on screen, only a console error: the playground names the reference to assign. Rebuild the scene.
- A command says *Needs confirm*: the issuer is not sure enough for that verb's risk. Press *Confirm pending*.
- The HUD shows boxes but no text: someone added `com.unity.ugui` to the project. Remove it, or import
  *Window > TextMeshPro > Import TMP Essential Resources*.
- `play_tl` plays a timeline only on an object with a **Bond Unit** (see `Assets/BondTimelineUnit/Designer Guide.md`);
  without one it drives 8 numbered stand-ins you cannot see. `place_aura` and `play_motion` are accepted and rewind,
  but they write into bond's own Gi and SA worlds, so nothing changes in the scene yet.
