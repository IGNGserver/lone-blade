using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    // Screen-space centres, positive Y down. Only the renderer knows about Unity.
    public delegate void PixelDraw(string key, float x, float y, float width, float height,
        bool flip = false, uint rgba = 0xffffffff, float degrees = 0);

    public sealed partial class PixelPainter
    {
        const uint Gold = 0xffd079ff, Red = 0xff613dff, Dark = 0x170f13ee;
        const byte CounterArmed = 2, Danger = 2, Windup = 0, Active = 1;
        static readonly string[] GunWalk = { "en_gun_walk_0", "en_gun_walk_1", "en_gun_walk_2", "en_gun_walk_3" };
        static readonly string[] AxeWalk = { "en_brk_walk_0", "en_brk_walk_1", "en_brk_walk_2", "en_brk_walk_3" };
        static readonly string[] ShieldWalk = { "en_shd_walk_0", "en_shd_walk_1", "en_shd_walk_2", "en_shd_walk_3" };
        static readonly string[] BossWalk = { "en_ldr_walk_0", "en_ldr_walk_1", "en_ldr_walk_2", "en_ldr_walk_3" };
        static readonly string[] Flames = { "flame_0", "flame_1", "flame_2", "flame_3" };
        static readonly string[] Flags = { "flag_red_0", "flag_red_1", "flag_red_2", "flag_red_3" };
        readonly PixelDraw draw;
        readonly PixelDraw output;
        bool dimForeground = false;

        void DrawLayer(string key, float x, float y, float w, float h, bool flip, uint color, float angle)
        {
            if (dimForeground) color = color & 0xffffff00 | (color & 255) * 2 / 5;
            output(key, x, y, w, h, flip, color, angle);
        }

        // A fatal hit can remove its target before the next display frame.
        readonly List<ActorView> previous = new List<ActorView>();
        ActorView impact;
        int room, lastSeq, impactTick = -10, shotTick = -10, shooter, phaseTick = -60;
        bool counter;

        public PixelPainter(PixelDraw draw, Func<string, bool> contains)
        {
            output = draw;
            this.draw = DrawLayer;
            void Require(string key)
            {
                if (!contains(key)) throw new KeyNotFoundException("Missing sprite: " + key);
            }
            // Validate the entire paired catalog, including legacy-only and reward art.
            foreach (var key in new[] { "-", "street", "gate", "tower", "dp_shadow_contact",
                "dp_brazier", "dp_scorch_zone", "pickup_ammo", "pickup_bell", "pickup_shield",
                "pickup_wedge", "pickup_quickbelt", "child_idle", "child_run", "child_step",
                "cover_wood", "winch", "debris_0", "hit_spark_0", "muzzle_0" }) Require(key);
            foreach (var key in Flames) Require(key);
            foreach (var key in Flags) Require(key);
            foreach (ActorKind kind in Enum.GetValues(typeof(ActorKind)))
                foreach (ActorPose pose in Enum.GetValues(typeof(ActorPose)))
                    for (int age = 0; age <= 24; age += 6)
                        Require(PoseKey(kind, pose, age));
        }

        public string PoseKey(ActorKind kind, ActorPose pose, int age)
        {
            int step = Math.Max(0, age) / 6 % 4;
            switch (kind)
            {
                case ActorKind.Player:
                    return pose switch {
                        ActorPose.Walk => step % 2 == 0 ? "soldier_run" : "soldier_step",
                        ActorPose.Roll => "soldier_roll",
                        ActorPose.Fire or ActorPose.Strike => "soldier_fire",
                        ActorPose.Hit or ActorPose.Fall or ActorPose.Down => "soldier_hit",
                        _ => "soldier_idle"
                    };
                case ActorKind.Gunner:
                    return pose switch {
                        ActorPose.Walk => GunWalk[step],
                        ActorPose.Aim or ActorPose.Windup or ActorPose.Peak => "en_gun_aim",
                        ActorPose.Fire or ActorPose.Strike => "en_gun_fire",
                        ActorPose.Hit => "en_gun_hit",
                        ActorPose.Fall => age < 6 ? "en_gun_fall_0" : "en_gun_fall_1",
                        ActorPose.Down => "en_gun_down",
                        _ => age / 18 % 2 == 0 ? "en_gun_idle_0" : "en_gun_idle_1"
                    };
                case ActorKind.Axe:
                    return pose switch {
                        ActorPose.Walk => AxeWalk[step],
                        ActorPose.Windup or ActorPose.Aim => "en_brk_windup",
                        ActorPose.Peak => "en_brk_windup_peak",
                        ActorPose.Strike or ActorPose.Bash => "en_brk_cleave",
                        ActorPose.Recover => "en_brk_recover",
                        ActorPose.Hit => "en_brk_hit",
                        ActorPose.Fall when age < 6 => "en_brk_fall_0",
                        ActorPose.Fall or ActorPose.Down => "en_brk_fall_1",
                        _ => "en_brk_walk"
                    };
                case ActorKind.Shield:
                    return pose switch {
                        ActorPose.Walk => ShieldWalk[step],
                        ActorPose.Windup or ActorPose.Peak or ActorPose.Aim => "en_shd_bash_antic",
                        ActorPose.Bash or ActorPose.Strike => "en_shd_bash",
                        ActorPose.Hit => "en_shd_hit",
                        ActorPose.Fall when age < 6 => "en_shd_fall_0",
                        ActorPose.Fall or ActorPose.Down => "en_shd_fall_1",
                        _ => "en_shd_idle"
                    };
                case ActorKind.Boss:
                    return pose switch {
                        ActorPose.Walk => BossWalk[step],
                        ActorPose.Thrust => "en_ldr_walk",
                        ActorPose.Aim or ActorPose.Windup or ActorPose.Peak => "en_ldr_aim",
                        ActorPose.Fire or ActorPose.Strike => "en_ldr_fire",
                        ActorPose.Hit => "en_ldr_hit",
                        ActorPose.Fall when age < 6 => "en_ldr_fall_0",
                        ActorPose.Fall or ActorPose.Down => "en_ldr_fall_1",
                        _ => "en_ldr_idle"
                    };
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        // The legacy independent fixture compiles this file with the V2 contracts alone.
        partial void PaintWorld(Frame frame, IReadOnlyList<SimEvent> events, ref bool handled);
        partial void ResetWorld();

        public void BeginRun()
        {
            lastSeq = room = 0;
            ResetWorld();
            ClearEffects();
        }

        void ClearEffects()
        {
            impactTick = shotTick = -10;
            phaseTick = -60;
            previous.Clear();
        }

        void Effects(Frame frame, IReadOnlyList<SimEvent> events)
        {
            if (frame.Room != room)
            {
                ClearEffects();
                room = frame.Room;
            }
            if (events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Seq <= lastSeq) continue;
                lastSeq = e.Seq;
                if (e.Kind == SimEventKind.BossPhase) phaseTick = e.Tick;
                if (e.Kind == SimEventKind.Shot)
                {
                    shooter = e.A;
                    shotTick = e.Tick;
                }
                if (e.Kind != SimEventKind.CounterHit && e.Kind != SimEventKind.ShotHit) continue;
                counter = e.Kind == SimEventKind.CounterHit;
                int id = counter ? e.B : e.A;
                impact = default;
                for (int j = 0; j < frame.ActorCount; j++)
                    if (frame.Actors[j].Id == id) impact = frame.Actors[j];
                if (impact.Kind == 0)
                    foreach (var actor in previous)
                        if (actor.Id == id) impact = actor;
                impactTick = e.Tick;
            }
        }

        public bool ReducedFlash { get; set; }

        public void Paint(Frame frame, IReadOnlyList<SimEvent> events = null)
        {
            bool handled = false;
            PaintWorld(frame, events, ref handled);
            if (handled) return;
            Effects(frame, events);
            int tick = frame.Tick;
            draw(frame.Room >= 9 ? "gate" : frame.Room >= 5 ? "tower" : "street", 320, 180, 640, 360);
            if (frame.Room >= 5 && frame.Room <= 8)
            {
                draw("-", 375, 158, 3, 92, false, 0x594133ff);
                draw("-", 384, 198, 20, 4, false, Dark);
                draw(Flags[tick / 6 % 4], 348, 132, 54, 32);
            }
            if (frame.Phase == RunPhase.Combat && tick >= phaseTick && tick - phaseTick < 60)
                for (int side = -1; side <= 1; side += 2)
                {
                    float lamp = Snap(frame.Exit.X) + side * 61;
                    draw("-", lamp, 204, 14, 5, false, Dark);
                    draw(Flames[tick / 6 % 4], lamp, 188, 18, 28);
                }
            Exit(frame.Exit, tick);
            for (int i = 0; i < frame.ActorCount; i++)
            {
                var actor = frame.Actors[i];
                float width = actor.Kind switch {
                    ActorKind.Boss => 98, ActorKind.Gunner => 60, ActorKind.Player => 52, _ => 70
                };
                draw("dp_shadow_contact", Snap(actor.X), Snap(actor.Y), width, 12);
            }
            for (int i = 0; i < frame.AttackCount; i++) Warning(frame.Attacks[i], tick);
            for (int i = 0; i < frame.PropCount; i++) Prop(frame.Props[i], tick);
            previous.Clear();
            for (int i = 0; i < frame.ActorCount; i++)
            {
                var actor = frame.Actors[i];
                Actor(actor, tick);
                previous.Add(actor);
            }
            if (!ReducedFlash && impact.Kind != 0 && tick >= impactTick && tick - impactTick < 6)
                draw("hit_spark_0", Snap(impact.X), Snap(impact.Y) - 32, counter ? 40 : 24, counter ? 42 : 26,
                    false, counter ? Gold : 0xffffffff);
            // Repeat timing marks over cover and feet, without extending the danger footprint.
            for (int i = 0; i < frame.AttackCount; i++) Caps(frame.Attacks[i]);
        }

        static float BossBar(float x) => Math.Max(58, Math.Min(582, x));

        static float Snap(float v) => (float)Math.Round(v);
        static float Fraction(float value) => Math.Max(0, Math.Min(1, value));

        void Actor(ActorView actor, int tick, bool leaving = false, bool onWorld = false,
            float slideHeight = 0, bool occluding = false)
        {
            float x = Snap(actor.X), y = Snap(actor.Y);
            bool player = actor.Kind == ActorKind.Player, boss = actor.Kind == ActorKind.Boss;
            bool left = actor.Facing < 0;
            int side = left ? -1 : 1;
            var pose = actor.Pose;
            if (player && actor.Id == shooter && tick >= shotTick && tick - shotTick < 5 &&
                (pose == ActorPose.Idle || pose == ActorPose.Aim || pose == ActorPose.Walk))
                pose = ActorPose.Fire;
            string key = PoseKey(actor.Kind, pose, actor.PoseAgeTicks);
            float w = boss ? 98 : actor.Kind == ActorKind.Gunner ? 60 : 70, h = boss ? 80 : 64;
            float cx = x;
            if (player)
            {
                (w, h) = key switch {
                    "soldier_roll" => (42, 37), "soldier_fire" => (69, 64), "soldier_hit" => (40, 63),
                    "soldier_idle" => (24, 66), _ => (50, 61)
                };
                if (key == "soldier_fire") cx += side * 13;
                if (slideHeight > 0) h = slideHeight;
            }
            float cy = y - h / 2;
            bool armed = player && (actor.Flags & CounterArmed) != 0;
            if (armed || (counter && actor.Id == impact.Id && tick >= impactTick && tick - impactTick < 3))
            {
                draw(key, cx - 2, cy, w, h, left, Gold);
                draw(key, cx + 2, cy, w, h, left, Gold);
                draw(key, cx, cy - 2, w, h, left, Gold);
                draw(key, cx, cy + 2, w, h, left, Gold);
                // Sprite tint multiplies the dark coat. Keep bright corners visible on dark streets.
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    float corner = cx + edge * (w / 2 + 2);
                    if (onWorld) corner = Math.Max(2, Math.Min(638, corner));
                    draw("-", corner, y - h + 2, 2, 8, false, Gold);
                    draw("-", corner - edge * 3, y - h - 1, 8, 2, false, Gold);
                }
            }
            draw(key, cx, cy, w, h, left, leaving ? 0xb5c6cc60 : occluding ? 0xffffff69 :
                (actor.Flags & 1) != 0 ? 0xffffffbf : 0xffffffff);
            if (leaving) return;
            if (armed) draw("-", x, y + 1, 24, 3, false, Gold);
            if (pose == ActorPose.Windup && (actor.Kind == ActorKind.Gunner || boss))
                draw("-", x + side * Snap(w * .4f), y - Snap(h * .8f), 4, 4);
            if (pose == ActorPose.Fire && !ReducedFlash && (!onWorld || actor.PoseAgeTicks < 5))
            {
                float muzzle = cx + side * (w / 2 + 10);
                draw("muzzle_0", muzzle, y - Snap(h * .78f), 34, 24, left);
                draw("flame_0", muzzle, y - h + 2, 14, 20, left, 0xb1a7a066);
            }
            if (!onWorld && pose == ActorPose.Thrust)
                draw("-", x + side * 52, y - 38, 90, 3, false, 0xfff0c9cc);
            if (!player && actor.MaxHp > 0 && actor.Hp > 0)
            {
                if (boss && onWorld) x = BossBar(x);
                float length = boss ? 84 : 24, hp = Math.Max(1, Snap(length * Fraction(actor.Hp / actor.MaxHp)));
                draw("-", x, y - h - 7, length + 2, 5, false, Dark);
                draw("-", x + (hp - length) / 2, y - h - 7, hp, 3, false, Red);
                if (boss) draw("-", x, y - h - 7, 2, 5, false, Gold);
            }
        }

        static bool Visible(AttackView a) => a.Stage <= Active && (a.Flags & Danger) != 0 &&
            a.Bounds.X1 > a.Bounds.X0 && a.Bounds.Y1 > a.Bounds.Y0;

        static float Progress(AttackView a) => a.Stage == Active ? 1 :
            1 - Fraction((float)a.TicksToResolve / Math.Max(1, a.LockTicks));

        void Warning(AttackView a, int tick)
        {
            if (!Visible(a)) return;
            var b = a.Bounds;
            float w = b.X1 - b.X0, h = b.Y1 - b.Y0, x = b.X0 + w / 2, y = b.Y0 + h / 2;
            float line = Math.Min(2, h);
            draw("-", x, y, w, h, false, a.Stage == Windup ? 0xee351450 : 0xff613d99);
            draw("-", x, b.Y1 - line / 2, w, line, false, Red);
            if (a.Kind == AttackKind.GunLine || a.Kind == AttackKind.BossGun)
            {
                for (float dx = 0; dx < w; dx += 14)
                {
                    float dash = Math.Min(7, w - dx);
                    draw("-", b.X0 + dx + dash / 2, y, dash, line, false, Red);
                }
            }
            else if (a.Kind == AttackKind.ShieldBash || a.Kind == AttackKind.Bayonet)
            {
                float bar = Math.Min(4, w / 3);
                draw("-", x - w / 6, y, bar, h, false, Red);
                draw("-", x + w / 6, y, bar, h, false, Red);
            }
            else if (a.Kind == AttackKind.AxeWedge)
            {
                for (int i = 0; i < 5; i++)
                    draw("-", b.X0 + w * (i + .5f) / 5, b.Y0 + h / 6, w / 10, h / 3, false, Red);
            }
            else if (a.Kind == AttackKind.FallingFire && a.Stage == Windup)
            {
                float t = Progress(a);
                draw(Flames[tick / 6 % 4], x, 20 + Snap((y - 40) * t * t), 26, 40);
            }
            else if (a.Stage == Active)
            {
                if (a.Kind == AttackKind.BrazierBurn) draw("dp_scorch_zone", x, y, w, h);
                if (a.Kind != AttackKind.BrazierBurn) draw("debris_0", x, y - 28, w, 80);
                draw(Flames[tick / 6 % 4], x, y - 28, 44, 64);
            }
        }

        void Caps(AttackView a)
        {
            if (!Visible(a)) return;
            var b = a.Bounds;
            float w = b.X1 - b.X0, h = b.Y1 - b.Y0, bar = Math.Min(3, w / 2);
            float offset = (w / 2 - bar) * Progress(a) + bar / 2;
            float y = b.Y0 + h / 2;
            uint tint = (a.Flags & 1) != 0 ? Gold : 0xffffffff;
            draw("-", b.X0 + offset, y, bar, h, false, tint);
            draw("-", b.X1 - offset, y, bar, h, false, tint);
        }

        void Prop(PropView prop, int tick)
        {
            float x = Snap(prop.X), y = Snap(prop.Y);
            if (prop.State == PropState.Spent) return;
            if (prop.State == PropState.Broken)
            {
                draw("debris_0", x, y - 8, 36, 16);
                return;
            }
            switch (prop.Kind)
            {
                case PropKind.Wood:
                    draw("cover_wood", x, y - 9, 40, 18);
                    if (prop.State == PropState.Cracked)
                    {
                        draw("-", x - 4, y - 13, 2, 10, false, Dark, -28);
                        draw("-", x - 3, y - 6, 2, 8, false, Dark, 36);
                        if (prop.Durability <= 1) draw("-", x + 7, y - 9, 3, 17, false, Dark, 18);
                    }
                    break;
                case PropKind.Brazier:
                    draw("dp_brazier", x, y - 18, 30, 36);
                    draw(Flames[tick / 6 % 4], x, y - 30, 18, 26);
                    break;
                case PropKind.Barrel:
                    draw("-", x, y - 15, 22, 30, false, Dark);
                    draw("-", x, y - 15, 26, 20, false, Dark);
                    draw("-", x, y - 15, 20, 28, false, 0x943821ff);
                    draw("-", x, y - 15, 24, 18, false, 0xb84d2aff);
                    for (int plank = -1; plank <= 1; plank++)
                        draw("-", x + plank * 6, y - 15, 2, 26, false, 0x622816ff);
                    for (int hoop = -1; hoop <= 1; hoop += 2)
                    {
                        draw("-", x, y - 15 + hoop * 9, 26, 4, false, Dark);
                        draw("-", x - 3, y - 16 + hoop * 9, 16, 1, false, 0xaa907aff);
                    }
                    draw("-", x, y - 15, 8, 8, false, 0xffc867ff, 45);
                    draw("-", x, y - 15, 4, 4, false, Dark, 45);
                    draw("-", x + 3, y - 31, 2, 6, false, 0xbc996bff, 30);
                    if (prop.State == PropState.Fuse)
                        draw("hit_spark_0", x + 4, y - 33, 14, 14, false, ReducedFlash || prop.TicksRemaining % 6 < 3 ? Gold : Red);
                    break;
                case PropKind.Medicine:
                    draw("-", x, y - 8, 16, 16, false, Dark);
                    draw("-", x, y - 8, 4, 12, false, 0x8cf5baff);
                    draw("-", x, y - 8, 12, 4, false, 0x8cf5baff);
                    break;
                case PropKind.Ammo:
                    draw("pickup_ammo", x, y - 15, 32, 30);
                    break;
            }
        }

        void Exit(ExitView exit, int tick)
        {
            if (exit.Id == 0) return;
            float x = Snap(exit.X), y = Snap(exit.Y);
            if (exit.State == ExitState.Locked)
            {
                bool gate = room >= 9;
                int bars = gate ? 4 : 2;
                for (int i = -bars; i <= bars; i++)
                {
                    float height = gate ? 174 - i * i * 2 : 72;
                    draw("-", x + 11 * i, y - height / 2, 5, height, false, Dark);
                }
                draw("-", x, y - 30, gate ? 98 : 54, 6, false, Dark);
                if (gate) draw("-", x, y - 114, 98, 6, false, Dark);
                return;
            }
            draw("-", x, y - 43, 3, 86, false, Gold);
            draw(Flags[tick / 6 % 4], x - 18, y - 76, 36, 20);
            if (exit.State == ExitState.Ready)
                draw("-", x, y, 48, exit.CanUse ? 4 : 2, false, exit.CanUse ? Gold : 0xffd07999);
        }
    }
}
