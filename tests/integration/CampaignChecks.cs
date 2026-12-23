using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;

static class CampaignChecks
{
    // Only public controls, including a real walk to every exit.
    static InputFrame Pilot(CombatSim sim)
    {
        var f = sim.Frame;
        var p = f.Actors[0];
        if (f.Phase == RunPhase.ExitReady)
        {
            int dy = -1;
            for (int i = 0; i < f.PropCount; i++)
                if (f.Props[i].Kind == PropKind.Wood && f.Props[i].Y < 306) dy = 1;
            return new InputFrame { Use = f.Exit.CanUse, X = Math.Sign(f.Exit.X - p.X), Y = dy };
        }
        if (f.Phase == RunPhase.Draft)
        {
            foreach (int id in new[] { 2, 3, 1, 8, 6, 4, 5, 11 })
                for (byte i = 0; i < 3; i++)
                    if (sim.Cards[i] == id) return new InputFrame { Pick = (byte)(i + 1) };
            return new InputFrame { Pick = 1 };
        }
        var input = new InputFrame { Fire = f.ActorCount > 1 };
        for (int i = 0; i < f.AttackCount; i++)
        {
            var a = f.Attacks[i];
            if (a.Stage != 0 || p.X < a.Bounds.X0 || p.X > a.Bounds.X1) continue;
            if (a.Kind == AttackKind.BossGun || a.Kind == AttackKind.GunLine)
            {
                if (a.TicksToResolve <= 10 && p.Y >= a.Bounds.Y0 && p.Y < a.Bounds.Y1)
                    input.Y = a.Bounds.Y0 <= 298 ? 1 : -1;
            }
            else if (a.TicksToResolve == 1 && sim.CooldownTicks == 0)
            {
                input.X = -1;
                input.Roll = true;
            }
        }
        return input;
    }

    public static void Run(HashSet<string> art, HashSet<string> cues)
    {
        const int seed = 20261222;
        var rules = new RulesCompiler().Compile(CampaignRules.Create());
        var planner = new RoomPlanner(rules);
        var profile = new ProfileSession(new ProfileData());
        var session = new SliceSession(seed, rules, profile);
        var slots = session.Hud.Slots;
        var audio = new CueRouter((name, gain) => Check(cues.Contains(name), name), cues.Contains);
        bool Known(string name) => name == "-" || art.Contains(name);
        var painter = new PixelPainter((name, x, y, w, h, flip, tint, angle) => Check(Known(name), name), Known);
        void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception($"campaign {reason}, room={slots[H.Room]} tick={session.Sim?.Frame.Tick} hp={slots[H.Hp]}");
        }
        void Menu(InputFrame input = default)
        {
            session.Display(input, false, 0);
            session.Sim?.ClearEvents();
        }
        for (int tier = 0; tier <= 2; tier++)
        {
            if (tier > 0)
            {
                Menu();
                Menu(new InputFrame { Pick = 2 });
                Check(session.Loadout, "result to loadout");
                Menu(new InputFrame { Pause = true });
                Menu();
                Check(slots[H.Tier] == tier, "difficulty");
            }
            Menu(new InputFrame { Use = true });
            var sim = session.Sim;
            Check(sim.Revision == 2 && sim.Tier == tier && sim.Seed == seed + tier, "new run");
            audio.BeginRun();
            painter.BeginRun();
            int room = 0, clears = 0, picks = 0, heals = 0, kills = 0, phases = 0;
            for (int step = 0; step < 120000 && sim.Frame.Phase != RunPhase.Won; step++)
            {
                var f = sim.Frame;
                Check(f.Phase != RunPhase.Lost, "lost");
                if (room != f.Room)
                {
                    Check(++room == f.Room, "room order");
                    Menu(); // Release the overlay before holding fire.
                    var plan = planner.Plan((uint)sim.Seed, room, tier: tier);
                    Check(plan.Total == f.RemainingEnemies && f.Exit.X == plan.ExitX, "plan");
                    var reserved = new HashSet<int>();
                    if (room != 1 && room != 9 && room != 12)
                        foreach (int slot in plan.SpawnIndices[0])
                        {
                            if (reserved.Count == plan.LiveCap ||
                                !plan.TrySafeSpawn(slot, RoomPlan.EntryX, reserved, out var point)) break;
                            var marker = sim.Markers[reserved.Count];
                            Check(marker.X == point.X && marker.Y == point.Y && marker.At == f.Tick + 45 &&
                                marker.EnemyId == plan.Packets[0][reserved.Count], "marker");
                            reserved.Add(point.Id);
                        }
                    Check(sim.Markers.Count == reserved.Count, "opener");
                    if (room == 12) Check(f.BossHp == 1650 && f.Actors[1].X == 465, "boss");
                    kills += plan.Total;
                }
                if (room == 9 && sim.RoomTicks < 444)
                    Check(f.ActorCount == 1 && sim.Markers.Count == 0, "early spawn");
                session.Display(Pilot(sim), false, 1d / 60);
                foreach (var e in sim.Events)
                {
                    if (e.Kind == SimEventKind.BossPhase) phases++;
                    if (e.Kind == SimEventKind.RoomCleared) clears++;
                    if (e.Kind == SimEventKind.RewardTaken) picks++;
                    if (e.Kind == SimEventKind.HealApplied && e.C == 0) heals++;
                }
                audio.Flush(f, sim.Events, false);
                painter.Paint(f, sim.Events);
                sim.ClearEvents();
            }
            Check(sim.Frame.Phase == RunPhase.Won && clears == 12 && picks == 11 && heals == 11 &&
                phases == 1 && kills == (tier == 0 ? 105 : 114) && kills == sim.Frame.Kills, "completion");
            Menu();
            var saved = profile.Read();
            Check(saved.awardMask == 15 && saved.best[tier] == sim.Frame.Tick && saved.seals == 5 * (tier + 1) &&
                slots[H.Seals] == saved.seals && JsonNode.Parse(session.Hud.MetaJson)["result"]["seals"].GetValue<int>() == 5,
                "settlement");
            Console.WriteLine($"PASS M2/M1/M5 tier={tier} seed={sim.Seed} rooms={room} kills={kills} picks={picks} ticks={sim.Frame.Tick} seals={sim.Seals}");
        }
        Menu(new InputFrame { Pick = 2 });
        Menu();
        for (byte i = 1; i <= 3; i++) Menu(new InputFrame { Pick = i });
        Check(profile.Read().weapon == 2 && slots[H.Seals] == 5, "purchases");
        Menu(new InputFrame { Use = true });
        Check(session.Sim.Frame.Tick == 0 && JsonNode.Parse(session.Hud.MetaJson)["result"] == null, "retry");
        Menu();
        session.Display(new InputFrame { Fire = true }, false, 1d / 60);
        Check(session.Sim.Events.Any(e => e.Kind == SimEventKind.ShotHit && e.B == 2 && e.Value == 8), "short gun");
    }
}
