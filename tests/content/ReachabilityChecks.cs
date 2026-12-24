using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Westward.Content;
using Westward.Contracts;

static class ReachabilityChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static RoomLayout Copy(RoomBlueprint b) => new RoomLayout {
        RoomId = b.RoomId, MapId = b.MapId, Entry = b.Entry, Door = b.Door, Objective = b.Objective,
        Director = b.Director, Anchors = b.Anchors.ToArray(), Surfaces = b.Surfaces.ToArray(),
        Mechanisms = b.Mechanisms.ToArray(), Links = b.Links.ToArray(), Spawns = b.Spawns.ToArray(),
        Targets = b.Targets.ToArray(), Edges = b.Edges.ToArray(), SafeRoute = b.SafeRoute.ToArray()
    };

    internal static void Sweep(CompiledRules rules)
    {
        var reversed = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        Array.Reverse(reversed.Round2.Rooms);
        Array.Reverse(reversed.Round2.Chunks);
        var maps = new Dictionary<RoomBlueprint, RoomLayout>();
        var report = new List<string>();
        var evidence = new List<Round2Plan>();
        for (int tier = 0; tier < 3; tier++)
        {
            var planner = new Round2Planner(rules, 20261222, tier);
            var again = new Round2Planner(reversed, 20261222, tier);
            int attempts = 0, rescues = 0, ticks = 0;
            for (int id = 1; id <= 12; id++)
            {
                var distinct = new HashSet<int>();
                int min = int.MaxValue, max = 0;
                for (uint seed = 1; seed <= 1000; seed++)
                {
                    var plan = planner.Plan(seed, id);
                    var other = again.Plan(seed, id);
                    var b = plan.Room;
                    attempts += plan.Attempts;
                    if (plan.UsedFallback) rescues++;
                    if (plan.ShiftPixels != other.ShiftPixels || b.RoomId != id ||
                        plan.Attempts != other.Attempts || plan.UsedFallback != other.UsedFallback)
                        throw new Exception($"v3 tier={tier} seed={seed} room={id} reordered");
                    distinct.Add(plan.ShiftPixels);
                    if (!maps.TryGetValue(b, out var r))
                    {
                        maps.Add(b, r = Copy(b));
                        evidence.Add(plan);
                        Check(b.SafeRoute.SequenceEqual(other.Room.SafeRoute) &&
                            b.Surfaces.SequenceEqual(other.Room.Surfaces), "candidate order changed route");
                        Round2Validation.Room(r);
#if M2_INTEGRATION
                        DynamicChecks.Replay(b);
                        DynamicChecks.Replay(b, true);
                        DynamicChecks.Detour(b);
#endif
                    }
                    // Every visit replays the precise published input, including hold time.
                    int elapsed;
                    try { elapsed = RouteProof.Replay(r); }
                    catch (ArgumentException e)
                    {
                        throw new Exception($"v3 tier={tier} seed={seed} room={id} shift={plan.ShiftPixels}", e);
                    }
                    ticks += elapsed;
                    min = Math.Min(min, elapsed);
                    max = Math.Max(max, elapsed);
                }
                Check(distinct.Count == (id == 1 || id == 12 ? 1 : 8), $"room {id} variant count {distinct.Count}");
                var open = planner.Open(id);
                Check(open.SafeRoute.SequenceEqual(planner.Plan(20261222, id).Room.SafeRoute), "source");
                var rescue = planner.Plan(1, id, _ => "injected lost edge at bridge release");
                Check(rescue.UsedFallback && rescue.Attempts == 8 && rescue.LastFailure.Contains("attempt=8") &&
                    rescue.Room.RoomId == id && rescue.Room.MapId == 900 + id &&
                    rescue.Room.Objective.Equals(open.Objective) && rescue.Room.Director.Equals(open.Director) &&
                    rescue.Room.Targets.SequenceEqual(open.Targets) && rescue.Room.Mechanisms.Count == 0,
                    $"rescue {id}");
                evidence.Add(rescue);
                int rt = RouteProof.Replay(Copy(rescue.Room));
                report.Add($"tier={tier} room={id} variants={distinct.Count} ticks={min}..{max} rescue={rt}");
            }
            Console.WriteLine($"PASS M2 tier={tier} seeds=1..1000 rooms=12000 attempts={attempts} fallback={rescues} ticks={ticks}");
            Check(rescues == 0 && attempts == 12000, "unexpected retries");
        }
        Console.WriteLine($"PASS M2 variants across tiers={maps.Count}, 36 forced rescues after eight rejections");
        foreach (var line in report.Take(12)) Console.WriteLine(line);
        var root = Environment.GetEnvironmentVariable("BUILD_SCRATCH_ROOT");
        if (!string.IsNullOrEmpty(root))
        {
            var options = new JsonSerializerOptions { IncludeFields = true };
            File.WriteAllLines(Path.Combine(root, "m2-sweep.txt"), report);
            File.WriteAllText(Path.Combine(root, "m2-evidence.json"), JsonSerializer.Serialize(new {
                Revision = rules.Revision, FirstSeed = 1, LastSeed = 1000, Plans = evidence
            }, options));
        }
    }
}
