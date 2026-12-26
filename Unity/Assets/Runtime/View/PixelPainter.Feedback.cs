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
                        case Round2Events.MeleeSlash:
                        case Round2Events.DoubleJumped:
                            if (!Find(EntityKind.Actor, e.A, out var hero)) continue;
                            effect.At = hero.Foot;
                            if (e.Kind == Round2Events.DoubleJumped) break;
                            effect.Until = e.Tick + 6;
                            // Per-target hits precede the slash. CounterHit uses the
                            // incoming attack id, so match it by tick and counter flag.
                            for (int j = i - 1; j >= 0 && events[j].Tick == e.Tick; j--)
                            {
                                var hit = events[j];
                                if (hit.RoomInstance != visit || hit.Kind == Round2Events.MeleeSlash) break;
                                int id = hit.Kind == SimEventKind.ShotHit && hit.C == e.C ? hit.A :
                                    hit.Kind == SimEventKind.CounterHit && (e.Flags & 1) != 0 ? hit.B : 0;
                                if (id == 0 || !Find(EntityKind.Actor, id, out var victim)) continue;
                                var spark = effect;
                                spark.Impact = true;
                                spark.At = victim.Foot;
                                if (spark.Until > f.Tick) pulses.Add(spark);
                            }
                            break;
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
                    case Round2Events.DoubleJumped:
                        Ring(x, y + age, 7 + age * 2, Ivory);
                        break;
                    case Round2Events.MeleeSlash:
                        bool gold = (e.Flags & 1) != 0;
                        if (effect.Impact)
                        {
                            if (!ReducedFlash) draw("hit_spark_0", x, y - 24, 17, 17, false, gold ? Gold : Ivory);
                            break;
                        }
                        int dir = e.B < 0 ? -1 : 1;
                        for (int i = -5; i <= 5; i++)
                        {
                            float edge = x + dir * (33 + age - i * i);
                            float sy = y - 24 + 5 * i + age;
                            Line(edge - dir * (2 * i - 1), sy + 5, edge, sy,
                                gold ? Gold : Jade, 2 + (5 - Math.Abs(i)) / 2);
                            if (!ReducedFlash)
                                Line(edge + dir * (2 - 2 * i), sy + 5, edge + dir, sy, Ivory, 1);
                        }
                        break;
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
                            {
                                draw("-", Snap(f.Exit.X) + s * (12 + age), Snap(f.Exit.Y) - 48 - age,
                                    3, 8, false, Jade, s * 30);
                                if (!ReducedFlash)
                                    draw("-", Snap(f.Exit.X) + s * (7 + age), Snap(f.Exit.Y) - 65 - age,
                                        4, 4, false, Gold, 45);
                            }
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

        void Ring(float x, float y, int radius, uint tint)
        {
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6;
                draw("-", x + Snap((float)Math.Cos(a) * radius), y + Snap((float)Math.Sin(a) * radius / 3),
                    4, 2, false, tint);
            }
        }

        public bool NoShake { get; set; }

        void Guidance(Frame f)
        {
            var w = f.World;
            var target = Screen(w.TutorialTarget);
            int pulse = ReducedFlash ? 0 : Math.Abs(f.Tick / 3 % 10 - 5);
            if (w.Interaction.Kind == InteractionKind.LockedDoor)
            {
                float x = Snap(f.Exit.X), y = Snap(f.Exit.Y) - 62;
                float shake = NoShake || ReducedFlash ? 0 : (f.Tick / 3 % 3 - 1);
                draw("-", x, y - 6, 23 + pulse, 21, false, pulse > 2 ? Gold : Red);
                Lock(x + shake, y);
                double angle = Math.Atan2(target.FootY - Snap(f.Exit.Y), target.X - x);
                float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle);
                for (int side = -1; side <= 1; side += 2)
                    Line(x + dx * 34, y + dy * 34, x + dx * 24 + side * dy * 7,
                        y + dy * 24 - side * dx * 7, Gold, 3);
            }
            else if (w.TutorialStep == 2)
            {
                for (int i = 0; i <= 12; i++)
                    draw("-", target.X - 8 + i * 4, target.FootY - 4 - i * (12 - i), 2, 2, false, Jade);
                return;
            }
            else if (w.TutorialStep is not (1 or 3 or 5 or 6)) return;
            Ring(target.X, target.FootY, 14 + pulse, Jade);
            draw("-", target.X, target.FootY - 42 - pulse, 6, 6, false, Jade, 45);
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
            if (aim.Mode == AimMode.Melee)
                foreach (var actor in figures)
                    if (actor.Actor.Kind == ActorKind.Player)
                    {
                        var foot = Screen(actor.Foot);
                        draw("-", foot.X, foot.FootY - 56, 3, 14, false, Ivory, 45);
                        draw("-", foot.X - 3, foot.FootY - 53, 9, 2, false, Gold, 45);
                    }
            if (aim.ManualLock && Here(aim.Target) && Find(EntityKind.Actor, aim.Target.Id, out var locked))
            {
                var at = Screen(locked.Foot);
                for (int h = -1; h <= 1; h += 2)
                    for (int v = -1; v <= 1; v += 2)
                    {
                        draw("-", at.X + h * 14, at.FootY - 24 + v * 11, 3, 9, false, Gold);
                        draw("-", at.X + h * 11, at.FootY - 24 + v * 14, 9, 3, false, Gold);
                    }
                Lock(at.X, at.FootY - 44);
                if (!Here(aim.BlockedBy)) return;
            }
            if (Here(aim.BlockedBy))
            {
                draw("-", x, y, 10, 2, false, Ivory, 45);
                draw("-", x, y, 10, 2, false, Ivory, -45);
                return;
            }
            if (!Here(aim.Target)) return;
            if (aim.Target.Kind == EntityKind.Actor && aim.Mode != AimMode.Pointer && aim.Mode != AimMode.Counter)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    draw("-", x + side * 9, y, 2, 12, false, Jade);
                    for (int end = -1; end <= 1; end += 2)
                        draw("-", x + side * 7, y + end * 6, 5, 2, false, Ivory);
                }
                return;
            }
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
