# Timeline Unit: a rule plays your timeline

The yellow capsule is the **Beast**. When sv reports that its health has become low, a Bond rule asks tl to play the existing **Retreat** timeline. sv owns the health; tl only moves and tints the display capsule. You can change the reaction, the rule, and its object without code.

## See it

1. Open `Assets/BondTimelineUnit/Bond Timeline Unit.unity` and press **Play**.
2. On the right, enter `WHEN event LowHealth starts THEN play_tl Retreat`, press **Check**, then **Arm rule**. Fresh demo settings already hold this rule. Older or customized settings are preserved; replace the text in the rule box to try it. Press **Run** if paused and let the rule become active before the next hit.
3. On the left, click **beast** in the list of units.
4. Press **hit** until sv shows **LowHealth** (health below 30% of MaxHealth). Watch the capsule retreat automatically; no second button is needed. Further hits while LowHealth stays do not start Retreat again. Keep the unit alive.
5. Heal until health reaches at least 40% of MaxHealth and LowHealth clears. Once Retreat is finished, pick **Return** under *Timeline (play_tl, stop_tl)* and press **play_tl** to reset the capsule. Let Return finish, then try entering LowHealth again.
6. Press **Rewind 30 & replay** or **Back 30** to compare the sv state and its timeline reaction over the same portion of this demo.

## Change it

| To change | Do this |
|---|---|
| how it moves | double-click **Retreat** in this folder, then drag the clips or change From and To in the Inspector |
| what it can play | tick the **Bond Timeline Unit Objects** checkbox in the Hierarchy and select **Beast**. **Playable** is its first timeline. Every timeline under **Also Plays** can be played too |
| which unit it is | on **Beast**, the **Bond Unit** component: pick a unit of the cast |
| what starts it | the rule box in Play mode. To keep a rule, put it in **Starter Rule** on **Bond Timeline Unit World** |

## Put it on your own object

1. Make a timeline: right-click in the Project window, **Create > Tl > Timeline**. Its file name is the name rules use.
2. Put your object in a SubScene. Add a **Playable Director**, set **Playable** to your timeline, and untick
   **Play On Awake**.
3. Add **Bond > Bond Unit**. Set **World Settings** to the same asset the playground uses, and pick the unit.
   The Inspector says what is still missing.
4. Write the name in a rule: `play_tl Retreat`. Use quotes when it has spaces: `play_tl "Run Away"`.

## Words a rule can use

| Text | What it does |
|---|---|
| `play_tl Retreat` | plays it to its own end |
| `play_tl Retreat for 40 frames` | stops it after 40 frames |
| `stop_tl Retreat` | stops it now |
| `pause_tl Retreat` / `pause_tl Retreat for 30 frames` | holds it where it is, until `resume_tl Retreat` or for 30 frames |
| `resume_tl Retreat` | lets a held timeline play on |
| `reverse_tl Retreat for 40 frames` | plays it backwards from where it is for 40 frames, then forwards again (with no duration, until `undo`) |
| `WHEN clip Retreat starts THEN …` | the moment it starts |
| `WHEN clip Retreat ends THEN …` | the moment it ends or is stopped |

A name that no timeline in the scene has is refused, and *Check* lists the ones it has.

## A timeline that gives commands

A timeline can say commands too. In the timeline, add a **Bond/Command** track and a clip on it. Set **Action** to
**Pack Command**, pick the verb under **Pack Verb by Name**, and set Who, Amount and Frames. When the clip starts,
the unit playing the timeline says it (as *Script*; *me* is that unit). The trace on the right shows each one.
Rewind and Back replay it without saying it twice. **Command** and **Preset** are for the arena playground and do
nothing here.
