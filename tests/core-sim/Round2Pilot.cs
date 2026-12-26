using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

// Shared by the core, presentation and production session regression drivers.
static partial class Round2Checks
{
    const int P = WorldUnits.Pixel;

    static void Check(bool pass, string note)
    {
        if (!pass) throw new InvalidOperationException("V3 " + note);
    }

    static string Where(CombatSim s)
    {
        var f = s.Frame;
        var b = f.World.Bodies[0];
        return $"seed={s.Seed} tier={s.Tier} room={f.Room} t={f.Tick}/{s.RoomTicks} {f.Phase} " +
            $"hp={f.Actors[0].Hp} foot=({b.Foot.X/(float)P},{b.Foot.Z/(float)P},{b.Foot.Y/(float)P}) " +
            $"floor={b.SupportId} done={f.World.Objective.Done} flags={f.World.Objective.Flags} boss={f.BossHp}";
    }

    static TickInput Point(BodyView target) => new TickInput { FireHeld = true, Point = true,
        AimX = target.Foot.X / (float)P, AimY = 306 + (target.Foot.Z - target.Foot.Y - target.Height / 2) / (float)P };

    static byte Choose(CombatSim sim)
    {
        foreach (int id in new[] { 2, 3, 1, 8, 5, 6, 7, 9, 10, 11, 12, 13 })
            for (int i = 0; i < 3; i++)
                if (sim.Cards[i] == id) return (byte)(i + 1);
        throw new Exception("No legal draft");
    }

    static readonly TickInput Tap = new TickInput { UsePressed = true, UseReleased = true };

    // No state injection. M2 certifies geometry, so expand its one-tick actions
    // into real release edges, repeated shots, key combat and the full duel.
    internal static IEnumerable<TickInput> Pilot(CombatSim s,
        Func<RoomBlueprint, IReadOnlyList<RouteStep>> route = null, bool restored = false)
    {
        for (int room = 1; room <= 12; room++)
        {
            var f = s.Frame;
            var w = f.World;
            Check(f.Room == room && f.Phase == RunPhase.Combat && w.RoomInstance == room + (restored ? 1 : 0) &&
                s.Ammo == s.MagazineCapacity && w.SpawnCount == 0, "entry " + Where(s));
            if (w.Objective.Kind == ObjectiveKind.Key)
            {
                for (int n = 0; n < 400 && (w.Objective.Flags & ObjectiveFlags.KeyDropped) == 0; n++)
                {
                    var key = w.Objective.Critical;
                    if (key.Id == 0) { yield return default; continue; }
                    yield return Point(w.Bodies.Take(w.BodyCount).Single(b => b.Entity.Id == key.Id &&
                        b.Entity.Kind == EntityKind.Actor));
                }
                Check((w.Objective.Flags & ObjectiveFlags.KeyDropped) != 0 && w.Objective.Done == 0,
                    "key must drop before pickup " + Where(s));
            }
            foreach (var leg in route?.Invoke(s.Blueprint) ?? s.Blueprint.SafeRoute)
            for (int n = 0; n < leg.Ticks; n++)
            {
                var action = leg.Input;
                if (action.UsePressed)
                {
                    if (f.Exit.CanUse || room == 12) continue;
                    action.UseReleased = true;
                }
                if (action.FireHeld && action.UseHeld)
                {
                    int done = w.Objective.Done;
                    for (int t = 0; t < 300 && w.Objective.Done == done; t++) yield return action;
                    Check(w.Objective.Done > done, "destroy " + Where(s));
                }
                else
                {
                    if (w.Objective.Kind == ObjectiveKind.Hold && f.Phase == RunPhase.Combat)
                    {
                        action.FireHeld = true;
                        if (f.ActorCount > 1) action.AimX = f.Actors[1].X < f.Actors[0].X ? -1 : 1;
                    }
                    yield return action;
                }
            }
            if (room == 12)
            {
                for (int t = 0; t < 12000 && f.Phase == RunPhase.Combat; t++)
                {
                    var intent = new TickInput { FireHeld = true, AimX = -1 };
                    for (int i = 0; i < w.ThreatCount; i++)
                    {
                        var a = w.Threats[i];
                        if (a.StartTick - f.Tick <= 0 || a.StartTick - f.Tick >
                            (a.Shape == ShapeKind.FallingColumn ? 18 : 8)) continue;
                        intent.Y = a.Bounds.Z0 + a.Bounds.Z1 < 0 ? 1 : -1;
                    }
                    yield return intent;
                }
                for (int t = 0; t < 40 && !f.Exit.CanUse; t++)
                    yield return new TickInput { Y = w.Bodies[0].Foot.Z > -4 * P ? -1 : 1 };
            }
            Check(f.Exit.CanUse && f.Phase == RunPhase.ExitReady && w.ThreatCount == 0 &&
                w.SpawnCount == 0 && w.ProjectileCount == 0 && w.Objective.Done == w.Objective.Required,
                "door " + Where(s));
            Check(s.Seals == (room < 4 ? 0 : room < 8 ? 1 : 2), "seal timing " + Where(s));
            yield return Tap;
            if (room == 12) yield break;
            Check(f.Phase == RunPhase.Draft && s.Cards.Distinct().Count() == 3, "draft " + Where(s));
            yield return new TickInput { Pick = Choose(s) };
        }
    }
}
