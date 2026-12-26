using System;
using System.Collections.Generic;
using Westward.Contracts;
using Westward.Spatial;

namespace Westward
{
    public sealed partial class PixelPainter
    {
        const int Unit = WorldUnits.Pixel;
        const uint Ivory = 0xffedcaff, Jade = 0x7cead3ff, Ink = 0x100f19ff;
        readonly SpatialQueries space = new SpatialQueries();
        readonly List<Figure> figures = new List<Figure>(24);
        readonly List<SurfaceState> floors = new List<SurfaceState>(12);
        CameraState camera;
        int visit;

        // Only area definitions and authored sensor links need the immutable room.
        // Frame.World is authoritative for runtime state, including moving surfaces.
        public RoomBlueprint Blueprint { get; set; }
        RoomBlueprint Map => Blueprint?.RoomId == room ? Blueprint : null;

        struct Figure
        {
            public EntityRef Entity;
            public WorldPoint Foot;
            public ShadowAnchor Shadow;
            public int Index;
            public ActorView Actor;
        }

        static bool Same(EntityRef a, EntityRef b) =>
            a.Kind == b.Kind && a.Id == b.Id && a.RoomInstance == b.RoomInstance;
        bool Here(EntityRef entity) => entity.RoomInstance == visit && entity.Id > 0;
        static int Top(SurfaceState f) => f.Definition.TopY + f.Offset.Y;
        static XZRect Move(XZRect b, WorldPoint offset) => new XZRect {
            X0 = b.X0 + offset.X, X1 = b.X1 + offset.X,
            Z0 = b.Z0 + offset.Z, Z1 = b.Z1 + offset.Z
        };
        static XZRect Area(SurfaceState f) => Move(f.Definition.Bounds, f.Offset);
        static WorldPoint Point(int x, int z, int y = 0) => new WorldPoint { X = x, Y = y, Z = z };
        ScreenPoint Screen(WorldPoint at)
        {
            var p = space.Project(at, camera);
            return new ScreenPoint { X = Snap(p.X), FootY = Snap(p.FootY) };
        }

        void Box(float x0, float y0, float x1, float y1, uint color)
        {
            if (x1 > x0 && y1 > y0)
                draw("-", (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, false, color);
        }

        void Line(float x0, float y0, float x1, float y1, uint color, float width = 1)
        {
            float dx = x1 - x0, dy = y1 - y0;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length > 0)
                draw("-", (x0 + x1) / 2, (y0 + y1) / 2, length, width, false, color,
                    (float)(Math.Atan2(dy, dx) * 180 / Math.PI));
        }

        // Stable painter order. An airborne actor never changes order merely
        // because its projected foot is higher than another actor's.
        void AddFigure(Figure item)
        {
            if (!Here(item.Entity)) return;
            int at = figures.Count;
            while (at > 0)
            {
                var old = figures[at - 1];
                if (old.Foot.Z < item.Foot.Z || old.Foot.Z == item.Foot.Z &&
                    (old.Entity.Id < item.Entity.Id || old.Entity.Id == item.Entity.Id &&
                    old.Entity.Kind <= item.Entity.Kind)) break;
                at--;
            }
            figures.Insert(at, item);
        }

        void Gather(Frame f)
        {
            var w = f.World;
            floors.Clear();
            for (int i = 0; i < w.SurfaceCount; i++)
            {
                var s = w.Surfaces[i];
                if (!s.Enabled) continue;
                int at = floors.Count;
                while (at > 0 && (Top(floors[at - 1]) > Top(s) ||
                    Top(floors[at - 1]) == Top(s) && floors[at - 1].Definition.Id > s.Definition.Id)) at--;
                floors.Insert(at, s);
            }
            figures.Clear();
            for (int i = 0; i < w.BodyCount; i++)
            {
                var body = w.Bodies[i];
                var item = new Figure { Entity = body.Entity, Foot = body.Foot, Index = i, Shadow = body.Shadow };
                if (body.Entity.Kind == EntityKind.Actor)
                {
                    for (int j = 0; j < f.ActorCount; j++)
                        if (f.Actors[j].Id == body.Entity.Id) { item.Actor = f.Actors[j]; break; }
                    if (item.Actor.Kind == 0) continue;
                }
                AddFigure(item);
            }
            for (int i = 0; i < w.MechanismCount; i++)
            {
                var m = w.Mechanisms[i];
                if (m.Phase == MechanismPhase.Spent || m.Kind == MechanismKind.Bridge ||
                    m.Kind == MechanismKind.Brick || IsInFlight(w, m)) continue;
                AddFigure(new Figure { Entity = m.Entity, Foot = m.Position, Index = i, Shadow = m.Shadow });
            }
            for (int i = 0; i < w.ProjectileCount; i++)
            {
                var p = w.Projectiles[i];
                AddFigure(new Figure { Entity = p.Entity, Foot = p.Position, Index = i, Shadow = p.Shadow });
            }
        }

        bool IsInFlight(WorldFrame w, MechanismView m)
        {
            for (int i = 0; i < w.ProjectileCount; i++)
            {
                var p = w.Projectiles[i];
                if (Here(p.Entity) && p.ActivationId == m.ActivationId && Same(p.Source, m.Entity)) return true;
            }
            return false;
        }

        void Contact(Figure item)
        {
            if (item.Shadow.SurfaceId == 0) return;
            var at = Screen(item.Shadow.Point);
            float height = Math.Max(0, item.Foot.Y - item.Shadow.Point.Y) / (float)Unit;
            float scale = Math.Max(.42f, 1 - height / 110f);
            float width = item.Actor.Kind switch {
                ActorKind.Player => 52, ActorKind.Gunner => 60, ActorKind.Boss => 98,
                ActorKind.Axe or ActorKind.Shield => 70,
                _ => item.Entity.Kind == EntityKind.Projectile ? 22 : 30
            };
            uint color = 0xffffff00 | (uint)Snap(255 * scale);
            draw("dp_shadow_contact", at.X, at.FootY, Snap(width * scale),
                Snap((item.Actor.Kind == 0 ? 8 : 12) * scale), false, color);
            if (item.Actor.Kind != ActorKind.Player) return;
            draw("-", at.X, at.FootY, 8, 3, false, Ink);
            draw("-", at.X, at.FootY, 4, 1, false, Ivory);
            if (height >= 60)
                for (int side = -1; side <= 1; side += 2)
                    Line(at.X + side * 11, at.FootY - 4, at.X + side * 6, at.FootY, Jade, 2);
            if (height >= 10)
            {
                var foot = Screen(item.Foot);
                for (float y = foot.FootY + 4; y < at.FootY - 3; y += 6)
                    draw("-", foot.X, y, 1, 2, false, 0xffedcaaa);
            }
        }

        void Person(Figure item, Frame f, ScreenPoint p, bool occluding)
        {
            var a = item.Actor;
            a.X = p.X;
            a.Y = p.FootY;
            var b = f.World.Bodies[item.Index];
            bool player = a.Kind == ActorKind.Player;
            bool leaving = !player && (f.Phase == RunPhase.ExitReady || f.Phase == RunPhase.Draft);
            if (b.Sliding) a.Pose = ActorPose.Roll;
            else if (player && b.SupportId == 0 && (a.Pose == ActorPose.Idle || a.Pose == ActorPose.Walk))
            {
                a.Pose = ActorPose.Walk;
                a.PoseAgeTicks = 6;
            }
            if (player && !b.Sliding && UnderEave(b))
            {
                // A light edge behind the coat keeps an actor under the canopy readable.
                draw("-", p.X, p.FootY - 25, 16, 43, false, 0xffedca90);
                for (int side = -1; side <= 1; side += 2)
                    draw("-", p.X + side * 11, p.FootY - 35, 2, 20, false, 0xffedcaaf);
            }
            float slideHeight = b.Sliding ? Math.Max(1, Snap(b.Height / (float)Unit)) : 0;
            Actor(a, f.Tick, leaving, true, slideHeight, occluding);
            if (leaving) return;
            if (a.Kind == ActorKind.Shield && (a.Flags & 4) != 0)
            {
                float guard = p.X + (a.Facing < 0 ? -1 : 1) * 21;
                draw("-", guard, p.FootY - 27, 2, 19, false, 0x9de8e7dd);
                draw("-", guard, p.FootY - 27, 5, 5, false, Ivory, 45);
            }
            if (a.Kind == ActorKind.Boss)
            {
                bool rage = (a.Flags & 8) != 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = BossBar(p.X) + side * 47;
                    draw("-", x, p.FootY - 87, 5, 5, false, rage ? Red : Ivory, 45);
                    if (rage) draw("-", x + side * 7, p.FootY - 87, 4, 4, false, Red, 45);
                }
            }
            else if (Same(item.Entity, f.World.Objective.Critical)) Key(p.X, p.FootY - 83);
        }

        bool UnderEave(BodyView b)
        {
            foreach (var s in floors)
            {
                var r = Area(s);
                if (s.Definition.Kind == SurfaceKind.OneWay && Top(s) > b.Foot.Y &&
                    b.Foot.X >= r.X0 && b.Foot.X < r.X1 && b.Foot.Z >= r.Z0 && b.Foot.Z < r.Z1) return true;
            }
            return false;
        }

        // Keep the true Z order. Only fade foreground silhouettes at the
        // player's position, then restore a small exact foot tick over them.
        void Actors(Frame f, out Figure hero, out bool hidden)
        {
            var w = f.World;
            hero = default;
            hidden = false;
            ScreenPoint foot = default;
            foreach (var item in figures)
            {
                var p = Screen(item.Foot);
                if (item.Actor.Kind == ActorKind.Player)
                {
                    hero = item;
                    foot = p;
                }
                bool ahead = hero.Actor.Kind != 0 && item.Actor.Kind != ActorKind.Player &&
                    item.Entity.Kind != EntityKind.Projectile;
                bool covers = ahead && Math.Abs(p.X - foot.X) <= (item.Actor.Kind switch {
                    ActorKind.Boss => 49, 0 => 21, _ => 33
                }) && p.FootY > foot.FootY - (w.Bodies[hero.Index].Sliding ? 20 : 54) &&
                    p.FootY < foot.FootY + (item.Actor.Kind == 0 ? 32 : 68);
                hidden |= covers;
                switch (item.Entity.Kind)
                {
                    case EntityKind.Actor: Person(item, f, p, covers); break;
                    case EntityKind.Projectile: Missile(w, w.Projectiles[item.Index], p, f.Tick); break;
                    default:
                        dimForeground = covers;
                        if (item.Entity.Kind == EntityKind.Mechanism) Device(w.Mechanisms[item.Index], p, f.Tick);
                        else Objective(item, f, p);
                        dimForeground = false;
                        break;
                }
            }
        }

        void PlayerMark(Figure hero, WorldFrame w, bool hidden)
        {
            if (hero.Actor.Kind == 0) return;
            var at = Screen(hero.Foot);
            float x = at.X, y = at.FootY;
            uint tint = (hero.Actor.Flags & CounterArmed) != 0 ? Gold : Ivory;
            draw("-", x, y, 9, 3, false, Ink);
            draw("-", x, y, 5, 1, false, tint);
            if (!hidden) return;
            var body = w.Bodies[hero.Index];
            float height = body.Sliding ? Snap(body.Height / (float)Unit) : 64;
            for (int s = -1; s <= 1; s += 2)
            {
                Line(x + s * 6, y - height - 11, x, y - height - 6, Ink, 4);
                Line(x + s * 5, y - height - 11, x, y - height - 7, tint, 2);
                draw("-", x + s * 9, y - 2, 2, 5, false, tint);
            }
        }

        void Spawn(SpawnIntent spawn, int tick)
        {
            var at = Screen(spawn.Foot);
            float left = Fraction((spawn.DueTick - tick) / (float)Math.Max(1, spawn.DueTick - spawn.WarningTick));
            uint tint = spawn.Priority == SpawnPriority.Ordinary ? Ivory : Jade;
            float x = at.X, y = at.FootY;
            draw("-", x, y, 26, 4, false, Ink);
            draw("-", x, y, 22, 2, false, tint);
            draw("-", x, y - 10 - Snap(15 * left), 8, 8, false, Ink, 45);
            draw("-", x, y - 10 - Snap(15 * left), 5, 5, false, tint, 45);
            for (int s = -1; s <= 1; s += 2)
                draw("-", x + s * (4 + Snap(8 * left)), y - 3, 2, 6, false, tint);
        }

        partial void PaintWorld(Frame frame, IReadOnlyList<SimEvent> events, ref bool handled)
        {
            var w = frame.World;
            if (w == null) return;
            handled = true;
            if (visit != w.RoomInstance || room != frame.Room)
            {
                ResetWorld();
                room = frame.Room;
                visit = w.RoomInstance;
            }
            camera = w.Camera;
            Gather(frame);
            Consume(frame, events);
            District(frame);
            Terrain(w);
            Gate(frame.Exit, frame.Tick);
            foreach (var item in figures) Contact(item);
            Warnings(frame, false);
            Actors(frame, out var hero, out bool hidden);
            Pulses(frame);
            Warnings(frame, true);
            for (int i = 0; i < w.SpawnCount; i++) Spawn(w.Spawns[i], frame.Tick);
            PlayerMark(hero, w, hidden);
            Guidance(frame);
            Reticle(w);
        }
    }
}
