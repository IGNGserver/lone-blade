using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    public sealed partial class PixelPainter
    {
        struct Pulse
        {
            public SimEvent Event;
            public WorldPoint At, From;
            public ActorView Actor;
            public MechanismKind Mechanism;
            public bool Linked, Impact;
            public int Until;
        }

        readonly List<Pulse> pulses = new List<Pulse>(32);
        readonly List<Figure> recent = new List<Figure>(16);

        partial void ResetWorld()
        {
            pulses.Clear();
            recent.Clear();
            fallingLocks.Clear();
            ClearEffects();
            counter = false;
            visit = 0;
        }

        // Copy values, never borrowed frame arrays. Removed targets can still
        // supply a death pose on a multi-step display frame.
        bool Find(EntityKind kind, int id, out Figure item)
        {
            foreach (var figure in figures)
                if (figure.Entity.Id == id && figure.Entity.Kind == kind) { item = figure; return true; }
            foreach (var figure in recent)
                if (figure.Entity.Id == id && figure.Entity.Kind == kind) { item = figure; return true; }
            item = default;
            return false;
        }

        void Chain(ref Pulse effect)
        {
            if (Map == null || effect.Event.B != (int)MechanismPhase.Warning) return;
            for (int i = 0; i < Map.Links.Count; i++)
            {
                var link = Map.Links[i];
                if (link.Sensor != SensorKind.Chain || link.TargetId != effect.Event.A) continue;
                foreach (var p in pulses)
                {
                    if (p.Event.Kind != Round2Events.MechanismChanged || p.Event.A != link.SensorId ||
                        p.Event.B != (int)MechanismPhase.Active ||
                        effect.Event.Tick - p.Event.Tick != Math.Max(1, link.DelayTicks)) continue;
                    effect.From = p.At;
                    effect.Linked = true;
                    return;
                }
            }
        }

        void Consume(Frame f, IReadOnlyList<SimEvent> events)
        {
            for (int i = pulses.Count - 1; i >= 0; i--)
                if (pulses[i].Until <= f.Tick) pulses.RemoveAt(i);

            if (events != null)
                for (int i = 0; i < events.Count; i++)
                {
                    var e = events[i];
                    if (e.Seq <= lastSeq) continue;
                    lastSeq = e.Seq;
                    if (e.RoomInstance != visit) continue;
                    var effect = new Pulse { Event = e, Until = e.Tick + 8 };
                    var aim = f.World.Aim;
                    switch (e.Kind)
                    {
                        case SimEventKind.BossPhase:
                            if (!Find(EntityKind.Actor, e.A, out var leader)) continue;
                            effect.At = leader.Foot;
                            effect.Until = e.Tick + Math.Max(1, e.Value);
                            break;
                        case SimEventKind.Shot:
                            shooter = e.A;
                            shotTick = e.Tick;
                            // The frame only owns this tick's ray. Never flash
                            // a later aim point for an earlier shot in the batch.
                            if (e.Tick != f.Tick || aim.Mode == AimMode.None ||
                                !Find(EntityKind.Actor, e.A, out var player)) continue;
                            effect.From = player.Foot;
                            effect.From.Y += 26 * Unit;
                            effect.At = aim.Impact;
                            effect.Impact = Here(aim.BlockedBy) || Here(aim.Target);
                            effect.Until = e.Tick + 4;
                            break;
                        case SimEventKind.CounterHit:
                            counter = true;
                            impact.Id = e.B;
                            impactTick = e.Tick;
                            continue;
                        case SimEventKind.EnemyDied:
                            if (!Find(EntityKind.Actor, e.A, out var dead)) continue;
                            effect.Actor = dead.Actor;
                            effect.At = dead.Foot;
                            effect.Until = e.Tick + 16;
                            break;
                        case Round2Events.Landed:
                        case Round2Events.DefenseSpent:
                        case SimEventKind.PerfectDodge:
                            if (e.Kind == SimEventKind.PerfectDodge)
                            {
                                foreach (var item in figures)
                                    if (item.Actor.Kind == ActorKind.Player) effect.At = item.Foot;
                                effect.Until = e.Tick + 3;
                            }
                            else
                            {
                                if (!Find(EntityKind.Actor, e.A, out var actor)) continue;
                                effect.At = actor.Foot;
                            }
                            break;
                        case Round2Events.MechanismChanged:
                            var device = Mechanism(f.World, e.A);
                            if (device.Entity.Id == 0) continue;
                            effect.At = device.Position;
                            effect.Mechanism = device.Kind;
                            effect.Until = e.Tick + 12;
                            Chain(ref effect);
                            break;
                        case Round2Events.ObjectiveAdvanced:
                            if (!Find(e.TargetKind, e.B, out var marker)) continue;
                            effect.At = marker.Foot;
                            effect.Until = e.Tick + 12;
                            break;
                        case Round2Events.ObjectiveDone:
                            effect.Until = e.Tick + 14;
                            break;
                        default: continue;
                    }
                    if (effect.Until > f.Tick) pulses.Add(effect);
                }
            recent.Clear();
            recent.AddRange(figures);
        }

        void Pulses(Frame f)
        {
            foreach (var effect in pulses)
            {
                var e = effect.Event;
                int age = f.Tick - e.Tick;
                var p = Screen(effect.At);
                float x = p.X, y = p.FootY;
                switch (e.Kind)
                {
                    case SimEventKind.Shot:
                        var muzzle = Screen(effect.From);
                        uint tint = (e.Flags & 1) != 0 ? Gold : Ivory;
                        Line(muzzle.X, muzzle.FootY, x, y, ReducedFlash ? 0xf1dfbc80 : tint);
                        if (!ReducedFlash && effect.Impact)
                            draw("hit_spark_0", x, y, 18, 19, false, tint);
                        break;
                    case SimEventKind.EnemyDied:
                        var a = effect.Actor;
                        bool boss = a.Kind == ActorKind.Boss;
                        float h = boss ? 78 : 56;
                        draw(PoseKey(a.Kind, ActorPose.Fall, age), x, y - h / 2,
                            boss ? 96 : 61, h, a.Facing < 0, 0xffffff00 | (uint)(16 - age) * 10);
                        break;
                    case SimEventKind.BossPhase:
                        x = BossBar(x);
                        float rest = Fraction((effect.Until - f.Tick) / (float)Math.Max(1, e.Value));
                        draw("-", x, y - 99, 76, 5, false, Ink);
                        draw("-", x, y - 99, Math.Max(1, Snap(74 * rest)), 3, false, Red);
                        break;
                    case Round2Events.Landed:
                        for (int s = -1; s <= 1; s += 2)
                            draw("-", x + s * (8 + age), y - age / 2, 5, 2, false, 0xcbbca3cc);
                        break;
                    case Round2Events.DefenseSpent:
                    case SimEventKind.PerfectDodge:
                    case Round2Events.ObjectiveAdvanced:
                        for (int s = -1; s <= 1; s += 2)
                            draw("-", x + s * (12 + age), y - 25 - age, 4, 4, false,
                                e.Kind == SimEventKind.PerfectDodge ? Gold : Jade, 45);
                        break;
                    case Round2Events.ObjectiveDone:
                        if (f.Exit.State == ExitState.Ready)
                            for (int s = -1; s <= 1; s += 2)
                                draw("-", Snap(f.Exit.X) + s * (12 + age), Snap(f.Exit.Y) - 48 - age,
                                    3, 8, false, Jade, s * 30);
                        break;
                    case Round2Events.MechanismChanged:
                        if (effect.Linked)
                        {
                            var q = Screen(effect.From);
                            Line(q.X, q.FootY - 21, x, y - 21, 0xf9a042be, 2);
                            float progress = age / 12f;
                            draw("-", Snap(q.X + (x - q.X) * progress), Snap(q.FootY + (y - q.FootY) * progress) - 21,
                                4, 4, false, Ivory, 45);
                        }
                        if (effect.Mechanism == MechanismKind.Barrel && e.B == (int)MechanismPhase.Active)
                        {
                            draw("debris_0", x, y - 14, 46, 35);
                            draw(Flames[f.Tick / 6 % 4], x, y - 17, 26, 34);
                        }
                        else if (e.B == (int)MechanismPhase.Warning || e.B == (int)MechanismPhase.Held)
                            for (int s = -1; s <= 1; s += 2)
                                draw("-", x + s * (6 + age), y - 15 - age, 2, 6, false, Ivory, s * 24);
                        break;
                }
            }
        }

        void Reticle(WorldFrame w)
        {
            var action = w.Interaction;
            if (Here(action.Target) && action.Kind != InteractionKind.None)
            {
                var at = Screen(action.Position);
                for (int s = -1; s <= 1; s += 2)
                {
                    draw("-", at.X + s * 15, at.FootY - 9, 2, 11, false, Jade);
                    draw("-", at.X + s * 13, at.FootY - 14, 6, 2, false, Jade);
                }
            }
            var aim = w.Aim;
            if (aim.Mode == AimMode.None) return;
            var point = Screen(aim.Impact);
            float x = point.X, y = point.FootY;
            if (Here(aim.BlockedBy))
            {
                draw("-", x, y, 10, 2, false, Ivory, 45);
                draw("-", x, y, 10, 2, false, Ivory, -45);
                return;
            }
            if (!Here(aim.Target)) return;
            bool precise = aim.Aligned || aim.Mode == AimMode.Counter;
            uint tint = aim.Mode == AimMode.Counter ? Gold : precise ? Ivory : 0xd8f4f3cd;
            for (int s = -1; s <= 1; s += 2)
            {
                if (precise)
                {
                    draw("-", x + s * 5, y, 5, 2, false, tint);
                    draw("-", x, y + s * 5, 2, 5, false, tint);
                }
                else
                {
                    draw("-", x + s * 8, y, 2, 6, false, tint);
                    for (int v = -1; v <= 1; v += 2)
                        draw("-", x + s * 6, y + v * 4, 4, 1, false, tint, s * v * -45);
                }
            }
        }
    }
}
