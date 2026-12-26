using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Contracts;
using static Westward.Contracts.HudSlots;

var json = new JsonSerializerOptions { IncludeFields = true, Converters = { new JsonStringEnumConverter() } };
JsonNode Read(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(args[0], name + ".json")));
void Check(bool ok, string message)
{
    if (!ok) throw new InvalidDataException(message);
}

// Keep the v0 files frozen. Every added field must have its explicit neutral
// value when reading these packets. Still require the exact original field set.
T Decode<T>(JsonNode node)
{
    var value = node.Deserialize<T>(json);
    var expected = node.DeepClone();
    if (typeof(T) == typeof(TickInput))
    {
        foreach (string key in new[] { "JumpPressed", "JumpHeld", "SlidePressed", "UseReleased" })
            expected.AsObject().Add(key, false);
        foreach (string key in new[] { "TargetNavX", "TargetNavY" })
            expected.AsObject().Add(key, 0);
    }
    if (typeof(T) == typeof(Frame)) expected.AsObject().Add("World", null);
    if (typeof(T) == typeof(SimEvent[]))
        foreach (var row in expected.AsArray())
        {
            row.AsObject().Add("RoomInstance", 0);
            row.AsObject().Add("SubjectKind", "None");
            row.AsObject().Add("TargetKind", "None");
        }
    Check(JsonNode.DeepEquals(expected, JsonSerializer.SerializeToNode(value, json)), typeof(T).Name);
    return value;
}

void CheckSlots(Type type, int count, string names)
{
    var keys = names.Split(' ');
    Check(keys.Length == count, type.Name);
    for (int i = 0; i < count; i++)
        Check((int)type.GetField(keys[i]).GetRawConstantValue() == i, keys[i]);
}

Check(SimTime.Hz == 60 && SimTime.MaxCatchUpTicks == 5 && SimTime.RollExitBufferTicks == 6, "time");
Check(WatchReadV2.Version == 2 && HudSlots.Version == 2, "version");
CheckSlots(typeof(WatchReadV1), WatchReadV1.Count, "X Y AimX AimY Point Fire Use Roll Pause Interrupt");
CheckSlots(typeof(HudSlotsV1), HudSlotsV1.Count, "Phase Flags Hp Ammo Seconds Kills Enemies");
CheckSlots(typeof(WatchReadV2), WatchReadV2.Count, "X Y AimX AimY Point Fire Use Roll Pause Interrupt UseHeld NavEdge Pick");
CheckSlots(typeof(HudSlots), Count, "Ver Phase Flags Hp MaxHp Ammo Capacity Room Enemies Kills RollTicks CounterTicks BossHp BossMax Selection CardA CardB CardC Seals Tier");
var inputs = Read("input-v2-13").AsArray();
var ticks = new Dictionary<string, TickInput>();
foreach (var row in inputs)
{
    var wire = row["Raw"].Deserialize<float[]>();
    var name = (string)row["Name"];
    Check((int)row["Tick"] == ticks.Count + 1 && wire.Length == WatchReadV2.Count, name);
    Check(wire.Take(2).All(x => Math.Abs(x) <= 1) && wire.Skip(4).Take(7).All(x => x == 0 || x == 1)
        && wire[11] is -1 or 0 or 1 && wire[12] is 0 or 1 or 2 or 3, name);
    var expectedTick = Decode<TickInput>(row["Expected"]);
    ticks.Add(name, expectedTick);
    if ((bool)row["FocusLost"])
        Check(expectedTick.Interrupt && !expectedTick.FireHeld && !expectedTick.UseHeld
            && !expectedTick.RollPressed, name);
    else if (name == "blocked")
        Check(wire[WatchReadV2.Fire] == 1 && !expectedTick.FireHeld, name);
    else
        Check(expectedTick.X == wire[0] && expectedTick.Y == wire[1]
            && expectedTick.AimX == wire[2] && expectedTick.AimY == wire[3]
            && expectedTick.Point == (wire[4] == 1) && expectedTick.FireHeld == (wire[5] == 1)
            && expectedTick.UsePressed == (wire[6] == 1)
            && expectedTick.RollPressed == (wire[7] == 1 && (int)row["RollRemaining"] == 0)
            && expectedTick.PausePressed == (wire[8] == 1) && expectedTick.Interrupt == (wire[9] == 1)
            && expectedTick.UseHeld == (wire[10] == 1) && expectedTick.NavEdge == wire[11]
            && expectedTick.Pick == wire[12], name);
}
Check(ticks["normal"].FireHeld && ticks["focus-lost"].Interrupt && !ticks["blocked"].FireHeld
    && ticks["resume"].FireHeld && ticks["menu"].NavEdge == -1 && ticks["pick"].Pick == 3, "input cases");
Check(inputs.Where(r => (bool)r["Overlay"]).Select(r => (string)r["Name"])
    .SequenceEqual(new[] { "menu", "pick" }), "overlay");
Check(inputs.Any(r => (int)r["RollRemaining"] == SimTime.RollExitBufferTicks && (int)r["Raw"][WatchReadV2.Roll] == 1)
    && inputs.Where(r => (int)r["RollRemaining"] > 0).Select(r => (int)r["RollRemaining"])
    .SequenceEqual(new[] { 6, 5, 4, 3, 2, 1 }) && ticks["roll-exit"].RollExitBuffered
    && ticks.Values.Count(t => t.RollExitBuffered) == 1 && !ticks["consumed"].RollPressed, "roll");

var frame = Decode<Frame>(Read("frame-gunner-lock"));
var gun = frame.Attacks.Single();
var player = frame.Actors.Single(a => a.Kind == ActorKind.Player);
var shooter = frame.Actors.Single(a => a.Id == gun.OwnerId);
Check(frame.ActorCount == frame.Actors.Length && frame.AttackCount == 1 && frame.PropCount == 1
    && (player.Flags & 2) != 0 && shooter.Kind == ActorKind.Gunner && gun.Kind == AttackKind.GunLine
    && gun.Bounds.X0 <= player.X && player.X < gun.Bounds.X1 && gun.Bounds.Y0 <= player.Y
    && player.Y < gun.Bounds.Y1 && gun.TicksToResolve + shooter.PoseAgeTicks == gun.LockTicks
    && frame.Props.Single().Kind == PropKind.Wood && frame.Exit.State == ExitState.Locked, "gunner lock");

var events = Decode<SimEvent[]>(Read("events-perfect-counter"));
Check(string.Join(" ", events.Select(e => e.Kind)) == "Shot PerfectDodge CounterHit EnemyDied RoomCleared ProfileAward", "events");
for (int i = 0; i < events.Length; i++)
    Check(events[i].Seq == i + 1 && (i == 0 || events[i].Tick >= events[i-1].Tick), "sequence");
Check(events[1].B == events[2].C && events[1].A == events[2].B && events[2].Tick > events[1].Tick
    && events[2].Tick <= events[1].Tick + events[1].Value && (events[2].Flags & 1) != 0, "counter");

var hud = new HudModel();
Array.Fill(hud.Slots, 99);
hud.Clear();
Check(hud.Slots.Select((v, i) => v == (i == Ver ? HudSlots.Version : i == Selection ? -1 : 0)).All(x => x), "clear");
var samples = Decode<Dictionary<string, int[]>>(Read("hud-20-samples"));
foreach (var phase in Enum.GetValues<WirePhase>().Where(p => p <= WirePhase.Loadout))
    Check(samples[phase.ToString()][Phase] == (int)phase, phase.ToString());
foreach (var slots in samples.Values)
    Check(slots.Length == Count && slots[Ver] == HudSlots.Version && (slots[Flags] & ~15) == 0
        && slots[Selection] is >= -1 and <= 2 && slots[Room] is >= 1 and <= 12
        && slots[Tier] is >= 0 and <= 2 && slots[Capacity] == 5, "HUD slots");
Check(samples["Paused"].SequenceEqual(samples["Combat"].Select((v, i) => i == Flags ? v | (int)HudFlags.Paused : v))
    && samples["Boss"][BossHp] == 825 && samples["Boss"][BossMax] == 1650, "HUD overlays");

// System.Text.Json cannot populate readonly fields via the default struct constructor.
var source = Read("rules-min");
var rules = source.Deserialize<GameRules>(json);
var stats = source["Start"].Deserialize<Dictionary<string, int>>();
rules.Start = new StatBlock(stats["MaxHp"], stats["Damage"], stats["FireIntervalTicks"],
    stats["ManualReloadTicks"], stats["EmptyReloadTicks"], stats["WalkSpeed"], stats["DepthSpeed"], stats["RollCooldownTicks"]);
var heal = source["Heal"];
rules.Heal = new HealRule((int)heal["NormalPct"], (int)heal["ElevatedPct"], heal["ElevatedRoomIds"].Deserialize<int[]>());
Check(JsonNode.DeepEquals(source, JsonSerializer.SerializeToNode(rules, json)), "rules round trip");
var snapshot = new CompiledRules(rules);
var seed = Read("seed-room1");
var expected = seed["Expected"];
var room = snapshot.Rooms.Rooms.Single(r => r.Id == (int)seed["Room"]);
var enemies = snapshot.Enemies.Enemies.ToDictionary(e => e.Id);
Check((int)seed["Seed"] == 20261222 && (int)seed["Revision"] == snapshot.Revision
    && snapshot.Rooms.Rooms.Length == 2 && room.Fixed && room.TemplateId == (int)expected["TemplateId"]
    && room.ChunkIds.SequenceEqual(expected["ChunkIds"].Deserialize<int[]>())
    && room.ChunkIds.SelectMany(id => snapshot.Rooms.Chunks.Single(c => c.Id == id).PropIds)
        .SequenceEqual(expected["PropIds"].Deserialize<int[]>()), "fixed layout");
Check(enemies[1].Kind == EnemyKind.Gunner && enemies[2].Kind == EnemyKind.Axe
    && room.Packets.SequenceEqual(expected["Packets"].Deserialize<int[][]>().SelectMany(p => p))
    && room.Packets.Sum(id => enemies[id].Hp) == (int)expected["TotalEnemyHp"]
    && (int)expected["FirstGunnerX"] == 315 && (int)expected["FirstLockTick"] == 30
    && enemies[1].Attacks.Single().LockTicks + (int)expected["FirstLockTick"] == (int)expected["FirstResolveTick"], "opener");
var cards = expected["DraftCardIds"].Deserialize<int[]>();
Check(cards.Distinct().Count() == 3 && cards.SequenceEqual(snapshot.Rewards.Cards.Select(c => c.Id))
    && cards.SequenceEqual(samples["Draft"][CardA..(CardC + 1)]), "draft");
Console.WriteLine($"PASS Contract v0: {ticks.Count} inputs, gunner lock, {events.Length} events, {samples.Count} HUD packets, rules + seed");
Round2Checks.Run(Path.Combine(args[0], "v3"));
Round3Checks.Run();
