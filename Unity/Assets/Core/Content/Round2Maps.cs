using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;
using static Westward.Contracts.MechanismKind;
using static Westward.Content.RouteProof;

namespace Westward.Content
{
    // Chunk coordinates are local subpixels. Only the authoring helpers below
    // accept absolute pixels. The two wings are shared by all three districts.
    internal sealed class Round2Maps
    {
        const int P = WorldUnits.Pixel;
        const int Left = 120, Right = 520;
        readonly List<SurfaceDef> surfaces = new List<SurfaceDef>();
        readonly List<Anchor> stops = new List<Anchor>();
        readonly List<MechanismDef> devices = new List<MechanismDef>();
        readonly List<MechanismLink> links = new List<MechanismLink>();
        readonly List<SpawnSlot> slots = new List<SpawnSlot>();
        readonly List<ObjectiveTarget> targets = new List<ObjectiveTarget>();
        readonly int origin;

        Round2Maps(int origin = Left) { this.origin = origin; }
        WorldPoint Point(int x, int z, int y) => new WorldPoint { X = (x - origin) * P, Z = z * P, Y = y * P };
        XZRect Rect(int x0, int x1, int z0, int z1) => new XZRect {
            X0 = (x0 - origin) * P, X1 = (x1 - origin) * P, Z0 = z0 * P, Z1 = z1 * P
        };

        void Floor(int id, int x0, int x1, int y = 0, int z0 = -16, int z1 = 16,
            bool oneWay = false, int actuator = 0) => surfaces.Add(new SurfaceDef {
                Id = id, Bounds = Rect(x0, x1, z0, z1), TopY = y * P,
                Thickness = (oneWay ? 4 : Math.Max(y, 16)) * P, MechanismId = actuator,
                Kind = oneWay ? SurfaceKind.OneWay : SurfaceKind.Solid, BlocksShots = !oneWay && y > 0
            });

        void Stop(int id, int x, int surface, int z = -4, int slot = 0)
        {
            var s = surfaces.Single(f => f.Id == surface);
            stops.Add(new Anchor { Id = id, SurfaceId = surface, Foot = Point(x, z, s.TopY / P) });
            if (slot != 0) slots.Add(new SpawnSlot { Id = slot, AnchorId = id, CriticalFallback = slot <= 2 });
        }

        void Target(int id, int x, int surface, EntityKind kind, int hp = 0, int z = -4)
        {
            if (kind == EntityKind.Prop) Stop(id - 1, x - 16, surface, z);
            Stop(id, x, surface, z);
            targets.Add(new ObjectiveTarget { Id = id, AnchorId = id, Kind = kind, Durability = hp });
        }

        void Device(int id, MechanismKind kind, int x, int half, int surface = 0,
            int y = 0, int dy = 0, int dx = 0, int period = 0, int warning = 0, int active = 0,
            bool enabled = true, int z0 = 3, int z1 = 14)
        {
            devices.Add(new MechanismDef {
                Id = id, Kind = kind, SurfaceId = surface, Origin = Point(x, (z0 + z1) / 2, y),
                Area = Rect(x - half, x + half, z0, z1), Travel = new WorldPoint { X = dx * P, Y = dy * P },
                WarningTicks = warning, ActiveTicks = active, PeriodTicks = period, Enabled = enabled,
                AttackId = kind is Log or ArrowWall or Barrel or Brazier or FallingBrick or FallingFire
                    ? 200 + (int)kind : 0
            });
        }

        void Link(int sensor, SensorKind when, int target, MechanismAction action, int delay = 1) =>
            links.Add(new MechanismLink {
                Id = links.Count + 1, SensorId = sensor, Sensor = when, TargetId = target,
                DelayTicks = delay, Action = action, Priority = when switch {
                    SensorKind.Occupied or SensorKind.Leave => CommandPriority.Pressure,
                    SensorKind.Timer => CommandPriority.Periodic,
                    _ => CommandPriority.Explicit
                }
            });

        void Span(int x, int half, bool lift = false)
        {
            int y = lift ? 0 : -32;
            Floor(15, x - half, x + half, y, 3, 14, true, 31);
            Device(31, Bridge, x, half, 15, y, 32, active: 60);
            Device(32, Plate, x - half - 22, 16, 10, z0: -12);
            Device(33, Lever, x + half + 24, 10, 11);
            Device(34, Winch, x - half - 56, 10, 10);
            Link(32, SensorKind.Occupied, 31, MechanismAction.Hold);
            Link(32, SensorKind.Leave, 31, MechanismAction.Release);
            Link(33, SensorKind.Interact, 31, MechanismAction.Lock);
            Link(34, SensorKind.Hit, 31, MechanismAction.Lock);
        }

        void LiftCourt()
        {
            Floor(10, Left, 320);
            Floor(11, 320, Right);
            Floor(12, 144, 232, 32, 3, 14, true);
            Floor(13, 410, 496, 32, 3, 14, true);
            Span(320, 24, true);
        }

        ChunkLayout Finish(int id, int end)
        {
            var seam = new Seam { MinZ = -13 * P, MaxZ = 12 * P, Clearance = 42 * P };
            return new ChunkLayout {
                ChunkId = id, Origin = new WorldPoint { X = origin * P }, Width = (end - origin) * P,
                Left = seam, Right = seam, Anchors = stops.ToArray(), Surfaces = surfaces.ToArray(),
                Mechanisms = devices.ToArray(), Links = links.ToArray(), Spawns = slots.ToArray(),
                Targets = targets.ToArray()
            };
        }

        internal static ChunkLayout Wing(bool right)
        {
            var b = new Round2Maps(right ? Right : 20);
            if (right)
            {
                b.Floor(99, Right, 620);
                b.Stop(90, 548, 99, slot: 2);
                b.Stop(99, 600, 99);
            }
            else
            {
                b.Floor(1, 20, Left);
                b.Stop(1, 44, 1);
                b.Stop(2, 96, 1, slot: 1);
            }
            return b.Finish(right ? 3 : 1, right ? 620 : Left);
        }

        internal static ChunkLayout Middle(int id, bool round3 = false)
        {
            var b = new Round2Maps();
            b.Author(id, round3);
            return b.Finish(100 + id, Right);
        }

        void Author(int id, bool round3 = false)
        {
            switch (id)
            {
                case 1:
                    Floor(10, Left, 288);
                    Floor(11, 320, Right);
                    Floor(12, 288, 320, 0, -16, -7);
                    Floor(13, 182, 224, 24, 2);
                    Target(10, 164, 10, EntityKind.Objective);
                    Stop(20, 244, 10);
                    Target(30, 380, 11, EntityKind.Objective, z: -2);
                    Device(41, Log, 494, 9, dx: -272, period: 300, warning: 72);
                    Device(42, Winch, 452, 10, 11);
                    Link(42, SensorKind.Hit, 41, MechanismAction.Activate);
                    break;
                case 2:
                    Floor(10, Left, Right);
                    Floor(11, 268, 328, 24);
                    if (round3) Floor(12, 318, 378, 68, -10, 10, oneWay: true);
                    Target(10, 202, 10, EntityKind.Prop, 20);
                    Stop(20, 298, 11);
                    if (round3) Stop(25, 348, 12);
                    Target(30, 408, 10, EntityKind.Prop, 20);
                    Device(41, Log, 474, 10, dx: -284, period: 300, warning: 42);
                    Device(42, Winch, 168, 10, 10);
                    Link(42, SensorKind.Hit, 41, MechanismAction.Activate);
                    break;
                case 3:
                    Floor(10, Left, 282);
                    Floor(11, 318, Right);
                    Floor(12, 402, 464, 24, 2);
                    Stop(10, 236, 10);
                    Stop(20, 360, 11);
                    Device(41, Log, 390, 8, dx: -202, period: 270, warning: 42);
                    Device(42, Plate, 158, 12, 10);
                    Link(42, SensorKind.Occupied, 41, MechanismAction.Activate);
                    break;
                case 4:
                    Floor(10, Left, 286);
                    Floor(11, 322, Right);
                    Floor(12, 286, 322, 0, 3, 14, true, 41);
                    Floor(13, 144, 182, 24, 2);
                    Floor(14, 436, 482, 24, 2);
                    if (round3) Floor(15, 240, 284, 68, -12, 10, oneWay: true);
                    Target(10, 224, 10, EntityKind.Actor);
                    if (round3) Stop(15, 262, 15);
                    Stop(20, 412, 11);
                    Device(41, Brick, 304, 18, 12, warning: 30);
                    Device(42, Winch, 400, 12, 11);
                    Link(42, SensorKind.Hit, 41, MechanismAction.Activate);
                    break;
                case 5:
                    Floor(10, Left, Right);
                    Floor(11, 212, 258, 22);
                    Floor(12, 282, 354, round3 ? 78 : 40, oneWay: true);
                    Floor(13, 378, 432, 40, oneWay: true);
                    Target(10, 166, 10, EntityKind.Pickup);
                    Stop(20, 236, 11);
                    Target(30, 318, 12, EntityKind.Pickup);
                    Stop(40, 404, 13, slot: 3);
                    Target(50, 478, 10, EntityKind.Pickup);
                    Device(41, Spring, 188, 18, 10);
                    Device(42, Winch, 146, 8, 10);
                    Link(42, SensorKind.Hit, 41, MechanismAction.Reset);
                    break;
                case 6:
                    Floor(10, Left, 296);
                    Floor(11, 340, Right);
                    Floor(12, 144, 182, 40, oneWay: true);
                    Floor(13, 242, 290, 40, oneWay: true);
                    Floor(14, 410, 472, 24);
                    if (round3)
                    {
                        Floor(16, 342, 372, 76, -12, 10, oneWay: true);
                        Floor(17, 196, 268, 76, -12, 10, oneWay: true);
                    }
                    Stop(10, 164, 12, slot: 3);
                    Target(20, 260, 10, EntityKind.Prop, 30);
                    Stop(30, 378, 11);
                    if (round3) Stop(35, 357, 16);
                    Target(40, 444, 14, EntityKind.Prop, 30);
                    Span(318, 22);
                    Device(41, Barrel, 248, 24, 10, warning: 33, z0: -6);
                    Device(42, Barrel, 208, 24, 10, warning: 33);
                    Link(34, SensorKind.Hit, 42, MechanismAction.Activate);
                    Link(42, SensorKind.Chain, 41, MechanismAction.Activate);
                    break;
                case 7:
                    Floor(10, Left, Right);
                    Floor(11, 276, 354, 40, oneWay: true);
                    Floor(12, 386, 436, 22, 3);
                    Target(10, 184, 10, EntityKind.Objective);
                    Target(20, 316, 11, EntityKind.Objective);
                    Target(30, 458, 10, EntityKind.Objective);
                    Device(21, Brazier, 214, 23, 10, period: 300, warning: 36);
                    Device(22, Brazier, 436, 22, 10, period: 360, warning: 36, enabled: false);
                    Device(41, Mud, 296, 48, 10);
                    Device(42, Lever, 364, 10, 10);
                    Link(42, SensorKind.Interact, 41, MechanismAction.Disable);
                    break;
                case 8:
                    Floor(10, Left, Right);
                    Floor(11, 260, 350, 40, oneWay: true);
                    Floor(12, 392, 436, 22, 3);
                    if (round3) Floor(13, 336, 404, 78, -12, 10, oneWay: true);
                    Target(10, 184, 10, EntityKind.Actor);
                    Stop(20, 312, 11, slot: 3);
                    if (round3) Stop(25, 370, 13);
                    Stop(30, 448, 10);
                    Device(41, Barrel, 252, 32, 10, warning: 33);
                    Device(42, Barrel, 310, 32, 10, warning: 33);
                    Link(41, SensorKind.Chain, 42, MechanismAction.Activate);
                    break;
                case 9:
                    Floor(10, Left, 294);
                    Floor(11, 342, Right);
                    Floor(12, 142, 206, 32, 3, 14, true);
                    Floor(13, 420, 496, 32, 3, 14, true);
                    if (round3)
                    {
                        Floor(14, 164, 224, 74, -12, 10, oneWay: true);
                        Floor(16, 416, 486, 74, -12, 10, oneWay: true);
                    }
                    Target(10, 238, 10, EntityKind.Prop, 40);
                    Target(20, 396, 11, EntityKind.Prop, 40);
                    if (round3) Stop(25, 450, 16);
                    Span(318, 24);
                    Device(41, FallingFire, 384, 26, y: 122, dy: -128, period: 480, warning: 84);
                    Link(33, SensorKind.Interact, 41, MechanismAction.Disable);
                    break;
                case 10:
                    Floor(10, Left, Right);
                    Floor(11, 152, 218, 32, oneWay: true);
                    Floor(12, 414, 488, 32, oneWay: true);
                    if (round3)
                    {
                        Floor(13, 210, 274, 74, -12, 10, oneWay: true);
                        Floor(14, 376, 448, 74, -12, 10, oneWay: true);
                    }
                    Stop(10, 186, 11, slot: 3);
                    if (round3) Stop(15, 242, 13);
                    Stop(20, 320, 10);
                    Stop(30, 450, 12, slot: 4);
                    Device(41, ArrowWall, 492, 6, y: 22, dx: -344, period: 180, warning: 48);
                    Device(42, FallingBrick, 324, 24, y: 120, dy: -126, warning: 54);
                    Device(43, Lever, 226, 10, 10, period: 180);
                    Link(43, SensorKind.Timer, 42, MechanismAction.Activate, 90);
                    Link(43, SensorKind.Interact, 41, MechanismAction.Disable);
                    break;
                case 11:
                    LiftCourt();
                    if (round3)
                    {
                        Floor(14, 150, 210, 74, -12, 10, oneWay: true);
                        Floor(16, 408, 480, 74, -12, 10, oneWay: true);
                    }
                    Target(10, 226, 10, EntityKind.Actor);
                    if (round3) Stop(15, 180, 14);
                    Stop(20, 408, 11);
                    Device(41, Smoke, 402, 42, 11, period: 270, active: 135);
                    Link(33, SensorKind.Interact, 41, MechanismAction.Disable);
                    break;
                case 12:
                    LiftCourt();
                    if (round3)
                    {
                        Floor(14, 166, 238, 74, -12, 10, oneWay: true);
                        Floor(16, 444, 504, 74, -12, 10, oneWay: true);
                    }
                    Target(10, 422, 11, EntityKind.Actor);
                    if (round3)
                    {
                        Stop(15, 202, 14);
                        Stop(20, 474, 16);
                    }
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
        }

        internal static RoomLayout Rules(int id, ObjectiveKind kind, int count, int anchor,
            int critical = 0, int seconds = 0)
        {
            bool duel = kind == ObjectiveKind.Boss;
            return new RoomLayout {
                RoomId = id, MapId = 100 + id,
                Objective = new ObjectiveDef {
                    Id = 1000 + id, Kind = kind, Required = count, CriticalEnemyId = critical,
                    DropAnchorId = anchor, DurationTicks = seconds * 60, GraceTicks = seconds == 0 ? 0 : 90,
                    Zone = seconds == 0 ? default : new XZRect { X0 = 246 * P, X1 = 390 * P, Z0 = -14 * P, Z1 = 13 * P },
                    AcceptedSources = kind == ObjectiveKind.Destroy ?
                        TargetMask.Player | TargetMask.Enemies | TargetMask.Mechanisms : TargetMask.Player
                },
                Director = new DirectorDef {
                    LiveCap = duel ? 1 : id <= 4 ? 3 : 4, CriticalSeats = critical == 0 ? 0 : 1,
                    EvaluationTicks = 15, RefillTicks = id <= 4 ? 180 : id <= 8 ? 165 : 150,
                    BudgetCap = duel ? 0 : 4, MarkerTicks = 45, SafeStartTicks = id == 9 ? 150 : 60,
                    MinDistanceX = 100 * P, Duel = duel
                }
            };
        }

        internal static RoomLayout Template(int id) => id switch {
            1 => Rules(1, ObjectiveKind.Light, 2, 10),
            2 => Rules(2, ObjectiveKind.Destroy, 2, 10),
            3 => Rules(3, ObjectiveKind.Hold, 1, 20, seconds: 20),
            4 => Rules(4, ObjectiveKind.Key, 1, 20, (int)EnemyKind.Gunner),
            5 => Rules(5, ObjectiveKind.Collect, 3, 10),
            6 => Rules(6, ObjectiveKind.Destroy, 2, 20),
            7 => Rules(7, ObjectiveKind.Light, 3, 10),
            8 => Rules(8, ObjectiveKind.Key, 1, 30, (int)EnemyKind.Axe),
            9 => Rules(9, ObjectiveKind.Destroy, 2, 10),
            10 => Rules(10, ObjectiveKind.Hold, 1, 20, seconds: 26),
            11 => Rules(11, ObjectiveKind.Key, 1, 20, (int)EnemyKind.Gunner),
            12 => Rules(12, ObjectiveKind.Boss, 1, 10, (int)EnemyKind.Boss),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        // Independent open preset for this objective. Never index the V2 district
        // fallback list (its final entry is a duel, even for rooms 9-11).
        internal static ChunkLayout Rescue(RoomLayout source)
        {
            var b = new Round2Maps();
            b.Floor(10, Left, Right);
            int district = (source.RoomId - 1) / 4;
            int top = new[] { 24, 40, 32 }[district];
            b.Floor(12, 200, 270, top, 3, 14, district != 0);
            b.Floor(13, 382, 452, top, 3, 14, district != 0);
            int n = 0;
            foreach (var t in source.Targets.OrderBy(t => t.AnchorId))
            {
                int x = 180 + n++ * 110;
                if (t.Kind == EntityKind.Prop) b.Stop(t.AnchorId - 1, x - 16, 10);
                b.Stop(t.AnchorId, x, 10);
                b.targets.Add(t);
            }
            int drop = source.Objective.DropAnchorId;
            if (!b.stops.Any(a => a.Id == drop)) b.Stop(drop, 320, 10);
            return b.Finish(900 + source.RoomId, Right);
        }

        internal static RoomLayout Join(RoomLayout template, ChunkLayout left, ChunkLayout middle,
            ChunkLayout right, int shift = 0) =>
            Join(template, left, middle, right, shift, MotionSpec.Player);

        internal static RoomLayout Join(RoomLayout template, ChunkLayout left, ChunkLayout middle,
            ChunkLayout right, int shift, in MotionSpec playerMotion)
        {
            var r = new RoomLayout {
                RoomId = template.RoomId, MapId = middle.ChunkId,
                Director = template.Director, Objective = template.Objective
            };
            var chunks = new[] { left, middle, right };
            int delta = shift * P;
            int Offset(ChunkLayout c) => c.Origin.X + (c == middle ? delta : 0);
            void Connect(ChunkLayout a, ChunkLayout b)
            {
                var l = a.Right;
                var h = b.Left;
                Require(a.Origin.X + a.Width == b.Origin.X && l.TopY == h.TopY &&
                    Math.Min(l.MaxZ, h.MaxZ) - Math.Max(l.MinZ, h.MinZ) >= 4 * P &&
                    Math.Min(l.Clearance, h.Clearance) >= 42 * P, $"Chunks[{a.ChunkId}].Seam");
            }
            Connect(left, middle);
            Connect(middle, right);
            r.Surfaces = chunks.SelectMany(c => c.Surfaces.Select(s =>
            {
                s.Bounds.X0 += Offset(c) + (c == right ? delta : 0);
                s.Bounds.X1 += Offset(c) + (c == left ? delta : 0);
                return s;
            })).OrderBy(s => s.Id).ToArray();
            r.Anchors = chunks.SelectMany(c => c.Anchors.Select(a =>
            {
                a.Foot.X += Offset(c); return a;
            })).OrderBy(a => a.Id).ToArray();
            Require(r.Anchors.Length >= 4, "Anchors missing endpoints");
            r.Entry = r.Anchors.First();
            r.Door = r.Anchors.Last();
            r.Mechanisms = chunks.SelectMany(c => c.Mechanisms.Select(m =>
            {
                m.Origin.X += Offset(c);
                m.Area.X0 += Offset(c);
                m.Area.X1 += Offset(c);
                return m;
            })).OrderBy(m => m.Id).ToArray();
            r.Links = chunks.SelectMany(c => c.Links).OrderBy(l => l.Id).ToArray();
            r.Spawns = chunks.SelectMany(c => c.Spawns).OrderBy(s => s.Id).ToArray();
            r.Targets = chunks.SelectMany(c => c.Targets).OrderBy(t => t.Id).ToArray();
            Round2Validation.Room(r);
            Build(r, playerMotion);
            return r;
        }
    }
}
