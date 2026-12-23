# 《孤锋出关》 · Game design and Unity implementation plan

**Decision for the first playable build** — Ship one excellent street fight, a choice at the right gate, and a second fight where that choice matters. Keep the existing firelock, shallow street and responsive controls. Spend the first playtest on a single question. Can a player see a shot coming, step off its line, turn and kill the shooter on purpose?

| Product | Commitment |
|---|---|
| Premise | **宵禁封城。天亮前，杀出西门。** One armed fugitive, one direction. No companion, dialogue, escort objective, cutscene or hard dawn timer. Dawn advances with rooms. |
| Format | Single-player, static Unity Web game. 640 × 360 pixel stage. Continuous left/right and depth movement, one screen per room. West is screen-right. |
| First release | 12 rooms, 3 districts, 3 ordinary enemies, 1 boss, 4 stats, 4 starting relics in the draft pool, 2 unlockable relics and 1 sidegrade weapon. Aim for 10–15 minutes on a completed standard run. |
| What proves the design | A newcomer dodges by moving before learning roll timing. A practiced player baits a locked attack, scores a gold counter and kills its source. Both can finish without a lucky item. |
| Later | Difficulty tiers first, optional endless after balance. Revisit a Dora-inspired 3D presentation only after the 2D game is polished. |

**Reading guide.** For the first implementation session, start with §7 rows 00–03 and the tick examples in §2. For content authoring, use the room table in §3 with the asset ledger in §6. The release gates are at the end of §7.

Source paths below are workspace-relative unless a section specifies a shorter root. **§1 and the inventory in §6 describe observed files.** Other numbers, types, assets marked new, milestones and tests are implementation proposals. Timing and balance are starting values pending playtests.

## 1. Read-only baseline · Plastic /main, cs:10

The workspace selector names `/main`. Plastic status reported changeset 10 with no pending rows. `Unity/ProjectSettings/ProjectVersion.txt` pins **6000.7.1f1**. This snapshot already contains an authored scene, prefabs, configs and metadata. The pre-migration description of a source-only Unity tree in `PLASTIC_MIGRATION.md` is historical. No Git checkout or old Dora runtime is required.

| Evidence under `Unity/` | What works today | Design consequence |
|---|---|---|
| `Assets/WatchPlayer.cs` | `Start` targets 60 fps and wires a sound callback. `Update` samples once, forwards focus loss, steps with unscaled delta, synchronizes audio, renders and presents HUD. | Keep one clock owner. Buffer input before fixed ticks and publish events after them. |
| `Assets/Core/GateRun.cs` | Engine-free C#. `Phase` goes Title → Meet → Escort → Winch → Defend (45 s) → Escape → Won, with Lost and a pause flag. Child 154, street exit 587, crank 323, cache 444, door 516. A single +35 heal also refills ammo. | Replace the whole mission graph. Removing dialogue alone leaves objective gates, child poses, HUD flags, sounds and tests. Retain the useful geometry and fast retry. |
| `GateRun.Step/Fire/Advance/Damage` | Delta capped at .05 s. X 25–615, Y 293–318, speeds 125/58. Five shots, .32 s spacing, 1.15/1.65 s reload. Roll lasts .26 s at 345 px/s, 1.35 s cooldown. All roll time is invulnerable. Gun locks Y for 1.1 s, axe checks absolute X after .65 s. `Raider.Gun` selects 2 or 3 HP. | Movement already beats the gun. Axe currently hits behind its owner. No near-miss record, line blocker or counter exists. Replace the boolean with a kind and a shared attack shape. |
| `Assets/Core/Battlefield.cs` and `Assets/Runtime/BattlefieldView.cs` | `Battlefield.Paint` draws a child even in its fallback branch, hardcodes phases, two enemy prefixes, HP divisors and warnings. Gun line is drawn 34 px above the checked foot coordinate. `Draw` feeds pooled SpriteRenderers, central pivots, 1 PPU, negated Y, increasing sorting order. | Keep the pool. Drive foot-level danger marks from simulation geometry. Move sprite and pose decisions to presentation. |
| `Assets/Runtime/{WatchViewport,WatchInput,BrowserHost,WatchHud}.cs` | Fitted 16:9 view, black-bar rejection, Input System keyboard/mouse/pad fallback. A working browser host owns input and DOM HUD. Native HUD uses English IMGUI. | One input owner per frame. Change the bridge and both HUDs together. Touch is a browser acceptance item. |
| `Assets/Runtime/{SpriteCatalog,SoundBank,WatchAudio}.cs`, `Assets/Config/{SpriteCatalog,SoundBank}.asset` | Two ScriptableObjects. Catalog validates six fields, global key uniqueness and bounds, flips atlas Y. Cue lookup uses clip name. Music plays on entering Defend and stops on phase change. | Preserve GUIDs. Replace phase-based music with encounter events. Missing cue keys can currently throw. |
| `Assets/Watch.unity`, `Assets/Prefabs/{SpriteLayer,AudioRig}.prefab`, `Assets/Editor/{NativeScene,WebBuild}.cs` | Single enabled scene. Validator checks editor, input, camera, bindings, initial paint, exact cue set. Rebuild rewrites scene and both prefabs and rebinds catalogs. Build validates first and overrides product name. | Extend validator and rebuild recipe together. Never use Rebuild as a routine test. |
| `Packages/manifest.json`, `ProjectSettings/ProjectSettings.asset` | Input System 6.7.0, audio and IMGUI modules 1.0.0, activeInputHandler 1, 1280 × 720 defaults. | Stay within this manifest. No need for physics, Tilemap, Animator controllers, UI framework or new package dependency. |

**Audit evidence.** Ran `python3 -B tools/unity-web/check-native.py` with an existing PyYAML path. Passed 47 GUIDs, 7 YAML files, 91 references, 46 frames across 8 sheets. `python3 -B tools/audit-assets.py` passed but reported **0 asset references and 0 clip references**, 30 non-ASCII glyphs. Its legacy TS/Lua scan provides little Unity coverage. Independently compared all eight PNGs and ten OGGs to root sources byte-for-byte, reconstructed the 46 ordered rows from the same clip filters, checked bounds, names, catalog references, PNG headers, Ogg timing and the title font mappings. Visually inspected the sheets and the proposed tower backdrop. No Unity launch, audio audition, build, .NET run, browser run or Windows session was part of this audit.

## 2. Play contract

### First minute and interface

The title shows the street, the sentence above and **出关**. Confirm immediately gives control at (55,306). The first enemy is a gunner at (315,306). Its line settles across the street, contracts for 66 ticks and fires once. A brief floor arrow points up, then fades on movement. A missed shot leaves the barrel smoking. The first axe enters after this duel. Shooting first is allowed. No tutorial immunity or compulsory parry.

Top left shows HP and five pips. Top centre shows **内城 1/4 · 清街** and remaining enemies including reserves. Top right shows roll readiness and pause. A small gold notch above the player and a ring on the attacker mean **反击**. Ground cues sit above shadows and below bodies, with their end caps repeated above clutter. Hide prompts in combat after first use. Danger uses stripes plus closing teeth, opportunity uses a hollow diamond plus a chime. Respect mute, reduced flash and no-shake settings. The last enemy drops, the gate latch turns gold, the player walks right and confirms. Never require clearing loose props or collecting loot.

| Action | Keyboard / mouse | Standard controller | Hosted touch |
|---|---|---|---|
| Move | WASD or arrows | Left stick or D-pad | Left thumb stick |
| Fire | Hold F to assist or aim with left mouse | RT or X, right stick X biases facing | Hold fire for assist |
| Roll | Space | A | Roll button |
| Use / early reload / exit / confirm | E or Enter | Y or RB | Context button |
| Pause / resume | Esc | Start | Pause / resume |
| Choose reward or loadout | Left/right then confirm, or click a card | D-pad or stick edge then confirm | Tap a card once to take it |
| Target a hazard deliberately | Hold Use and fire, or click prop | Hold RB and fire | Hold context and tap fire |

**Input priority.** Interrupt → pause → menu choice → unlocked exit → roll → shot → reload. In combat, arm manual reload on Use press and commit on release if no fire chord occurred. A held fire plus Use targets props and consumes the release. Show the selected prop with a white corner bracket. No prop available means normal fire. Menus require neutral movement and fresh confirmation after transition. Clear held gameplay actions on focus loss and require release on resume. A press that opened a gate cannot also buy a card.

**Aim and collision.** Use foot coordinates in the 25 px depth band. Free aim picks a sprite hit rectangle around (x,y−32) then maps to that target's feet. An empty click spends a round into scenery. Assisted shots choose the nearest visible enemy by |Δx|, then |Δy|, then stable ID, respecting an explicit stick direction. Auto-aim never selects an explosive. Use the same line segment to test wooden cover, draw the impact at the first blocker, and damage it if the intended target is blocked and no clear automatic target exists. For an explicit prop target, ignore enemies along the ray but still test intervening wood. Allow fire while moving. No contact damage or body blocking. Roll travels horizontally in move direction or facing, still accepts depth steering, and stops at bounds or intact wood.

### The signature exchange · 闪身 → 回铳

Use **60 simulation ticks/s**, with all intervals half-open. An enemy shows a pose, fixes an origin, facing and footprint at lock, then resolves at tick T. End caps click shut on T. The player can leave *any time* to take zero damage. A late escape earns one counter.

| Event | Exact rule |
|---|---|
| Roll | 16 ticks of travel at 345 px/s, invulnerable on ages 0–11, exposed for 12–15. Cooldown 81 ticks from start. A roll never redirects halfway. Keep the current 33-tick damage grace after a real hit. |
| Walk evasion | On a direct hostile strike, remember the last inside → outside transition of the player's foot point through movement in ticks T−8 through T inclusive. Must still be outside at T. Require an unblocked line at departure and no cover interception at resolution. |
| Roll evasion | On T the player is in the footprint with roll age 0–7, or exited it by rolling during the same final 9 ticks. Check the pre-move position on T. A roll at age 8–11 still protects on overlap but gives no gold for merely tanking it. |
| Exclusions | No reward for already-safe players, attacker death, grace from prior damage, blocked shots, burning ground, barrel chains or scripted falling fire. Record one resolution per attack ID. If several resolve together, real damage cancels the reward, otherwise pick lowest eligible ID. |
| Counter | Grant one charge usable on T+1 through T+48 inclusive. No stacking. First legal shot in the window consumes it even on a miss. Assisted fire prefers the marked attacker if visible and in the requested direction, then normal targeting. Pointer aim stays explicit. Deal **2×** damage, ignore frontal shield, spend no ammo. No automatic shot without fire input. |
| Responsiveness | Counter bypasses reload and normal shot delay, waits for roll recovery, then applies normal firing interval. Reload continues in parallel. Buffer a tap during the last 6 roll ticks. Held fire can counter at T+1. A distinct gold spark, 3-tick bright outline and short cue sell the hit without freezing simulation. |

Example test at 60 Hz. Gun locks Y=306, threatens |y−306| < 8. At T−8 the player is at 313.2 and steps past 314 by T−7. Shot misses. Hold fire and hit the gunner on T+1 for 20, then use a normal 10-point shot to finish its 30 HP. Leaving at T−9 is safe with no bonus. Starting a roll at T−7 while still inside grants gold, T−8 only protects, T−12 takes damage. A second attack ID cannot spend the same charge.

### Four stats and a small draft

| Stat | Default | One rank and cap |
|---|---|---|
| Vitality · 体魄 | 100 max HP | +15 maximum and current HP, 2 ranks, 130 cap |
| Damage · 火力 | 10 per round | +2, 3 ranks, 16 cap |
| Tempo · 机簧 | 19 ticks between shots, manual/empty reload 69/99 | Per rank subtract 2/6/9 ticks respectively, 3 ranks, final 13/51/72 |
| Mobility · 身法 | 125/58 px/s, roll cooldown 81 ticks | +8/+4 px/s and −9 cooldown, 2 ranks, final 141/66 and 63. Keep roll distance and immunity fixed. |

Five rounds, infinite reserve. No separate luck, crit, defence, stamina or XP bar. Last round starts empty reload immediately. The next ordinary shot needs both reload and spacing complete. Single-use field supplies auto-collect within 22 X and 9 Y. A **药包** restores 18 HP, stays if full. **弹袋** fills magazine, ends reload, stays if already full. Predetermine one drop from the last enemy of wave one in rooms 2/5/8/10, alternating medicine/ammo. Remove unclaimed drops on exit. Use a plus glyph and distinct shape for medicine.

| Relic, unique per run | Effect | Decision it creates |
|---|---|---|
| 铜铃 | Gold window +18 ticks | Wait for a shield flank or a second target. |
| 快带 | A landed gold shot returns 2 rounds, capped at five. Stop reload only if full. | Pair with 铜铃 to keep pressure after an empty roll. |
| 火楔 | Player-triggered barrel and brazier hits deal +10 to enemies only. | Lure a shield into the blast. No self-damage discount. |
| 护心镜 | First damaging hit per room reduced by 8, minimum 1. | Trade the occasional hit for faster clears. |
| 回响弹 · unlock | Gold hits echo for half base damage, rounded down, to one other visible enemy within 90 X of the victim. | Pair with damage ranks. Echo cannot proc or ignite props. |
| 行靴 · unlock | A walking perfect dodge removes 24 ticks from remaining roll cooldown, minimum zero. | Save the roll for the follow-up. |

**Draft rule.** Rooms 1–11 each offer three distinct legal cards. Draw one uncapped stat, one unowned eligible relic and one other legal entry without replacement. Fill missing slots from remaining entries. If fewer than three remain, offer distinct supplies (+20 HP now, first reload instant next room, next hit −5 once). First reward is always 火力 / 铜铃 / 身法. No shop, rarity table or reroll. Show numerical before/after, effect and the next district. Freeze combat while deciding. Use stable IDs so localization cannot alter a draw.

## 3. Encounters and the route west

### Enemies and readable space

An attack tests a foot point against one footprint. Rectangles include the near edge and exclude the far edge. Depth strips use strict inequalities. Project all ranges into the playable band. Windup includes lock. During recovery the enemy cannot turn or attack. A hit flash never replaces a locked warning pose. Play the warning sound once on lock, rate-limited to one per 12 ticks. Spawn markers precede a visible enemy by 45 ticks. Wait another 30 before it can lock. For the first gunner, skip the spawn marker, keep the 30-tick safety interval and place it at X=315 so it can lock immediately afterward. No instant off-screen shots.

| Kind / HP | Behaviour and lock tell | Strike / recovery | Answer |
|---|---|---|---|
| G · 铳手 30 | Walk at 48 until within 260. Brace, white muzzle, dotted red horizontal strip at player's locked Y for 66 ticks. | Forward to first cover or edge, depth <8, 15 damage, 120 ticks recovery. | Step in depth, roll through or break sight. |
| A · 斧手 40 | Chase at 67 to within 38. Raise axe, show a toothed wedge pointing forward for 39 ticks, peak in final 9. | Forward [0,54) across the entire band, 20 damage, 60 recovery. | Back out, cross behind or roll late. Standing behind is safe. |
| S · 盾卫 60 | March at 42 to within 76. Plant shield, twin marks extend forward for 54 ticks. | Bash [0,88), full depth, 18 damage. Advance up to 48 after strike, respecting wood. Exposed 84 ticks. | Front takes half rounded up outside recovery. Back, recovery, hazards and counters deal full. Bait a bash then shoot. |

Gunners deliberately hold the line. Axe and shield attack blocking wood if pursuit is blocked for 30 ticks, using their normal tell and one durability damage. If all live enemies are on one side of wood, the player can always break it. Reserve attack starts through a shared scheduler. Cap concurrent direct windups at 1 in rooms 1–2 and 2 thereafter. Separate impacts by ≥24 ticks. Try later if projected danger at the next impact covers every reachable exit from the player's current lane without a roll. Use three sample rows Y=295/306/317 and the reachable X interval at walk speed, subtract solids and already booked danger. Test the actual footprint including the proposed attack. If rejected for 60 ticks, reposition instead of firing. Never silently slide a committed warning.

### Interactive scenery

| Prop | State and tell | Consequence for both sides |
|---|---|---|
| 木障 | 32 × 8 foot box, 3 durability, cracks per direct hit. Stops shots both ways and movement at its footprint. No overlapping placement. | A shot terminates at the first blocker. A hit consumes one durability. At zero show debris and clear collision before the next tick. |
| 火盆 | One direct shot or axe/bash tips it toward the incoming attack's travel direction. Mark the next 64 X across the band for 36 ticks. | Burns for 120 ticks. 8 damage on entry and every 30 ticks per occupant. Only roll immunity and normal hurt grace prevent player ticks. No gold. |
| 火药桶 | One hit lights a patterned fuse for 33 ticks. Mark ±60 X across the band. | One blast deals 50 to enemies, 20 to player and breaks wood. Adjacent barrels take their own fuse time. Mark spent before queuing neighbours. Cap at 2 barrels per room. |
| 城楼落火 | Reuse the old locked X warning, ±62 X, 84 ticks. Tapering bar plus falling flame. First mark after 6 s, then every 8 s, only in marked templates. | One impact deals 35 to ordinary enemies, 20 to player and 25 to boss. Ignites barrels. Resolve through the scheduler, with at most one pending fall. |

Use damage ownership to award room kills even for enemy accidents. Burning and blast effects never award dodge charges. Use one activation ID per prop. No recursive chain on the same tick. When the last scheduled enemy dies, settle that tick's damage first. At 0 HP lose even on a trade. Otherwise cancel attacks, fire, fuses and spawn markers, unlock the exit, and keep the path clear.

### Twelve rooms and a budget players can feel

Ordinary rooms have a left entry strip, three authored chunk sockets and a right gate. The capital letters below specify **whole-room counts**. Split a scripted singleton opener or finale off first. Waves partition them into packets of 2–4 with a final singleton allowed. Enemies arrive in order from marked sockets. Follow-up packets start after a 48-tick breath on wave clear. No survival timer or waiting for music. Room 1 opens with G alone, then A, then G+A. Let the opener stay at its initial position during the safety interval. District cap on live enemies is 3/4/4. Use a short reserve queue when a packet exceeds the cap. A room-specific script overrides generic packet rules.

| Room | Template and art cue | Roster | Active target |
|---|---|---|---:|
| 1 | 封街 · fixed street, lamps lit, no props | 2G 2A | 25 s |
| 2 | 巷口 · street, low wood and depth bypass | 3G 3A | 35 s |
| 3 | 灯市 · street, one brazier in the centre | 3G 4A | 42 s |
| 4 | 闭坊 · street, wood plus brazier, two-sided final packet | 4G 5A | 50 s |
| 5 | 点兵 · tower, flags and a lone shield opening | 3G 3A 2S | 44 s |
| 6 | 操场 · tower, barrel and low wood | 3G 4A 2S | 50 s |
| 7 | 鼓巷 · tower, opposing braziers staggered by wave | 4G 4A 2S | 56 s |
| 8 | 夜鼓 · tower, two barrels and a shield pair finale | 4G 5A 3S | 62 s |
| 9 | 瓮城 · gate, falling fire alone before first melee | 4G 4A 3S | 56 s |
| 10 | 箭楼 · gate, wood, one barrel and falling fire | 5G 5A 3S | 63 s |
| 11 | 闸前 · gate, shield escort, brazier and falling fire | 5G 6A 4S | 70 s |
| 12 | 西门 · fixed open apron, sealed arch, boss only | 西门督将 | 110 s |

For room 9, signal the first fall at 6 s and hold melee in reserve until it lands. Room 7 arms the second brazier only after wave one. Stage the district visually with the amber windows of `street`, the cold silhouette of `tower`, then the firelit blue arch of `gate`. Seal the painted opening with dark bars until clear. Rooms 9–11 use the portal at X=516, other normal rooms use 587. Use within ±32 X from any depth. Show a west-pointing pennant over the exit.

**Time check.** 152 + 212 + 189 + 110 = 663 active seconds. Add 11 × 9 seconds for walking to exits, choices and transitions, then 3 seconds to escape. **765 s = 12:45** without pauses. A five-shot base cycle takes 4 × 19 + 99 = 175 ticks, about 17.1 damage/s before misses. Room 1 has 140 HP, about 8 s of ideal sustained shots. Room 11 has 630 HP and will also clear much faster under continuous upgraded fire. The table budgets movement, missed shots and positioning, not measured durations. Log active ticks, card time, hit fraction and idle gaps separately. After 10 completed plays, adjust packet count by one before raising HP if the median lies outside 10–15 minutes. If idle gaps exceed 10% of combat time, shorten spawn delays first. Never pad with a locked exit.

### West-gate boss · 西门督将

Use the red-cloaked `en_ldr_` gun officer at X=465, 80 px tall. The blue arch frames the silhouette. 1,650 HP, uninterrupted damageability, health bar with a midpoint notch. No adds. The boss faces the player between attacks and walks at 64 toward a point 180 px away, staying within X=100–530. At close range the moving silhouette passes through the player harmlessly. Keep lock positions fixed. The duel tests timing learned on the street.

| Move | Telegraph, resolution and punishment window |
|---|---|
| 点名 | Lift firelock, one striped lane locked for 66 ticks, same gun geometry as G. 18 damage. Smoke and 72 ticks recovery. |
| 封路 | Point to the wall with a pennant flash. Lock a falling-fire zone on the player's X for 84 ticks. Impact as above, boss can be baited into it. 60 ticks recovery. |
| 破阵 | Lower bayonet, two advancing chevrons for 54 ticks. Strike the forward 150 px full band once for 22. Move through up to 110 px over 15 ticks, no further hitbox. 84 ticks vulnerable recovery. |
| 连铳 | Two distinct gun attacks. First locks for 54 ticks. Second takes a new Y **after** the first shot and locks for 48 ticks. 15 each. Then 96 ticks recovery. Roll cooldown outlasts the gap. A depth step solves the second shot. |

Use the bayonet move only after its full tell. When closing would place the boss inside the player, stop 40 px short. Above 50%, repeat 点名 → 封路 → 破阵. At or below 825 HP finish any committed move, flash two gate lamps and rest for 60 ticks once. Then repeat 连铳 → 破阵 → 封路 → 点名. No stacked environmental timer in room 12. Each direct strike has its own counter ID. If the player is out of bayonet range, close for at most 60 ticks then commit, allowing a clean whiff. On death remove danger, raise bars with the winch cue and light X=516. Walk there and confirm **出关**. Show a three-second dawn wash, time, successful counters, kills and seal payout. Confirm skips the wash. No further death check after the clear tick.

### Failure, recovery and replay

- Clear the room, take one card, then apply **once** on entering the next room: `HP = min(maxHP, max(HP + 8, ceil(maxHP × floor)))`. Floor is 40% normally, 60% entering rooms 5, 9 and 12. Refill five rounds, clear all timers and charges, preserve run upgrades. At 100 max on a normal transition, 1 → 40, 48 → 56, 95 → 100. At 115 max, 1 → 69 before the boss. Never evaluate this at zero HP or on pause/resume.
- Death anywhere ends the run. Show cause, best room and banked seals. One fresh confirm starts room 1 with a fresh seed and selected starting weapon. No checkpoint, paid revive, copied cards or carried kills. On the results screen, left/right switches between 再来 and 整备. The latter returns to the title loadout. Refresh discards the active run.
- Bank one **关印** on each first clear of rooms 4 and 8 per run, three on escape. Spend 2 for 回响弹, 3 for 行靴, 5 for **短铳**, in any order. The latter uses the same five rounds and timing, +3 within 100 X, −2 beyond, before counter multiplier. Default firelock has no range modifier. No permanent HP or damage ladder. Display locked effects before buying.
- Unlock **二更** after first escape. Add one A to the final packet from room 3 onward, as reserve if needed. **三更** follows a 二更 victory. Also shorten ordinary recovery by 15% rounded up and move falling fire to 7 s. Preserve tells, safe starts and healing. Record best time separately per tier. No upgrades to enemy damage.
- **Optional endless** after first clear, selected from title. Repeat rooms 5–12 with new seeds and a boss every eighth room. Start at base stats, carry cards within that session. Death or retry starts at room 5 in this mode only. Each cycle adds one reserve G per ordinary room up to +3. Cap pressure at 三更, preserve draft fallback and boss heal. Score by rooms then counters. No seals in endless. Defer until standard pacing works.

## 4. Architecture for Unity 6000.7.1f1

### Retain the seam that already works

Keep `Westward`, `WatchPlayer`, `GateRun`, `Watch.unity` and existing GUIDs to minimize serialized churn. Change the visible brand everywhere. Prefer plain files over an assembly/package migration. The .NET runner copies only `Assets/Core` and compiles C# 9 under net10.0. Keep that folder free of UnityEngine, scene references, wall clocks, storage, texture names and audio strings.

```text
WatchInput (one of NativeInput / BrowserHost) → InputLatch
Config/*.asset → Runtime/RulesCompiler → Rules (immutable plain data)
                                        ↓
WatchPlayer.Update → fixed ticks → GateRun → RoomState, Attack[], SimEvent[]
                                        ↓
                     read-only frame + ordered events
                ↙                    ↓                    ↘
BattlefieldView + PixelPainter    HudModel → IMGUI / DOM    WatchAudio
                                        ↓
                         profile events → local storage adapter
```

| Owner, proposed unless present in §1 | Hard boundary |
|---|---|
| `Core/GateRun.cs` | Own phase, pause, seed, room index, stats, inventory, run clock, transitions. Ordinary flow Title → Combat → ExitReady → Draft → Combat. Final ExitReady → Won. Lost/Retry from combat. Pause overlays the exact phase. Allocate a fresh run state on retry. |
| `Core/Combat.cs`, `Attack.cs` | Plain actors with stable IDs, facing, HP/max, state and ticks. An Attack contains ID, owner, kind, origin, locked bounds, hit tick, damage, expiry and counter eligibility. Its `Contains` and clipped segment are the single authority for warnings and damage. |
| `Core/Rooms.cs`, `Rewards.cs` | Pure planning and validation, wave queue, prop state, legal draws, healing and transition idempotence. No Unity random, colliders or per-enemy MonoBehaviour. |
| `Core/Frame.cs` | Expose read-only actor poses, foot positions, active attack geometry, props, exits, HUD numbers, card IDs and ordered events such as Shot, Perfect, CounterHit, PropLit, RoomCleared, ProfileAward. Reuse arrays with counts and a frame lifetime. |
| `Runtime/PixelPainter.cs` | Move `Core/Battlefield.cs` here with its .meta when removing the final dependency from tests. Convert semantic pose + age to sprite keys. Keep `BattlefieldView.Place` and pooling. Route sound by event kind. Presentation must never call damage or advance state. |

**Migration detail.** During extraction keep the old painter compiling until `RunChecks.cs` stops referencing `Battlefield.Paint` and `NativeScene.ValidateScene` checks the new painter. Move frame-key checks to an Editor pose sweep and a small source manifest check in the same changeset. Keep pure geometry and event-sequence checks in .NET. A future 3D view could map X to world X and lane depth to Z, attach a camera and select animations from the same semantic poses. No 3D scene, asset conversion, lighting system, render-mode menu or generalized engine layer in this release.

**Tick contract.** In `WatchPlayer.Update` sample once. Consume interrupt/pause immediately. Clear accumulator on interruption and paused/menu transitions. In combat accumulate up to 5/60 s of unscaled time, consume at most five 1/60 s steps and discard excess stall time. Keep discrete edges latched until the first eligible tick, including a one-frame fire tap. Reuse held movement/fire on later ticks. Process menu navigation on real input edges even with combat frozen. Flush all tick events in order once per displayed frame, then draw the latest state. Never discard an earlier counter sound because a later tick advanced the phase.

1. Begin tick, reduce timers, finish reload, consume commands, sweep player movement and update dodge history.
2. Advance AI, reserve future attacks and spawn queued enemies. Resolve player shots including a counter from a prior tick. Cancel direct strikes owned by enemies just killed. Already falling ordnance persists until room clear.
3. Resolve committed hits in stable ID order including hazard pulses. Apply grace, queue chain fuses and award at most one perfect if no actual damage occurred. Remove dead entities after iteration.
4. Decide Lost before ExitReady. Clear only when live count, queued spawns and future waves are all zero. Emit each reward, gate and payout event once using run-local transition IDs.

Use integer ticks and integer damage. Store position in 1/256 logical pixels with fractional velocity remainder for slow depth input. Round for display only. Capture seed, rules revision and quantized input per tick for developer replay. Assert matching traces in the same rules version before promising cross-runtime replay.

### Authoring data that the tests can also read

Keep the existing `SpriteCatalog.asset` and `SoundBank.asset`. Add one serialized `GameRules` reference on WatchPlayer. Put authoring scripts in Runtime and assets under Config. A beginner can start with one asset containing serializable rows and split off templates as the content grows.

| ScriptableObject | Required fields and checks |
|---|---|
| `GameRules.asset` | Stable revision, starting stats, weapon rows, cooldowns, district plan, heal floors, references below. Reject missing IDs, duplicate IDs, invalid tick ranges and impossible caps. |
| `EnemyBook.asset` | Kind, HP, speed, preferred range, attack pattern of kind/shape/lockTicks/recovery/damage, boss threshold and sequence. No sprite names. |
| `RoomBook.asset` | District, room template IDs, entry/exit, three socket origins, allowed chunk IDs, spawn slots, packet lists and allowed hazards. Include a validated empty fallback per district. |
| `RewardBook.asset` | Numeric card ID, stat or limited effect enum, amount, rank cap, prerequisite unlock, seal price. Hardcode six effects in a switch. Avoid an ability scripting language. |

Compile once at startup. Copy into plain arrays, resolve references to indices, validate, then construct the run. Never mutate assets during a run. Keep display names and icons in a presentation lookup keyed by ID. Start .NET tests with minimal hand-authored fixtures. Once books exist, add an Editor export of normalized plain rules **to scratch** with revision and a fixture comparison. Pass that export to the .NET runner for full content sweeps, or run the same pure validator directly on compiled books in the Editor. A fixture-only pass cannot certify authored content.

Scene recipe, keeping current object names and serialized references:

```text
Assets/Watch.unity
  Main Camera   Camera orthographic size 180 at (320,-180,-10)
                AudioListener + WatchViewport
  GameController   WatchPlayer [rules] + WatchInput [viewport]
  Battlefield      BattlefieldView [SpriteCatalog, SpriteLayer.prefab]
    pooled SpriteLayer instances (SpriteRenderer)
  HUD              WatchHud (IMGUI fallback, host presenter)
  AudioRig.prefab  WatchAudio [SoundBank]
    Music          AudioSource
    Effects        AudioSource
```

Update `Editor/NativeScene.cs` load paths, validation and rebuild binding for every new serialized field. Validate inactive poses, every attack, reward ID, exit and clip, including boss transition. Validate the compiled books before build. On a disposable copy only, rebuild then reopen and validate to prove that custom bindings survive. Keep editable balance exclusively in assets the recipe references. Use a single scene and swap room data, clear leftover sprites by disabling unused pooled layers.

### Room composition without a maze

Use one 640 × 360 screen. Feet remain in X=25–615, Y=293–318. Reserve X=25–105 for entry and X=470–615 for the gate lane. Actor spawn points may use the far right during combat, never in the door activation zone. Three sockets have centres **160, 280, 400**, width 112. Each authored chunk contains named slots with offsets, a full-width clear lane mask, allowed prop IDs and a mirrored form only if marked safe. Never mirror writing, background or gate. Allow one hard obstacle per socket. Keep depth offsets at rows 295/306/317. Limit total wood to two. Use actor centre collision with wood expanded by 6 X and 2 Y on each side.

```text
Example R6      entry       L             M              R           exit
y295             →       wood(160)        ·         spawn(426)         →
y306            player       ·         keg(280)           ·          portal
y317             →           ·            ·         spawn(392)         →
Packets         [G,A,S] → [A,G,A] → [S,A,G]     Seed controls legal offsets
```

1. Derive separate 32-bit streams for layout, waves and cards from run seed, mode, cycle, room and fixed stream IDs. Use a documented integer mix then xorshift32 with a nonzero fallback. Sort candidates by numeric ID. No system string hashes or render calls consuming gameplay randomness.
2. Pick the scheduled template, guaranteed teaching prop and district art. Choose allowed chunk variants and spawn sockets by stream. Keep room 1 and boss fixed. Shuffle only ordinary groups between the authored opener and finale. Never change total budget. Require a preview marker ≥100 X from the player's current position at actual spawn. Recheck before materializing and shift to the far safe socket if needed.
3. Validate extents, spacing and caps. Check entry → exit on a 4 px X grid plus exact endpoints and three connected Y rows, testing the whole swept edge against expanded wood. Require a route with all wood intact, one safe waiting spot outside initial hazard zones, and two usable spawn sides. No armed hazard on entry. Test that each potential barrel chain leaves an escape side.
4. Retry at most eight candidates. Then use the district's open preset, preserving enemies, entrance and exit with no optional hazards. If spawn markers repeatedly fail, choose the farther of two reserved outer sockets with the full tell. Emit seed, failed rule and fallback count in development only.
5. For each revision sweep 1,000 seeds × 12 rooms per tier. Assert same seed ⇒ same layout, packet totals and cards, route exists, no missing IDs, no forbidden first packet, no softlock after scripted kills. Target <1% layout fallback and zero invalid fallbacks. Save a failing seed as a regression case.

## 5. Browser, pixel fidelity and persistence

**Bridge migration is an atomic change.** Today `Web/watch.js` returns 10 floats in the order X, Y, AimX, AimY, Point, Fire, Use, Roll, Pause, Interrupt. `Assets/Plugins/WebGL/Watch.jslib` checks the length and writes HEAPF32. `Runtime/BrowserHost.cs` allocates exactly ten floats. `GateRun.Hud` sends seven integers, and JS assumes phase ≥6 means a menu and that the magazine holds five. Reordering the enum alone breaks this coupling.

- Introduce `window.watch.version = 2` and matched `WatchReadV2` / `WatchHudV2` exports. Keep the ten inputs, append **UseHeld**, **NavEdge** (−1/0/+1), **Pick** (0 none, 1–3 direct), for **13 floats**. Derive release from held state and preserve press-only taps. Match `Controls.FromHost`, `NativeInput`, browser test heap and driver. Browser touch aims via assist and prop chord. Letterbox rejection applies to native card clicks too.
- Use explicit wire values Title 0, Combat 1, ExitReady 2, Draft 3, Won 4, Lost 5, Loadout 6. Pause is a flag. Pass a fixed int buffer plus count to the new HUD bridge. Define slots 0–19 as version, phase, flags, HP, maxHP, ammo, capacity, room, remaining enemies, kills, roll ticks, counter ticks, boss HP, boss max, selection, cardA, cardB, cardC, seals, tier. Flags 1 paused, 2 near exit, 4 reloading, 8 hazard lock. Reserve a separate infrequent update for inventory ranks, unlocks, mode, run time, cause and results. Write a golden packet test for every phase. Cache rendered values, avoid per-frame JSON and DOM rebuilds.
- At cutover switch both sides in one revision including `Web/index.html`, `watch.css`, `watch.js`, `RunChecks.cs`, `browser.cjs` and `smoke.cjs`. With no host use native input and IMGUI. On mismatched host hide obsolete controls and show a reload prompt. Never permit two input owners. Keep the `UNITY_WEBGL && !UNITY_EDITOR` boundary. Preserve pointer cancellation, source isolation, zeroing on blur, controller reconnect after neutral, menu focus and touch safe areas.
- Pixel view stays orthographic, Point-filtered, no mipmaps. Snap sprite foot anchors, avoid fractional camera motion, precompute pose keys and minimize rotated subpixel lines. Use integer presentation scale when space permits, fit down on smaller screens. Have DOM layout, `WatchViewport.Field` and pointer projection share the actual drawn rectangle. Test 1×, 2× and noninteger scales. Check outlines during motion before considering a fixed low-resolution render target.
- Keep `WebBuild.Build` validation, WebGL target, disabled compression and threads, background off. Sync title in PlayerSettings, WebBuild override, `Web/boot.js`, page title, canvas accessibility label, menu, both HUDs, instructions and credits. Preserve original work attribution. Use a Chinese title on Web and a tested title graphic or ASCII “Gu Feng Chu Guan” in Editor until native glyph coverage is proven. Browser audio starts on the first player gesture. Duck music under warnings, stop on loss and avoid restarting on every menu.
- Store only a small versioned local profile, e.g. `gufeng.profile.v1` with seals, unlocked IDs, selected weapon, cleared tier, best records and settings. Native implementation can use PlayerPrefs, hosted page a guarded localStorage adapter. Choose one store per session. Validate range, version and known IDs, write after each district award, purchase or result. No per-tick saves. A campaign payout bitmask prevents duplicate grants. Persist balance and unlock together. Preserve unreadable/newer data, fall back to memory with a visible warning, offer no silent reset. Test refresh, denied storage, malformed data, duplicate result and purchase. No identity, account link, server, continuation save or writes to legacy Dora keys. Verify product-name change and storage isolation on the same origin.

## 6. Asset ledger and production limits

### P0 · already imported, no pixel edits

All files in this table are under `Unity/Assets/Resources/`. Row numbers are one-based in **frames.txt**. Brace notation expands to exact registered keys. Every PNG matches the corresponding `assets/art/` source. All eight importers use Point and no mipmaps. Keep the two 640 × 360 images at 1:1 in logical space. Character sheets are much larger than their rendered sizes. Preserve the current approximately 64–66 px actor height and hand-check foot alignment.

| PNG | Source dimensions | Rows / keys | Use |
|---|---:|---|---|
| `street.png` | 640 × 360 | 1 · `street` | Inner city. Moon, closed shutters and lamps already tell the story. |
| `gate.png` | 640 × 360 | 2 · `gate` | Gatehouse and boss. Arch at right, add removable bars via draw quads. |
| `actors-hd.png` | 2018 × 531 | 3–11 · `soldier_{idle,fire,hit,run,step,roll}`, `child_{idle,run,step}` | All six soldier poses as-is. Retire the three child keys from gameplay. Preserve source, art and catalog rows for initial parity. |
| `actors_enemies_anim.png` | 1992 × 1476 | 12–35 · 12 each for `en_brk_` and `en_gun_` | Axe and gun. Use already registered recovery, peak, idle and fall frames for readable timing. See exact suffixes below. |
| `scene_dark_pixel.png` | 512 × 432 | 36 · `dp_shadow_contact` | Anchor feet. Show gold notch over it during the counter. |
| `props_ming.png` | 1024 × 240 | 37 · `pickup_ammo` | Ammunition pouch. Keep medicine visually distinct. |
| `sprites.png` | 1024 × 512 | 38–39 · `cover_wood`, `winch` | Breakable wood, gate latch decoration. No winch quest. |
| `vfx_ming_fx.png` | 2010 × 181 | 40–46 · `debris_0`, `hit_spark_0`, `flame_{0,1,2,3}`, `muzzle_0` | Broken cover, normal/gold hit, falling fire and shots. |

- `en_brk_` suffixes are `windup_peak, windup, walk_1, walk, walk_0, walk_3, walk_2, fall_0, fall_1, hit, cleave, recover`.
- `en_gun_` suffixes are `down, fall_0, fall_1, idle_0, idle_1, walk_0, walk_1, walk_2, walk_3, hit, aim, fire`.
- **Total 46 keys, 43 usable after retiring 3.** `-` is a synthetic white texture in `BattlefieldView.Awake`, outside the 46. Use it for HP, floor stripes, timing brackets, exit bars and a medicine cross in the slice. Eight full sheets would take about **22.23 MiB** as RGBA32 without mipmaps. This is a pixel-count estimate, not a measured browser heap. Removing three rows alone saves no texture memory.

### P0 audio · all ten imported OGGs

All ten are stereo 48 kHz Vorbis sources referenced by `SoundBank.asset`. Durations below use the final Ogg granule divided by source sample rate. They describe the files on disk. Check attack transients, clipping, loop seams and volume by ear in Play and Web before sign-off. The bank defaults are .35 music and .65 effects. Both AudioRig sources have play-on-awake and loop off.

| Relative to Resources | Seconds | Reuse unchanged |
|---|---:|---|
| `Combat/actor_hit.ogg` | 0.44 | Player hurt only |
| `Combat/campaign_failed.ogg` | 1.25 | Run loss, once |
| `Combat/enemy_warn.ogg` | 0.36 | Locked danger, priority over incidental sounds |
| `Combat/gate_slam.ogg` | 1.45 | Boss gate seals on entry |
| `Combat/gate_winch_start.ogg` | 0.58 | Bars lift on clear |
| `Combat/prop_break.ogg` | 0.68 | Wood and provisional blast |
| `Combat/reload_solved.ogg` | 0.44 | Reload completion |
| `Combat/segment_clear.ogg` | 0.92 | District award and escape |
| `Combat/shot.ogg` | 0.68 | Firelock |
| `gate_siege_45s.ogg` | **80.00** | Boss opening. Despite its name, the track lasts 80 seconds. Play once, transition to a tested pulse bed if the duel continues. Never time the boss from audio. |

### P1 · uncover existing content before commissioning art

The PNGs contain more pixels than the registered catalog exposes. These names were checked in root XML `.clip` files. They need registration before a draw call will work.

| Existing source | Add to the selection | Purpose |
|---|---|---|
| `assets/art/actors_enemies_anim.clip` | `en_shd_` (10 keys: idle, walk_0–3, bash_antic, bash, hit, fall_0–1) and `en_ldr_` (11 keys: idle, walk, walk_0–3, aim, fire, hit, fall_0–1) | Shield and cloaked boss on the same loaded texture. Boss uses walk with a thrust streak for 破阵. |
| `assets/art/scene_dark_pixel.clip` | `dp_brazier`, `dp_scorch_zone` | Brazier and burn scar. |
| `assets/art/props_ming.clip` | `pickup_bell`, `pickup_quickbelt`, `pickup_wedge`, `pickup_shield` | Four starting relic icons. Use text badges for unlockables. |
| `assets/art/vfx_ming_fx.clip` | `flag_red_0` through `flag_red_3` | Barracks identity, boss signal and exit pennant. |
| `assets/art/tower.png` | Add one full-frame `tower` row, 640 × 360. Outside Unity Resources today. | Existing cold stone tower, lit window and flat road match the middle district. A flag and sound imply the drum post. |
| `assets/audio/` outside Unity | Audition `combat/afterimage_whoosh.ogg`, `combat/shot_enemy.ogg`, `ui/talent_pick.ogg`, `ui/menu_confirm.ogg`, `bgm/street_alley_tension.ogg`, `bgm/layer_combat_pulse.ogg`. | Roll, enemy shot, provisional gold cue, selection, street and escalating pulse respectively. Import only approved clips. Check source notes and loops first. |

Exactly those image additions take the catalog to **78 rows** before any new art (46 + 21 + 2 + 4 + 4 + 1). Do not bulk-register `sprites.clip`. It shares soldier names with `actors-hd`, and `SpriteCatalog.Visit` rejects duplicate keys.

**New production ceiling.** P0 has no mandatory new files beyond code/data. P1 commission at most a **single 64 × 32 transparent strip** with two 24 × 30 barrel states (intact, fuse) and one 12 × 12 medicine icon, plus one short dry metal counter ping and one muffled barrel blast if auditions fail. Use overlays for cracked wood, fuse sparks, boss sights and dawn. P2 only if blind testing confuses attacks, draw two boss-specific thrust poses and a clearer shield recovery. Defer extra backgrounds, weapon sheets, live portraits, new score and 3D assets.

**Title risk found in the files.** The bundled `assets/font/longcang-brush.ttf` cmap lacks **锋**. `lxgw-neo-zhisong.ttf` maps all four title glyphs. Current `Web/watch.css` h1 tries Brush then Song, risking one mismatched glyph. Use Song for the entire title in the slice. Later hand-letter four pixel glyphs or obtain a consistent licensed subset. Check every Chinese card, hint and result string against the actual shipped font. Preserve OFL files, existing credits, original team attribution, code and asset license files and a modification note.

**Asset change checklist, one reviewed unit per batch**

1. Keep root source and Unity copy identical. Extend `tools/unity-web/web.py` `SHEETS` and its hardcoded full-frame list for tower. Add new XML rectangles in source order. Produce ASCII `frames.txt` from the exact selected order. The current `stage()` copies and compares, it does not regenerate. Never edit just the Unity copy.
2. Preserve importer GUIDs, include .meta for additions. Keep textures ≤2048 on each side per `Editor/WebBuild.cs` PixelArt. Add textures to SpriteCatalog, verify pivot, top-left conversion, dimensions and no overlaps with neighbouring art. Confirm the new key count and test all poses.
3. For effects synchronize `SOUNDS`, Resources/Combat copies, `NativeScene.CueNames`, bank and event mapping. Root `gate/gate_slam` and `ui/segment_clear` already map into Combat. Give music its own explicitly verified list, fields and rebuild bindings alongside `siege`. Keep audio cue names unique. Extend tests that currently assume every effect lives under Combat.
4. Check `web.py stage`, native validation and real Web rendering before accepting the changeset. Keep only the approved subset in Resources. Retain the source archive outside the playable set.

## 7. Delivery plan · small Plastic changesets

### Branch and review practice for future authorized implementation

This document creates no branches. Use the full Plastic client and a separate development workspace for implementation. Record the current clean parent changeset on `/main` when each task begins. This audit references cs:10. If main has advanced, inspect drift first. Use one short child branch per row below, e.g. `/main/gf-03-counter`. Keep one active task at a time. Do not initialize Git in the Plastic workspace.

- Treat a Plastic branch review as the PR equivalent. Each review contains the goal, parent CS, affected paths, one fixed seed, reproduction steps, before/after result, test evidence and omissions. Split a large row into compiling changesets for tests, implementation and presentation. Merge a complete working row before starting its successor.
- Confirm actual server locks. `lock.conf` lists .unity, .prefab, .asset, .mat, .png, .ogg, .ttf and other art formats. Its presence does not prove enforcement. Coordinate exclusive edits before starting. Keep XML .clip and generated frame rows in sync. Include new .meta files. Check `ignore.conf` and pending changes for caches, build logs, test binaries and unrelated assets.
- AI drafts one focused patch with failing cases and expected traces. The developer reviews each serialized change, plays the acceptance case, and chooses balance values. For scene edits, author in an isolated Editor copy, inspect the exact approved asset and .meta changes before bringing them into the task branch. Do not copy Library or autogenerated settings wholesale.
- Review incoming main changes, integrate needed changes into the child and rerun affected checks. Merge to main through a reviewed Plastic merge changeset when authorized. Verify on a fresh staged copy. Roll back by an inverse changeset referencing the failing integration and retest. No destructive workspace resets, rewritten history, tags, release or deployment implied.

### Verification key

Commands below are for **future development**, from the repository root. Use Python 3.10+ and PyYAML. On windows-vm substitute the installed Python launcher for `python3`. Set `BUILD_SCRATCH_ROOT` to an external local disk, verify ≥20 GiB free before staging, keep task growth under 8 GiB. Default script output is under `~/.build/lone-blade/unity-web/`. Keep the Unity project copy and all generated products there. Do not open the live audit workspace in Unity.

| Key | Verification |
|---|---|
| N | `python3 tools/unity-web/check-native.py` and `python3 tools/audit-assets.py`. Check pending scope and whitespace in Plastic. `git diff --check` and `python3 tools/check-repo.py` require Git metadata and are not Plastic gates. Add Unity-specific tests for content and fonts. |
| C | `python3 tools/unity-web/web.py test` with .NET 10 SDK. Includes stage and the C# harness. Replace escort assertions with equivalent new win, lose, retry, pause, resource, timing and target tests in the same task as the behaviour change. |
| E | `python3 tools/unity-web/web.py stage`. On **windows-vm**, open the printed Unity copy in **6000.7.1f1**, open `Assets/Watch.unity`, run **Westward Watch → Rebuild → Validate Native Scene** outside Play, press Play and focus Game. Test native controls, sprites, audio, HUD and pacing. Record Console errors, seed, room and outcome. No Web module needed for this pass. |
| B | `python3 tools/unity-web/web.py browser` with Node, Playwright and Chromium. Exercises .jslib, fake heap, .NET driver and DOM. Its static backdrop cannot prove Unity rendering, audio or WASM. |
| W | Set `UNITY_EDITOR` to the licensed matching executable with Web Build Support. Run `python3 tools/unity-web/web.py build`, then `python3 tools/unity-web/web.py smoke` and `python3 tools/unity-web/web.py serve --port 8080`. Verify the new successful site path, since failed builds can leave an older last-build pointer. Smoke uses real WASM. Inspect gameplay and audio manually over HTTP. |
| D | Real desktop browser and controller, iPad Safari and Android Chrome on a controlled test host. The helper serves loopback only. Phone access requires a separately approved reachable preview. Emulation covers only part of this gate. |

### Milestones and acceptance

Rows are in dependency order. A task should fit a focused session or two. For larger rows, separate rules and tests from wiring, then integrate them on the same task branch. Every integrated row must still boot. Keep a disposable developer fixture for exact positions, HP, seed, room and timer setup, excluded from release input.

| Branch suffix | Smallest reviewable outcome | Pass condition and how to verify |
|---|---|---|
| 00-baseline | Record cs:10 behaviour, fixture inputs, status and known gaps. No gameplay changes. | N/C/E. Reproduce current title, escort, winch, loss and retry. Record whether keyboard, pad and audio work on the VM. Keep old evidence for comparison. |
| 01-clock | Fixed ticks, edge latch and pause reset around existing GateRun. | C/E. Drive identical tick inputs through 30/60/120 Hz frame schedules. Same shot, roll and HP trace. No duplicate Use, skipped tap or burst on refocus. |
| 02-threat | Replace gun/axe checks with locked shapes. Draw them at feet in the existing scene. | C/E. Test gun depth 7 vs 8, axe distance 53 vs 54 and behind. Walk out of the visible line with sound muted and take no damage. |
| 03-counter | Add dodge history, gold shot and feedback. Keep old mission temporarily. | C/E. Verify §2 boundary ticks, no reward from idle misses, one charge under two impacts, reload bypass, held fire, cancellation on damage and repeatability with a pad. |
| 04-bridge | Add V2 adapter, typed HUD model, native and DOM navigation fixtures while existing mission still runs through the old path. | B/E. Round-trip 13 values and 20 HUD slots in synthetic fixtures. Click each of three cards, cancel pointers, disconnect/reconnect, ensure one selection. Keep the existing live bridge until cutover. |
| 05-street | Switch atomically to V2 and one fixed street → ExitReady → Won. Remove old quest phases, child drawings, Defend music rule, prompts and title strings. Update browser driver and smoke at cutover. | N/C/E/B/W. First confirm gives control with a gunner present. No child in title, combat or results. Kill all four, walk to 587, use, win. Idle to die, retry at 100 HP. Real smoke asserts new stable HUD state rather than old Chinese copy. |
| 06-draft | Add a second fixed room, three fixed cards, one wood block and the heal floor. | C/E/B/W. Select each card across retries. Verify actual shot damage, timing window or cooldown in room 2. At 1 HP enter at 40 exactly once. Shots hit wood, third hit opens path. Death in room 2 returns to 1 without cards. **Vertical slice gate.** |
| 07-view | Extract PixelPainter, semantic events, HUD snapshot and audio routing. | N/C/E. Core compiles without Unity or sprite keys. Sweep all existing poses in Editor. Compare the same seed trace with and without a view. No duplicated audio during catch-up. |
| 08-books | Add compiled ScriptableObject books and validation/rebuild bindings. | N/C/E. In a disposable stage break an ID, a cue and a template reference separately. Each validation names the fault. Rebuild a fresh copy and revalidate. Editing enemy HP changes play without editing C#. |
| 09-rooms | Implement seeded sockets, reserved spawns, scheduler, fallback and authored rooms 1–4. | C/E. Sweep 1,000 seeds per available room. Inject an invalid candidate set and get the open fallback. Stand on a spawn marker, reach every exit, check pause mid-wave. |
| 10-props | Add brazier, barrel, fall zone and field drops in separate small changesets. | N/C/E. Verify fuse timing, both factions hit, one chain event per barrel, no gold farming, damage before heal, no flame on draft, no softlock behind cover. |
| 11-atlas | Register the P1 keys and tower. Wire approved cues and title typography. | N/E/W. Stage parity, 78 baseline-plus-reuse keys before new strip, full pose/clip sweep, correct tower road, clear title glyphs, stereo audition and readable flags at 1×. |
| 12-barracks | Add shield, rooms 5–8, uniform draws from the legal card pool with all starting relics. | C/E/B. Compare front/back/recovery damage. Clear room 8 with base gun, verify first district heal, packet sizes, no duplicate choices and correct card text. |
| 13-gate | Add rooms 9–11 and final entry floor. | C/E. Validate all 11 rooms across seeds. Bait a fall into a shield, clear with 1 HP, enter boss fixture with 60. No pending fall crosses the door. |
| 14-duel | Implement boss moves individually, then phase switch, escape and results. | C/E/W. Force 826→825, verify a single transition, two independent lock lines, no roll required, death trade loses. Kill before and after the 80 s track ends. Only the lit gate grants victory. **Complete run gate.** |
| 15-profile | Add local seals, two relic unlocks, short gun loadout and difficulty tiers. | C/E/B/W. Test new profile, repeated award event, insufficient funds, exact debit, reload, corrupted/newer data and denied storage. No profile grants permanent stats. Finish tier 2 to unlock tier 3. |
| 16-polish | Balance, accessibility, input parity and Web release-candidate checks. | N/C/E/B/W/D. Full seed sweep for each tier. Ten complete standard runs, median 10–15 min, no unreachable rewards, no missing art or errors. Review licences, source attribution and device evidence. **2D sign-off.** |
| 17-endless | Optional repeat-cycle mode in a separate branch after sign-off. | C/E/W. Cross three cycle boundaries, verify HP floor, capped reserves, exhausted-card fallback, stable pool size and zero seals. Check retry returns to the selected mode's opening room. |

**Sequence detail.** For 09–10 use existing quads, wood, flames and temporary marks for missing art. Switch to registered frames only in 11. At 12 use the production legal draft rules, with locked relics excluded until 15. At 13 keep a temporary room-12 target fixture until 14. Remove fixture access from player builds. Keep all intermediate content reachable through normal play or an Editor-only test harness.

### Playtest gates and stop rules

- **Vertical slice.** Watch three first attempts with no coaching. At least two players should voluntarily avoid a marked line and land a gold shot by their third room-1 try. Ask what triggered gold. If unclear, improve lock contrast, sightline placement or the return-shot cue before adding districts. Keep a fixed-seed idle and stationary-fire test for a late mixed room once it exists. A passive strategy should lose there.
- **Editor on windows-vm.** Try 1280 × 720, 1600 × 720 and 720 × 1280 Game views. Check centre maps to (320,180), bars ignore clicks, roll stays visible, feet align, overlapping marks remain readable, IMGUI does not hide the lane. Alt-tab mid-roll, pause during an enemy lock and while drafting, replay ten times. Watch pooled objects, memory and Console. Physical pad and audio require working VM passthrough. Record missing hardware as untested.
- **Browser only.** Check actual loading and first-gesture sound, rapid focus changes, three-finger move/fire/roll, hold-Use prop targeting, thumb-safe draft selection, rotation, address-bar resizing, touch cancellation, mixed keyboard and controller, reconnect with sticks held, browser refresh and profile recovery. Verify WASM MIME type and absence of stale bridge assets. Measure the busiest room after warm-up. Aim for 60 fps on the reference desktop and playable 30 fps on the tested phone, with identical gameplay tick rules. Report frame times and device context separately.
- **Scope stop.** If the slice fails, stop adding content. If the full run slips, cut endless, extra cues, bespoke boss frames and cosmetic variants first. Protect the readable tell, both dodge paths, three districts, final duel, floor heal, reliable retry and device parity. Revisit 3D only after these gates pass.

