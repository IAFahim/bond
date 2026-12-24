# Elements: fire, water, wind, electricity, cold

Things burn, spread fire and go out; water soaks and puts fires out; wind pushes heat downwind and a fire makes an updraft; metal carries a strike and wet things take the charge; cold freezes wet things and heat thaws them. It is deterministic, rewindable, 0 B on warm frames, and an empty session costs about 50 ns a frame.

## Who owns what

| Library | Owns | In the elements loop |
|---|---|---|
| sv (v4 columns) | state per thing | lanes Heat, Wet, Burning, Fuel, Charge, Health, Struck; cards `matter`, `burning`, `struck`; events Ignite, OnFire, Extinguished, BurnedOut, Frozen, Thawed, Charged, Ash. One template per material. |
| Gi | space | four layers: heat, cold, wet, shock. A burning thing stamps heat, frozen ice stamps cold, water stamps wet, live metal stamps shock. Each thing reads the layers at its position, minus its own stamp. |
| py | bodies | positions, water volumes (a body below the surface is in water), wind volumes, updrafts above burning bodies, `Modes.Frozen` and a slippery material while frozen, a charred material after burning out. |
| bond | the frame | the shared frame counter, the scripted verbs (`light`, `splash`, `strike`), Apply, Observe and Rewind. |
| `src/Bond.Elements` | glue | `ElementsSession`: capture, admit, Apply, sense, sv Step, react, Gi Process, py Step, Observe. |

## What to change where

Every number lives in `packs/elements/`. Code holds none.

| You want | Change | File |
|---|---|---|
| a material burns, how easily, how long, how hot | `burns`, `igniteAt`, `fuel` (frames), `flameHeat` (0 to 16, Gi's gain range) | `materials.json` |
| a material heats or cools faster | `heatRate` (heat per sensed point per frame) | `materials.json` |
| metal or not | `conducts` | `materials.json` |
| freezing | `freezes`, `freezeAt`, `thawAt` (heat values), `coldAura` (ice, 0 to 16) | `materials.json` |
| water soaks its neighbours | `wetAura` (0 to 16), `wet` (starting wetness) | `materials.json` |
| how far heat, cold, wet and shock reach | `heatStamp`, `coldStamp`, `wetStamp`, `shockStamp`: `radius` in Gi units, `value` (keep 100), `per` (divide the field before it becomes a lane) | `glue.json` |
| meters to Gi units | `giUnitsPerMeter` (2 means a radius of 4 reaches 2 m) | `glue.json` |
| how far downwind a flame leans | `downwindSeconds` (seconds of wind speed) | `glue.json` |
| updraft strength and size | `updraftSpeed`, `updraftHeight`, `updraftHalfWidth`, `updraftDrag` | `glue.json` |
| metal posts count as one fence | `conductReach` (meters between conductors) | `glue.json` |
| how much charge makes a strong shock | `chargePerShockGain` | `glue.json` |
| how hot a strike is, how fast things cool to air, how fast fire dries | the `struck` card, the `matter` card ops | `elements.sv.json` |
| when something counts as burning, frozen, charged | the `event` rules | `elements.sv.json` |
| how far back you can rewind | `historyFrames` (bond keeps 96 frames, so 96 is the most that helps) | `glue.json` |
| the demo layout and its script | `things`, `fields`, `wind`, `water`, `script` | `scene.json` |

## Rules that are easy to get wrong

- A wet thing does not ignite, however hot it gets. It dries by 1 a frame while its heat is at least 200.
- Burning stops when a burning thing gets wet (Extinguished) or its fuel reaches 0 (BurnedOut).
- Ice keeps itself frozen only in a group: one block warms back towards 0, but blocks close together keep each other cold.
- Charge is live only during a strike: connected metal (within `conductReach`) shares the strike at once, then Gi carries it into wet things nearby. Wet things never pass charge on, so charge cannot loop.
- Gi gains run from 0 to 16 and Gi rounds `value × weight` per cell, so stamps use a large `value` and a `per` divisor.

## Run it

```bash
dotnet run --project samples/Elements -c Release -- packs/elements 900 60
dotnet run --project samples/Elements -c Release -- bench packs/elements
dotnet test tests/Bond.Elements.Tests -c Release
```
