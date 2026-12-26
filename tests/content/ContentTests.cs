using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Content;
using Westward.Contracts;

var json = new JsonSerializerOptions { IncludeFields = true, Converters = { new JsonStringEnumConverter() } };
string path = args.Length == 0 ? "tests/contracts/fixtures/rules-min.json" : args[0];
SampleChecks.Run(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),"../../content/round2-campaign.json")));
Round3ContentChecks.Run();
#if M2_INTEGRATION
AssetChecks.Run();
#endif
var source = JsonNode.Parse(File.ReadAllText(path));
var seedFile = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(path), "seed-room1.json")));
var fixture = new RulesCompiler(requireCampaign: false);
var compiler = new RulesCompiler();

void Check(bool ok, string detail)
{
    if (!ok) throw new Exception(detail);
}

GameRules Minimal()
{
    var rules = source.Deserialize<GameRules>(json);
    var s = source["Start"].Deserialize<Dictionary<string, int>>();
    rules.Start = new StatBlock(s["MaxHp"], s["Damage"], s["FireIntervalTicks"], s["ManualReloadTicks"],
        s["EmptyReloadTicks"], s["WalkSpeed"], s["DepthSpeed"], s["RollCooldownTicks"]);
    var h = source["Heal"];
    rules.Heal = new HealRule((int)h["NormalPct"], (int)h["ElevatedPct"], h["ElevatedRoomIds"].Deserialize<int[]>());
    return rules;
}

GameRules Campaign() => CampaignRules.Create();

var minimal = Minimal();
Check(!compiler.Validate(minimal).Ok, "production accepted fixture");
var min = fixture.Compile(minimal);
uint seed = (uint)(int)seedFile["Seed"];
var golden = seedFile["Expected"];
var first = new RoomPlanner(min).Plan(seed, 1);
Check(min.Revision == (int)seedFile["Revision"] && first.TemplateId == (int)golden["TemplateId"] &&
    first.ChunkIds.SequenceEqual(golden["ChunkIds"].Deserialize<int[]>()) && first.Props.Length == 0 &&
    first.Spawns.Any(s => s.X == (int)golden["FirstGunnerX"] && s.Y == 306) &&
    JsonNode.DeepEquals(JsonSerializer.SerializeToNode(first.Packets), golden["Packets"]) &&
    first.Packets.SelectMany(p => p).Sum(id => min.Enemies.Enemies.Single(e => e.Id == id).Hp) == (int)golden["TotalEnemyHp"] &&
    Rewards.Draft(min, seed, 1).SequenceEqual(golden["DraftCardIds"].Deserialize<int[]>()), "seed-room1");
var second = new RoomPlanner(min).Plan(seed, 2);
Check(second.Props.Single().X == 160 && second.Props[0].Y == 295 && !second.UsedFallback, "fixture bypass");
Check(JsonNode.DeepEquals(source, JsonSerializer.SerializeToNode(minimal, json)), "compiler wrote to input");
var campaign = Campaign();
var compiled = compiler.Compile(campaign);
var independent = compiler.Compile(campaign);
var baseline = JsonSerializer.Serialize(compiled, json);
campaign.Weapons[0].Damage = campaign.Enemies.Enemies[0].Attacks[0].LockTicks = campaign.TierRecoveryPct[0] = 99;
campaign.Enemies.Boss.AboveHalf[0] = campaign.Enemies.Boss.BelowHalf[0] = campaign.Heal.ElevatedRoomIds[0] = 99;
campaign.Rooms.FallbackRoomIds[0] = campaign.Rooms.Rooms[0].Packets[0] = campaign.Rooms.Rooms[9].HazardIds[0] = 99;
campaign.Rooms.Chunks[3].PropIds[0] = campaign.Rooms.Chunks[0].SpawnSlotIds[0] = campaign.Rooms.Rooms[0].ChunkIds[0] = 99;
campaign.Rewards.Cards[0].Amount = campaign.Rewards.RelicIds[0] = campaign.Rewards.SupplyIds[0] = 99;
independent.Rooms.Rooms[0].Packets[0] = 42;
Check(JsonSerializer.Serialize(compiled, json) == baseline, "shared snapshot");
Check(!compiler.Validate(null).Ok && !compiler.Validate(new GameRules()).Ok, "missing books");
int rejected = 0;
void Reject(Action<GameRules> mutate, string expected)
{
    var r = Campaign();
    mutate(r);
    var report = compiler.Validate(r);
    Check(!report.Ok && report.Errors.Any(e => e.Contains(expected)), expected + ": " + string.Join(", ", report.Errors));
    try { compiler.Compile(r); }
    catch (ArgumentException e) when (e.Message.Contains(expected)) { rejected++; return; }
    throw new Exception("compiled invalid " + expected);
}

Reject(r => r.Revision = 0, "Revision");
Reject(r => r.Weapons[0].Id = 0, "Id");
Reject(r => r.Weapons[0].FireIntervalTicks = -1, "FireIntervalTicks");
Reject(r => r.Enemies.Enemies[0].Attacks[0].LockTicks = 0, "LockTicks");
Reject(r => r.Enemies.Enemies[1].Attacks[0].RecoveryTicks = int.MaxValue, "RecoveryTicks");
Reject(r => r.Enemies.Enemies[0].Attacks[0].Shape = (ShapeKind)255, "Shape");
Reject(r => r.Enemies.Enemies[0].Attacks[0].Id = 2, "duplicate ID");
Reject(r => r.Enemies.Boss.PhaseHp = 826, "PhaseHp");
Reject(r => r.Enemies.Boss.AboveHalf[0] = 1, "AboveHalf");
Reject(r => r.Enemies.Boss = null, "Boss");
Reject(r => r.Heal.ElevatedRoomIds[0] = 6, "ElevatedRoomIds");
Reject(r => r.TierRecoveryPct[1] = 101, "TierRecoveryPct");
Reject(r => r.Rooms.Rooms[0].District = 2, "District");
Reject(r => r.Rooms.Rooms[5] = null, "Rooms");
Reject(r => r.Rooms.Rooms[5].Id = 7, "duplicate ID");
Reject(r => r.Rooms.Rooms[2].ChunkIds[0] = 29, "ChunkIds");
Reject(r => r.Rooms.Rooms[2].Packets[0] = 29, "Packets");
Reject(r => r.Rooms.Chunks[0].Socket = 4, "Socket");
Reject(r => r.Rooms.Chunks[1].SpawnSlotIds = null, "SpawnSlotIds");
Reject(r => r.Rooms.FallbackRoomIds[0] = 2, "FallbackRoomIds");
Reject(r => r.Rooms.FallbackRoomIds = new[] { 1 }, "FallbackRoomIds");
Reject(r => r.Rooms.Chunks[2].SpawnSlotIds = new[] { 1 }, "SpawnSlotIds");
Reject(r => r.Rewards.Cards[0].RankCap = 3, "RankCap");
Reject(r => r.Rewards.Cards[1].Amount = 3, "Amount");
Reject(r => r.Rewards.Cards[2].Effect = (RewardEffect)0, "Effect");
Reject(r => r.Rewards.Cards[8].SealPrice = 3, "SealPrice");
Reject(r => r.Rewards.Cards[9].UnlockId = 0, "UnlockId");
Reject(r => r.Rewards.Cards[0].UnlockId = 9, "UnlockId");
Reject(r => r.Rewards.SupplyIds[0] = 9, "SupplyIds");
Reject(r => r.Weapons = r.Weapons.Take(1).ToArray(), "Weapons");
Reject(r => r.Weapons[1].NearX = 101, "NearX");
Reject(r => r.Enemies.Boss.BelowHalf[1] = 4, "BelowHalf");
Reject(r => r.Enemies.Enemies[3].Attacks[3].RecoveryTicks = 1, "RecoveryTicks");
Reject(r => r.Enemies.Enemies[2].Attacks[0].Shape = ShapeKind.GunLine, "Shape");
Reject(r => r.Rooms.Rooms[8].HazardIds[0] = 2, "HazardIds");
Reject(r => r.Rooms.Rooms[11].HazardIds = new[] { 1 }, "HazardIds");
Reject(r => r.Rooms.Rooms[10].Packets[0] = 2, "escort");
Reject(r => r.Rooms.Rooms[1].Packets[2] = 3, "early shield");
Console.WriteLine($"PASS fixture, deep copy, {rejected} named invalid rules + null books");

int Heal(int hp, int max = 100, int room = 2) => Rewards.FloorHeal(min.Heal, hp, max, room);
Check(Heal(0) == 0 && Heal(1) == 40 && Heal(48) == 56 && Heal(95) == 100 && Heal(1, 101) == 41 &&
    new[] { 5, 9, 12 }.All(room => Heal(1, 115, room) == 69) && Heal(1, 116, 5) == 70, "heal");
var capped = new Dictionary<int, int> { [1] = 2, [2] = 3, [3] = 3, [4] = 2 };
var owned = new HashSet<int> { 5, 6, 7, 8 };
Check(Rewards.Draft(compiled, 42, 4, capped, owned).OrderBy(n => n).SequenceEqual(new[] { 11, 12, 13 }), "supplies");
var withUnlocks = Rewards.Draft(compiled, 42, 4, capped, owned, new HashSet<int> { 9, 10 });
Check(withUnlocks.Contains(9) && withUnlocks.Contains(10) && withUnlocks.Count(n => n >= 11) == 1, "partial supplies");
var partlyCapped = new Dictionary<int, int>(capped) { [3] = 2 };
var partlyOwned = new HashSet<int> { 5, 6, 8 };
var limited = Rewards.Draft(compiled, 17, 7, partlyCapped, partlyOwned);
Check(limited[0] == 3 && limited[1] == 7 && limited[2] >= 11, "capped, owned and locked exclusions");
var rng = new SeedStream(1);
Check(rng.Next() == 270369 && rng.Next() == 67634689 && new SeedStream(0).Next() != 0, "xorshift32 vector");
Check(Enum.GetValues<StreamId>().Select(id => SeedStream.For(1, 0, 0, 1, id).Next()).Distinct().Count() == 5, "streams");
Check(!RoomPlanner.Connected(new[] { new Placement(11, 280, 295), new Placement(12, 280, 306),
    new Placement(13, 280, 317) }), "sealed street");
Check(RoomPlanner.Connected(new[] { new Placement(11, 160, 295), new Placement(12, 280, 317) }), "bypass");
Check(Rewards.Draft(compiled, seed, 12).Length == 0, "no boss draft");
var forced = Campaign();
forced.Rooms.Rooms[9].ChunkIds = new[] { 4, 6, 8 };
forced.Rooms.Chunks.Single(c => c.Id == 6).PropIds = new[] { 12 };
forced.Rooms.Chunks.Single(c => c.Id == 8).PropIds = new[] { 13 };
var fallback = new RoomPlanner(compiler.Compile(forced)).Plan(123, 10);
Check(fallback.UsedFallback && fallback.Attempts == 8 && fallback.LastFailure == "wood cap" &&
    fallback.RoomId == 10 && fallback.ExitX == 516 && fallback.TemplateId == 12 &&
    fallback.Props.Length == 0 && fallback.HazardIds.Length == 0 && fallback.FallInterval == 0 &&
    fallback.Packets.Length == 4 && fallback.Total == 13, "open fallback");

var ordinary = new RoomPlanner(compiled).Plan(123, 10);
Check(ordinary.Packets.SelectMany(p => p).SequenceEqual(fallback.Packets.SelectMany(p => p)), "retry changed waves");
foreach (int room in new[] { 4, 6, 9 })
{
    var broken = Campaign();
    broken.Rooms.Rooms[room - 1].ChunkIds = new[] { 7, 5, 3 };
    var recovered = new RoomPlanner(compiler.Compile(broken)).Plan(123, room, tier: 2);
    Check(recovered.UsedFallback && recovered.Attempts == 8 && recovered.LastFailure == "duplicate prop" &&
        recovered.TemplateId == broken.Rooms.FallbackRoomIds[recovered.District - 1] &&
        recovered.FirstWaveDelay == 0 && recovered.FallInterval == 0 && recovered.Props.Length == 0 &&
        Clear(recovered, "forced fallback") == broken.Rooms.Rooms[room - 1].Packets.Length + 1,
        "district fallback " + room);
}
Console.WriteLine("PASS healing, drafts, route, all three open presets after 8 candidates");

var enemies = compiled.Enemies.Enemies;
Check(compiled.Revision == 2 && enemies.Select(e => e.Hp).SequenceEqual(new[] { 30, 40, 60, 1650 }) &&
    enemies.Select(e => e.Speed).SequenceEqual(new[] { 48, 67, 42, 64 }) &&
    enemies.Select(e => e.PreferRange).SequenceEqual(new[] { 260, 38, 76, 180 }), "enemy rows");
var attacks = enemies.SelectMany(e => e.Attacks).ToArray();
Check(attacks.Select(a => a.LockTicks).SequenceEqual(new[] { 66, 39, 54, 66, 84, 54, 54, 48 }) &&
    attacks.Select(a => a.Damage).SequenceEqual(new[] { 15, 20, 18, 18, 20, 22, 15, 15 }) &&
    attacks.Select(a => a.RecoveryTicks).SequenceEqual(new[] { 120, 60, 84, 72, 60, 84, 0, 96 }), "attack rows");
Check(enemies.Select(e => Progression.Recovery(compiled, 2, e.Kind, e.Attacks[0]))
    .SequenceEqual(new[] { 102, 51, 72, 72 }), "rounded recovery and boss exemption");
Check(compiled.Rewards.Cards.Select(c => c.Amount).SequenceEqual(new[] { 15, 2, 2, 8, 18, 2, 10, 8, 50, 24, 20, 1, 5 }),
    "reward amounts");

var ledger = new List<ProfileData>();
var profile = new ProfileSession(new ProfileData(), ledger.Add);
var award = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(path),
    "events-perfect-counter.json"))).AsArray().Last().Deserialize<SimEvent>(json);
var grant8 = new SimEvent { Kind = SimEventKind.ProfileAward, A = 1, B = 8, C = 2, Value = 1 };
var escape = new SimEvent { Kind = SimEventKind.ProfileAward, A = 1, B = 12, C = 4, Value = 3 };
Check(!profile.Purchase(9) && !profile.SelectWeapon(2) && profile.BeginRun(1) == 0 &&
    profile.BeginRun(0, 1) == 0 && ledger.Count == 0, "locked");
int run = profile.BeginRun();
Check(profile.Award(run, award) && !profile.Award(run, award) && profile.Lose(run, 6) &&
    !profile.Lose(run, 6) && !profile.Award(run, grant8) && !profile.Result(run, 700) &&
    ledger.Count == 2 && ledger[1].bestRoom == 6 && ledger[1].seals == 1, "loss ledger");
profile = new ProfileSession(ledger[1], ledger.Add);
Check(!profile.Award(run, grant8), "refresh abandons run");
for (int tier = 0; tier < 3; tier++)
{
    int token = profile.BeginRun(tier);
    Check(token > run && !profile.Award(run, award) && profile.Award(token, award) &&
        profile.Award(token, grant8), "district payouts");
    if (tier == 1) Check(profile.Award(token, escape), "escape first");
    Check(profile.Result(token, 765 + tier) && !profile.Result(token, 700) &&
        !profile.Award(token, escape) && profile.Read().clearedTier == tier, "result ledger");
    run = token;
}
Check(profile.Read().seals == 16 && profile.Read().best.SequenceEqual(new[] { 765, 766, 767 }) &&
    profile.Purchase(2) && profile.SelectWeapon(2) && !profile.Purchase(2) && profile.Purchase(9) &&
    profile.Purchase(10) && profile.Read().seals == 6 && profile.Settings(true, false, false) &&
    !profile.Settings(true, false, false), "profile transactions");
int saves = ledger.Count;
run = profile.BeginRun(2, 1);
Check(run > 0 && !profile.Award(run, grant8) && !profile.Result(run, 600) && profile.Lose(run, 5) &&
    ledger.Count == saves, "no repeat-mode payouts");
Check(!new ProfileData { version = 2 }.Valid() && !new ProfileData { unlocked = new[] { 9, 9 } }.Valid() &&
    !new ProfileData { weapon = 2 }.Valid() && !new ProfileData { best = null }.Valid(), "invalid profiles");
Console.WriteLine("PASS enemy, boss, tier, profiles, duplicate awards and results");

var planner = new RoomPlanner(compiled);
var repeat = new RunRewards(compiled, seed, 2, new[] { 2, 9, 10 }, 1);
Check(repeat.ShotDamage(-100, true) == 26 && repeat.ShotDamage(100.01f, true) == 16, "short range");
int life = 100;
var supplies = new HashSet<int>();
for (int cycle = 0; cycle <= 4; cycle++)
{
    for (int id = 5; id <= 12; id++)
    {
        var plan = planner.Plan(seed, id, 1, cycle, 2);
        int reserves = id == 12 ? 0 : Math.Min(3, cycle);
        Check(plan.Total == planner.Plan(seed, id, tier: 2).Total + reserves &&
            plan.Packets.Last().TakeLast(reserves).All(n => n == 1), "repeat reserves");
        if (id == 12) break;
        var choices = repeat.Offer(id, cycle);
        int card = choices.FirstOrDefault(c => c <= 10);
        if (card == 0)
        {
            Check(choices.OrderBy(n => n).SequenceEqual(new[] { 11, 12, 13 }), "exhausted fallback");
            card = 11 + id % 3;
            supplies.Add(card);
        }
        life = id == 11 ? 1 : 50;
        Check(repeat.TryEnter(id, card, ref life, cycle) && repeat.InstantReload == (card == 12) &&
            repeat.Ward == (card == 13 ? 5 : 0), "supply duration");
        if (card == 11 && id != 11) Check(life == 78, "heal before entry");
        if (id == 11) Check(life == (repeat.Stats.MaxHp * 60 + 99) / 100, "boss floor");
    }
    life = 1;
    Check(repeat.TryNextCycle(cycle, ref life) && !repeat.TryNextCycle(cycle, ref life) &&
        life == (repeat.Stats.MaxHp * 60 + 99) / 100 && !repeat.InstantReload && repeat.Ward == 0, "cycle heal");
}
Check(supplies.Count == 3 && repeat.Stats.Equals(new StatBlock(130, 16, 13, 51, 72, 141, 66, 63)) &&
    repeat.ShotDamage(100, true) == 38 && repeat.ShotDamage(101, true) == 28 &&
    repeat.EchoDamage == 8 && repeat.CounterWindow == 66 && repeat.RelicBonus(6) == 2 &&
    repeat.RelicBonus(7) == 10 && repeat.RelicBonus(8) == 8 && repeat.RelicBonus(10) == 24, "capped loadout");
Console.WriteLine("PASS short gun, four stat caps, six relics, repeat boundaries, all supplies");

var reordered = Campaign();
Array.Reverse(reordered.Rooms.Chunks);
Array.Reverse(reordered.Rewards.Cards);
foreach (var room in reordered.Rooms.Rooms) Array.Reverse(room.ChunkIds);
var other = compiler.Compile(reordered);
var replay = new RoomPlanner(other);
var rosters = new (int g, int a, int s)[] {
    (2,2,0), (3,3,0), (3,4,0), (4,5,0), (3,3,2), (3,4,2),
    (4,4,2), (4,5,3), (4,4,3), (5,5,3), (5,6,4), (0,0,0)
};
var props = new[] { "", "11", "21", "11,21", "", "11,31", "21,22", "31,32", "", "11,31", "21", "" };
var targets = new[] { 25, 35, 42, 50, 44, 50, 56, 62, 56, 63, 70, 110 };
var layouts = new HashSet<string>();
var drafts = new HashSet<string>();
var waves = new HashSet<string>();

// Drive planned actors through the live cap, scripted kills and reserves. Keep every
// wood intact (the most restrictive case), and require a route from the final kill.
int Clear(RoomPlan plan, string context)
{
    var wood = plan.Props.Where(p => RoomPlanner.Kind(p.Id) == PropKind.Wood).ToArray();
    Check(RoomPlanner.Connected(wood, RoomPlan.EntryX, plan.ExitX), context + " entry");
    int kills = 0;
    Placement last = default;
    for (int wave = 0; wave < plan.Packets.Length; wave++)
    {
        var packet = plan.Packets[wave];
        int queued = 0;
        var live = new Queue<Placement>();
        var reservations = new HashSet<int>();
        while (queued < packet.Length || live.Count > 0)
        {
            while (queued < packet.Length && live.Count < plan.LiveCap)
            {
                int slot = plan.SpawnIndices[wave][queued];
                int playerX = kills == 0 ? RoomPlan.EntryX : last.X;
                if (!plan.TrySafeSpawn(slot, playerX, reservations, out var spawn)) break;
                queued++;
                Check(reservations.Add(spawn.Id) && Math.Abs(spawn.X - playerX) >= 100, context + " marker");
                var relocated = plan.SafeSpawn(slot, spawn.X);
                Check(Math.Abs(relocated.X - spawn.X) >= 100 && Math.Abs(spawn.X - plan.ExitX) > 32 &&
                    !wood.Any(w => Math.Abs(spawn.X - w.X) <= 22 && Math.Abs(spawn.Y - w.Y) <= 6), context + " spawn");
                live.Enqueue(spawn);
            }
            Check(live.Count > 0, context + " no available spawn");
            last = live.Dequeue();
            reservations.Remove(last.Id);
            kills++;
            Check((kills == plan.Total) == (live.Count == 0 && queued == packet.Length &&
                wave + 1 == plan.Packets.Length), context + " premature clear");
        }
    }
    Check(kills == plan.Total && RoomPlanner.Connected(wood, last.X, plan.ExitX, last.Y), context + " post-kill exit");
    return kills;
}

for (int tier = 0; tier <= 2; tier++)
{
    int kills = 0;
    waves.Clear();
    for (uint n = 0; n < 1000; n++)
    {
        var rewards = new RunRewards(compiled, n);
        var same = new RunRewards(other, n);
        for (int id = 1; id <= 12; id++)
        {
            string context = $"tier={tier}, seed={n}, room={id}";
            var a = planner.Plan(n, id, tier: tier);
            var b = replay.Plan(n, id, tier: tier);
            Check(!a.UsedFallback && a.Attempts == 1 && JsonSerializer.Serialize(a, json) ==
                JsonSerializer.Serialize(b, json), context + " plan or fallback");
            var roster = a.Packets.SelectMany(p => p).ToArray();
            int extra = tier > 0 && id >= 3 && id < 12 ? 1 : 0;
            var expected = rosters[id - 1];
            Check(roster.Count(v => v == 1) == expected.g && roster.Count(v => v == 2) == expected.a + extra &&
                roster.Count(v => v == 3) == expected.s && roster.Count(v => v == 4) == (id == 12 ? 1 : 0) &&
                roster.All(v => v >= 1 && v <= 4) && (extra == 0 || a.Packets.Last().Last() == 2) &&
                a.Packets.All(p => p.Length >= 1 && p.Length <= 4 + extra), context + " roster");
            Check(compiled.Rooms.Rooms[id - 1].ActiveTargetSeconds == targets[id - 1] &&
                a.TemplateId == id && a.District == (id - 1) / 4 + 1 && a.LiveCap == (id <= 4 ? 3 : 4) &&
                a.ExitX == (id >= 9 ? 516 : 587) && string.Join(",", a.Props.Select(p => p.Id)) == props[id - 1] &&
                a.Props.All(p => p.X - 64 > 55 && p.X + 64 < 470) &&
                a.Spawns.All(p => p.X > 105 && p.X < 470), context + " layout");
            Check(a.FirstWaveDrop == (id == 2 || id == 8 ? PropKind.Medicine :
                id == 5 || id == 10 ? PropKind.Ammo : (PropKind?)null), context + " drop");
            bool falls = id >= 9 && id <= 11;
            Check(a.FallInterval == (falls ? tier == 2 ? 420 : 480 : 0) && a.HazardIds.Length == (falls ? 1 : 0) &&
                a.FirstWaveDelay == (id == 9 ? 444 : 0), context + " fall");
            var opener = a.Spawns[a.SpawnIndices[0][0]];
            if (id == 1) Check(opener.X == 315 && opener.Y == 306 && a.MarkerDuration(0) == 0 &&
                a.MarkerDuration(1) == 45 && JsonNode.DeepEquals(JsonSerializer.SerializeToNode(a.Packets),
                    golden["Packets"]), context + " opener");
            if (id == 2) Check(a.Props.Single().Y == 295, context + " low wood");
            if (id == 4) Check(a.Spawns[a.SpawnIndices.Last()[0]].X < 200 &&
                a.Spawns[a.SpawnIndices.Last()[1]].X > 400, context + " pincer");
            if (id == 5) Check(a.Packets.First().SequenceEqual(new[] { 3 }), context + " shield");
            if (id == 7) Check(a.ActivationWave(21) == 0 && a.ActivationWave(22) == 1, context + " stagger");
            if (id == 8) Check(a.Packets.Last().Take(2).SequenceEqual(new[] { 3, 3 }), context + " pair");
            if (id == 11) Check(a.Packets[0].SequenceEqual(new[] { 3, 1, 3 }), context + " escort");
            kills += Clear(a, context);
            if (id == 12)
            {
                Check(opener.X == 465 && opener.Y == 306 && rewards.Offer(id).Length == 0, context + " boss");
                continue;
            }
            var cards = rewards.Offer(id);
            var legal = compiled.Rewards.Cards.Where(c => c.Id <= 8 &&
                rewards.RelicBonus(c.Id) == 0 && rewards.Rank(c.Id) < c.RankCap).Select(c => c.Id).ToArray();
            Check(cards.SequenceEqual(same.Offer(id)) && cards.Distinct().Count() == 3 &&
                cards.All(c => legal.Contains(c) || (c >= 11 && c <= 13)) &&
                cards.Count(c => c >= 11) == Math.Max(0, 3 - legal.Length) &&
                (!legal.Any(c => c <= 4) || cards.Any(c => c <= 4)) &&
                (!legal.Any(c => c > 4) || cards.Any(c => c > 4 && c <= 8)), context + " illegal draft");
            if (id == 1) Check(cards.SequenceEqual(new[] { 2, 5, 4 }), context + " opener draft");
            if (id == 3)
            {
                layouts.Add(string.Join(",", a.ChunkIds));
                drafts.Add(string.Join(",", cards));
                waves.Add(string.Join(",", roster));
            }
            int pick = cards[(n + id) % 3], hp = 0, otherHp = 1;
            Check(!rewards.TryEnter(id, pick, ref hp) && !rewards.TryEnter(id, 99, ref otherHp), context + " invalid pick");
            hp = 1;
            Check(rewards.TryEnter(id, pick, ref hp) && same.TryEnter(id, pick, ref otherHp) &&
                !rewards.TryEnter(id, pick, ref hp) && hp == otherHp, context + " duplicate transition");
        }
    }
    Check(waves.Count == 2, $"tier={tier} expected 2 wave orders, got {waves.Count}");
    Console.WriteLine($"PASS tier={tier}: 1000 seeds x 12 authored rooms, {kills} scripted kills, 12000 post-kill paths, 0 fallbacks");
}
Check(layouts.Count == 4 && drafts.Count > 10, $"seed diversity: layouts={layouts.Count}, drafts={drafts.Count}");
Check(JsonSerializer.Serialize(compiled, json) == baseline, "mutated compiled rules");
Console.WriteLine($"PASS replay with reversed candidates, room 3 layouts={layouts.Count}, waves={waves.Count}, drafts={drafts.Count}");
