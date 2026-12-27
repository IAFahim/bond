# Designer guide: the Bond Influence playground

A Leader walks a square on a Tl timeline. The same timeline says how strongly it pulls (an Aura clip) and where
it leaves marks (Mark clips). Gi turns the pull, the marks and the followers' footprints into a field, and the
followers walk up that field: they gather round the Leader while it pulls, and go to its fading marks after.

## Open it

1. Install Unity 7000.0.0a22 and git. Unity Hub: *Add project from disk*, pick `bond/unity/BondPlayground`.
2. Open `Assets/BondInfluencePlayground/Influence Playground.unity` and press Play.
3. To see the field, choose *Gi > Field Window* and pick a layer: **Pull** (the Leader and its marks),
   **Crowding** (the followers' footprints) or **Steer** (what the followers climb). *Gi > Toggle Scene Overlay
   Heatmap* draws it in the Scene view.

*Bond > Play Influence Playground* does steps 2 and 3 for you: it opens the scene and the Field Window and
presses Play.

Choose *Bond > Build Influence Playground* to open the saved scene or make it if missing. In Studio, that menu
also makes this guide available on the demo card. Use *Bond > Rebuild Influence Playground…* to regenerate both
scenes after confirmation, or choose *Save a Copy* to generate a separate pair. Use *Bond > Edit Crowd Settings*
to select the existing Crowd asset.

To edit the Leader or its clips, tick the **Influence Playground Objects** SubScene in the Hierarchy, select
**Leader**, and open *Window > Sequencing > Timeline*. Dragging the playhead moves the Leader only while that
SubScene is open for editing.

## What to change, and where

| I want to change | Open | Field | Shows |
|---|---|---|---|
| the Leader's path | `Leader/Leader Timeline`, track **Walk the square** | each Move clip's From, To and Ease | on the next Play |
| how strongly, and when, the Leader pulls | `Leader/Leader Timeline`, track **Pull the crowd** | the Aura clip's Gain and Envelope, its start and length | on the next Play |
| where marks are left and how long they last | `Leader/Leader Timeline`, track **Leave marks** | each Mark clip's start, Gain, Ticks (60 per second) | on the next Play |
| how far the pull reaches and how steep it is | `World/Leader Pull` | Radius (metres), Value | on the next Play |
| how many followers there are and where they start | `Crowd/Crowd` | Count, Spawn Radius, Seed | on the next Play |
| how fast followers walk and how much they drift | `Crowd/Crowd` | Speed, Wander, Speed Spread | on the next Play |
| how far apart followers keep | `World/Influence Profile`, layer **Steer** | Second Weight (more negative keeps them further apart) | on the next Play |
| how big a follower's footprint is | `Crowd/Follower` prefab, **Gi Splat Authoring**; `World/Footprint` | Gain; Width and Height | on the next Play |
| the arena's size | `World/Influence Profile` | Grids: Size, Origin, Power. Use *Bond > Rebuild Influence Playground…* to refit the ground, camera and crowd. Edit the Leader's Move clips to fit the new grid. | after the rebuild |
| colours | `Leader/Leader.mat`, `Crowd/Follower.mat`, `World/Ground.mat` | Base Map colour | at once |
| a second Leader | drag `Leader/Leader` into the SubScene | give it its own copy of `Leader Timeline` on its Playable Director | on the next Play |

Gi's gain runs from -16 to 16. An Aura clip's Gain plus the Leader's own emitter Gain, or a Mark clip's Gain, beyond
that acts as 16 (or -16), and the Console says so once for an Aura. For a stronger pull, raise the Value of
`World/Leader Pull` instead.

The **Crowd** Inspector warns about settings that cannot work: no follower prefab, a prefab without Bond Follower
Authoring or without a gradient Gi Sensor, Count 0 or Speed 0. It also repeats any problem the follower's Gi Sensor
has, such as a profile with no binding that writes its gradient: select the prefab and click **Fix bindings** on
its Gi Sensor.
A missing reference on a spawner or follower is an error in the Console that names what to assign; that object then
bakes nothing.

## Tell the Leader what to do (Bond)

*Bond > Build Influence Playground with Bond* makes `Influence Playground with Bond.unity` next to the other scene.
It is the same field and crowd, plus Bond's HUD: the Leader is unit **leader** of the Lego cast (a **Bond Unit** on
the Leader in `Bond/Influence Bond Objects`), so rules and verbs can play its timelines by name.

1. Press Play. Click **leader** in the list of units on the left.
2. Press **Arm rule** on the right: the box holds `When HitButton is pressed, then play_tl Scatter.`
3. Press **Press HitButton**. The Leader plays **Scatter** for 3 seconds: its Aura clip adds -32 to the walk's pull,
   so the Leader pushes and the crowd scatters, then gathers again.
4. Pick **Pull Hard** under *Timeline (play_tl, stop_tl)* and press **play_tl**: it adds 16 for 6 seconds, so the
   Leader pulls on the fourth side too, where its own timeline lets go. **Leader Timeline** restarts the walk.

| I want to change | Open | Field |
|---|---|---|
| how hard Scatter pushes, how long | `Bond/Scatter`, track **Pull the crowd** | the Aura clip's Gain and length |
| how hard Pull Hard pulls, how long | `Bond/Pull Hard` | the same |
| which timelines Bond can play on the Leader | the Leader in `Bond/Influence Bond Objects` | **Tl Also Plays** |
| which unit the Leader is, the rule in the box | `Bond/Influence Bond World` | Cast, HUD starts with |

Rewind and Back move the Leader and its pull back, but not the followers or the marks already in the field: Gi
is not rewound here.

## How the pieces fit

| Piece | Made of | Job |
|---|---|---|
| Leader | Gi Emitter Authoring (layer Pull, stamp Leader Pull) and a Playable Director with `Leader Timeline` | Tl moves it and sets its pull; bond adds the Aura's gain to the emitter's own Gain (0 here) and sends each Mark to Gi as a fading pulse at the Leader |
| Follower | Gi Sensor Authoring (Gradient on Steer), Gi Splat Authoring (Footprint on Crowding), Bond Follower Authoring | Gi writes the Steer slope under it every tick; the follower walks up it |
| Crowd | Bond Crowd Spawner Authoring with `Crowd/Crowd` | places Count copies of the follower prefab inside Spawn Radius when the scene starts |
| Gi Profile | `World/Influence Profile`: Pull, Crowding, Steer = Pull - Crowding, and a Gradient binding on Steer | the space the others share |

These need a programmer: what a follower does with the slope (`BondFollowSystem` in the bond Unity package), and
the Influence clips themselves (`Runtime/InfluenceClips` in the bond Unity package).
