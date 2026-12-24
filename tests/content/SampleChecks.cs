using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Westward.Content;
using Westward.Contracts;

static class SampleChecks
{
    static void Check(bool valid, string why)
    {
        if (!valid) throw new Exception(why);
    }

    internal static void Run(string path)
    {
        var fixture = JsonNode.Parse(File.ReadAllText(path));
        var source = CampaignRules.CreateRound2();
        var compiler = new RulesCompiler();
        var compiled = compiler.Compile(source);
        Check(compiled.Revision == (int)fixture["revision"] && compiled.Round2.Rooms.Length == 12, "revision");
        var planner = new Round2Planner(compiled, 20261222);
        foreach (int id in new[] { 1, 6 }.Concat(Enumerable.Range(1, 12).Except(new[] { 1, 6 })))
        {
            var expected = fixture["rooms"][id - 1];
            var sample = compiled.Round2.Rooms.Single(room => room.RoomId == id);
            var l = Round2Maps.Wing(false);
            var r = Round2Maps.Wing(true);
            var rescue = Round2Maps.Join(sample, l, Round2Maps.Rescue(sample), r);
            var o = sample.Objective;
            var roster = CampaignRules.Reinforcements(id);
            Check((int)expected["id"] == id && (int)expected["district"] == compiled.Rooms.Rooms[id - 1].District &&
                (string)expected["goal"] == o.Kind.ToString() && (int)expected["count"] == o.Required &&
                (int)expected["seconds"] * 60 == o.DurationTicks && rescue.Objective.Equals(o) &&
                rescue.Targets.SequenceEqual(sample.Targets), $"room {id} objective");
            Check((string)expected["opening"] == (roster.Length == 0 ? null : roster[0].ToString()) &&
                roster.All(k => CampaignRules.ThreatCost(k) <= sample.Director.BudgetCap) &&
                (sample.Director.Duel == (roster.Length == 0)), $"room {id} roster");
            Check(RouteProof.Replay(sample) == (int)expected["ticks"] &&
                RouteProof.Replay(rescue) == (int)expected["rescue"], $"room {id} evidence");
            var b = new RoomBlueprint(sample);
            var jump = b.Edges.FirstOrDefault(e => e.Travel == TravelKind.Jump);
            foreach (var enemy in compiled.Round2.Enemies)
            {
                Check(RouteProof.TryTraverse(b, b.Edges[0], enemy, out var steps) && steps.Sum(s => s.Ticks) > 0,
                    $"room {id} enemy {enemy.EnemyId} entry");
                if (id == 8)
                {
                    var street = b.Edges.Single(e => e.FromAnchor == 10 && e.ToAnchor == 30);
                    Check(street.Travel == TravelKind.Walk && RouteProof.TryTraverse(b, street, enemy, out var ground)
                        && ground.All(s => !s.Input.JumpPressed), $"missing ground interception for {enemy.Actor} (enemy {enemy.EnemyId})");
                }
                if (jump.Id != 0 && !enemy.CanJump)
                    Check(!RouteProof.TryTraverse(b, jump, enemy, out _), "non-jumper accepted jump");
            }
#if M2_INTEGRATION
            DynamicChecks.Detour(b);
            DynamicChecks.Replay(b);
            DynamicChecks.Replay(new RoomBlueprint(rescue));
#endif
            var before = Rewards.Draft(compiled, 123, id);
            var retry = planner.Plan(123, id, _ => "bad seam");
            Check(retry.UsedFallback && before.SequenceEqual(Rewards.Draft(compiled, 123, id)), "retry changed cards");
            if (id != 1 && id != 6) continue;
            var m = Round2Maps.Middle(id);
            m.Surfaces[0].Bounds.X1 = (id == 1 ? 140 : 155) * 256;
            m.Surfaces[1].Bounds.X0 = 240 * 256;
            try { Round2Maps.Join(sample, l, m, r); }
            catch (ArgumentException e) when (e.Message.Contains("Edges")) { continue; }
            throw new Exception("accepted impossible gap");
        }
        Check(CampaignRules.ProgressSupply(2) == PropKind.Medicine && CampaignRules.ProgressSupply(8) == PropKind.Medicine &&
            CampaignRules.ProgressSupply(5) == PropKind.Ammo && CampaignRules.ProgressSupply(10) == PropKind.Ammo &&
            Enumerable.Range(1, 12).Count(i => CampaignRules.ProgressSupply(i).HasValue) == 4, "progress supply");
        Check(new Round2Planner(compiled, 1, 2).Open(9).Mechanisms.Single(m =>
            m.Kind == MechanismKind.FallingFire).PeriodTicks == 420 &&
            new Round2Planner(compiled, 1, 1).Open(3).Director.RefillTicks == 165, "tier");
        var json = new JsonSerializerOptions { IncludeFields = true };
        var baseline = JsonSerializer.Serialize(compiled, json);
        // Mutate every nested source array, including the chunks and recorded intent.
        foreach (var row in source.Round2.Rooms.Cast<object>().Concat(source.Round2.Chunks))
            foreach (var field in row.GetType().GetFields())
                if (field.GetValue(row) is Array array) Array.Clear(array);
        source.Round2.Enemies[0].Motion.Gravity = source.Round2.Attacks[0].OwnerEnemyId = 0;
        source.Enemies.Enemies[4].Attacks[0].Id = 0;
        Check(JsonSerializer.Serialize(compiled, json) == baseline, "compiled arrays alias the source");
        Console.WriteLine("PASS M2 12 room fixture, two impossible gaps, navigation, tier, supplies, detached snapshot");
        InvalidChecks.Run(compiled);
        ReachabilityChecks.Sweep(compiled);
        Check(JsonSerializer.Serialize(compiled, json) == baseline, "planner changed compiled rules");
    }
}
