using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;
using static Westward.Content.RouteProof;

namespace Westward.Content
{
    internal static class Round2Validation
    {
        const int P = WorldUnits.Pixel;

        static Dictionary<int, T> Index<T>(T[] rows, Func<T, int> key, string path, int max = 128)
        {
            Require(rows != null && rows.Length <= max, path + " missing or too long");
            var table = new Dictionary<int, T>();
            foreach (var row in rows)
            {
                Require(row != null, path + " null row");
                int id = key(row);
                Require(id > 0 && !table.ContainsKey(id), $"{path}[{id}] invalid or duplicate");
                table.Add(id, row);
            }
            return table;
        }

        internal static void Check(GameRulesV3 rules, List<string> errors)
        {
            var book = rules.Round2;
            Dictionary<int, RoomLayout> rooms;
            Dictionary<int, ChunkLayout> chunks;
            try
            {
                Require(book != null, "missing");
                Require(rules.Start.WalkSpeed == MotionSpec.Player.WalkPixelsPerSecond &&
                    rules.Start.DepthSpeed == MotionSpec.Player.DepthPixelsPerSecond, "Start motion mismatch");
                Enemies(rules);
                rooms = Index(book.Rooms, r => r.RoomId, "Rooms", 12);
                chunks = Index(book.Chunks, c => c.ChunkId, "Chunks", 14);
                foreach (var c in chunks.Values) Chunk(c);
                Require(chunks.ContainsKey(1) && chunks.ContainsKey(3), "Chunks missing wings");
            }
            catch (ArgumentException e) { errors.Add("Round2." + e.Message); return; }
            for (int id = 1; id <= 12; id++)
            {
                var motion = rules.Revision == GameEntry.Round3Revision ? MotionSpec.PlayerRound3 : MotionSpec.Player;
                try
                {
                    Require(rooms.TryGetValue(id, out var room), "missing");
                    Require(room.MapId == 100 + id && chunks.ContainsKey(room.MapId), "MapId missing");
                    Room(room);
                    var joined = Round2Maps.Join(room, chunks[1], chunks[room.MapId], chunks[3], 0, motion);
                    Same(room.Anchors, joined.Anchors, "Anchors");
                    Same(room.Surfaces, joined.Surfaces, "Surfaces");
                    Same(room.Targets, joined.Targets, "Targets");
                    Same(room.Spawns, joined.Spawns, "Spawns");
                    Same(room.Mechanisms, joined.Mechanisms, "Mechanisms");
                    Same(room.Links, joined.Links, "Links");
                    Same(room.Edges, joined.Edges, "Edges");
                    Same(room.SafeRoute, joined.SafeRoute, "SafeRoute");
                    var rescue = Round2Maps.Join(room, chunks[1], Round2Maps.Rescue(room), chunks[3], 0, motion);
                    Same(room.Targets, rescue.Targets, "Rescue.Targets");
                }
                catch (ArgumentException e) { errors.Add($"Round2.Rooms[{id}].{e.Message}"); }
            }
        }

        static void Same<T>(T[] actual, T[] expected, string name) where T : unmanaged =>
            Require(actual != null && actual.SequenceEqual(expected), name + " differs from joined chunks or replay");

        static void Enemies(GameRulesV3 rules)
        {
            var moves = Index(rules.Round2.Enemies, e => e.EnemyId, "Enemies");
            var attacks = Index(rules.Round2.Attacks, a => a.AttackId, "Attacks");
            Require(moves.Count == 6 && rules.Enemies.Enemies.Length == 6, "Enemies incomplete");
            Require(attacks.Count == 10, "Attacks incomplete");
            foreach (var e in rules.Enemies.Enemies)
            {
                string p = $"Enemies[{e.Id}]";
                Require(moves.TryGetValue(e.Id, out var m) && m.Actor == CampaignRules.Actor(e.Kind), p + ".Actor");
                var s = m.Motion;
                Require(s.HalfX == 5 * P && s.HalfZ == 2 * P && s.StandingHeight == 42 * P &&
                    s.SlidingHeight == 20 * P && s.WalkPixelsPerSecond == e.Speed &&
                    s.DepthPixelsPerSecond > 0 && s.DepthPixelsPerSecond <= 66 &&
                    s.JumpSpeed >= 0 && s.JumpSpeed <= 2048 && (!m.CanJump || s.JumpSpeed > 0) &&
                    s.Gravity < 0 && s.Gravity >= -256 && s.ReleaseSpeed > 0 && s.ReleaseSpeed <= 1536 &&
                    s.SlidePixelsPerSecond >= 0 && s.SlidePixelsPerSecond <= 640 &&
                    new[] {s.CoyoteTicks,s.JumpBufferTicks,s.SlideBufferTicks,s.SlideTicks,s.InvulnerableTicks,
                        s.SlideCooldownTicks,s.JumpCancelTicks}.All(n => n >= 0 && n <= 3600), p + ".Motion");
                foreach (var a in e.Attacks)
                {
                    string k = $"Attacks[{a.Id}]";
                    Require(attacks.TryGetValue(a.Id, out var v) && v.OwnerEnemyId == e.Id, k + ".OwnerEnemyId");
                    var expected = CampaignRules.Volume(e.Id, a);
                    Require(v.Shape == expected.Shape && v.Trajectory == expected.Trajectory &&
                        v.Counterable == expected.Counterable, k + ".Shape/Trajectory");
                    Require(v.Reach > 0 && v.Reach <= 640 * P && v.HalfDepth > 0 && v.HalfDepth <= 13 * P &&
                        v.MinY >= 0 && v.MinY < v.MaxY && v.MaxY <= 128 * P, k + ".Volume");
                }
            }
        }

        static void Chunk(ChunkLayout c)
        {
            string p = $"Chunks[{c.ChunkId}]";
            Require(c.Origin.Z == 0 && c.Origin.Y == 0 && c.Origin.X >= 20 * P &&
                c.Width >= 32 * P && c.Width <= 600 * P && c.Origin.X <= 620 * P - c.Width, p + ".Origin/Width");
            Require(c.Surfaces?.Length <= 64 && c.Anchors?.Length <= 32 && c.Spawns?.Length <= 16 &&
                c.Targets?.Length <= 3 && c.Mechanisms?.Length <= 64 && c.Links?.Length <= 128,
                p + " missing or oversized array");
            foreach (var s in c.Surfaces)
                Require(s.Bounds.X0 >= 0 && s.Bounds.X1 <= c.Width, p + ".Surfaces outside width");
            foreach (bool left in new[] { true, false })
            {
                var h = left ? c.Left : c.Right;
                Require(h.MinZ >= -13 * P && h.MinZ < h.MaxZ && h.MaxZ <= 12 * P && h.MaxZ - h.MinZ >= 4 * P &&
                    h.Clearance >= 42 * P && c.Surfaces.Any(s => s.MechanismId == 0 && s.TopY == h.TopY &&
                    (left ? s.Bounds.X0 == 0 : s.Bounds.X1 == c.Width) &&
                    s.Bounds.Z0 <= h.MinZ && s.Bounds.Z1 >= h.MaxZ), p + ".Seam not supported");
            }
        }

        static bool Rect(XZRect b) => b.X0 >= 0 && b.X1 <= 640 * P && b.X0 < b.X1 &&
            b.Z0 >= -16 * P && b.Z1 <= 16 * P && b.Z0 < b.Z1;

        internal static void Room(RoomLayout room)
        {
            var surfaces = Index(room.Surfaces, s => s.Id, "Surfaces", 64);
            var anchors = Index(room.Anchors, a => a.Id, "Anchors", 32);
            foreach (var s in surfaces.Values)
                Require(Rect(s.Bounds) && s.TopY >= -64 * P && s.TopY <= 128 * P &&
                    s.Thickness > 0 && s.Thickness <= 128 * P && s.Kind <= SurfaceKind.OneWay,
                    $"Surfaces[{s.Id}] bounds or thickness");
            Devices(room, surfaces);
            int last = 0;
            foreach (var a in room.Anchors)
            {
                var p = a.Foot;
                Require(a.Id > last && p.X >= WorldUnits.MinX && p.X <= WorldUnits.MaxX &&
                    p.Z >= WorldUnits.MinZ && p.Z <= WorldUnits.MaxZ &&
                    surfaces.TryGetValue(a.SurfaceId, out var s) && Stable(p, s), $"Anchors[{a.Id}] unstable");
                Require(anchors.Values.All(other => other.Id == a.Id || other.SurfaceId != a.SurfaceId ||
                    Math.Abs((long)other.Foot.X - p.X) >= 10 * P ||
                    Math.Abs((long)other.Foot.Z - p.Z) >= 4 * P), $"Anchors[{a.Id}] overlap");
                last = a.Id;
                foreach (var f in room.Surfaces)
                    Require(f.Kind != SurfaceKind.Solid || f.TopY <= p.Y || f.TopY - f.Thickness >= p.Y + 42 * P ||
                        p.X + 5 * P <= f.Bounds.X0 || p.X - 5 * P >= f.Bounds.X1 ||
                        p.Z + 2 * P <= f.Bounds.Z0 || p.Z - 2 * P >= f.Bounds.Z1, $"Anchors[{a.Id}] low ceiling");
            }
            Require(anchors.Count >= 4 && room.Entry.Equals(room.Anchors[0]) &&
                room.Door.Equals(room.Anchors.Last()) && room.Entry.Id == 1 && room.Door.Id == 99,
                "Entry/Door must be stable endpoints");
            var expected = Round2Maps.Template(room.RoomId);
            var o = room.Objective;
            Require(o.Id == expected.Objective.Id && o.Kind == expected.Objective.Kind &&
                o.Required == expected.Objective.Required && o.DurationTicks == expected.Objective.DurationTicks &&
                o.GraceTicks == expected.Objective.GraceTicks && o.CriticalEnemyId == expected.Objective.CriticalEnemyId &&
                o.AcceptedSources == expected.Objective.AcceptedSources, "Objective invalid");
            Require(anchors.TryGetValue(o.DropAnchorId, out var drop) && drop.Id > 2 && drop.Id < 90,
                "Objective.DropAnchorId");
            if (o.Kind == ObjectiveKind.Hold)
                Require(Rect(o.Zone) && drop.Foot.X >= o.Zone.X0 && drop.Foot.X < o.Zone.X1 &&
                    drop.Foot.Z >= o.Zone.Z0 && drop.Foot.Z < o.Zone.Z1, "Objective.Zone");
            else Require(o.Zone.Equals(default(XZRect)), "Objective.Zone unexpected");
            var targets = Index(room.Targets, t => t.Id, "Targets", 3);
            Require(targets.Count == (o.Kind == ObjectiveKind.Hold ? 0 : o.Required), "Targets.Count");
            var occupied = new HashSet<int> { room.Entry.Id, room.Door.Id };
            foreach (var t in room.Targets)
            {
                EntityKind kind = o.Kind switch {
                    ObjectiveKind.Destroy => EntityKind.Prop,
                    ObjectiveKind.Collect => EntityKind.Pickup,
                    ObjectiveKind.Light => EntityKind.Objective,
                    _ => EntityKind.Actor
                };
                Require(anchors.ContainsKey(t.AnchorId) && occupied.Add(t.AnchorId) && t.AnchorId > 2 &&
                    t.AnchorId < 90 && t.Kind == kind && (kind == EntityKind.Prop ?
                    t.Durability >= 1 && t.Durability <= 40 : t.Durability == 0), $"Targets[{t.Id}]");
                if (t.Kind == EntityKind.Prop)
                    Require(anchors.ContainsKey(t.AnchorId - 1) && occupied.Add(t.AnchorId - 1), "Targets shooting anchor");
                if (o.Kind == ObjectiveKind.Key) Require(t.AnchorId < drop.Id, "Objective key pickup order");
            }
            var d = room.Director;
            Require(d.LiveCap == expected.Director.LiveCap && d.CriticalSeats == expected.Director.CriticalSeats &&
                d.Duel == expected.Director.Duel && d.EvaluationTicks == 15 && d.RefillTicks >= 120 &&
                d.RefillTicks <= 180 && d.BudgetCap == expected.Director.BudgetCap && d.MarkerTicks >= 45 &&
                d.MarkerTicks <= 180 && d.MinDistanceX >= 100 * P && d.MinDistanceX <= 200 * P &&
                d.SafeStartTicks >= (room.RoomId == 9 ? 110 : 30) && d.SafeStartTicks <= 600, "Director");
            var spawns = Index(room.Spawns, s => s.Id, "Spawns", 16);
            var fallback = new List<int>();
            foreach (var slot in spawns.Values)
            {
                Require(anchors.TryGetValue(slot.AnchorId, out var a) && occupied.Add(slot.AnchorId) &&
                    a.Id != drop.Id && Math.Abs(a.Foot.X - room.Door.Foot.X) > 32 * P, "Spawns.AnchorId");
                if (slot.CriticalFallback) fallback.Add(a.Foot.X);
            }
            Require(fallback.Count >= 2 && fallback.Min() <= 160 * P && fallback.Max() >= 480 * P &&
                fallback.Max() - fallback.Min() >= 2 * d.MinDistanceX, "Spawns need separate left/right safe seats");
        }

        static bool BridgeReady(MechanismDef bridge, IEnumerable<MechanismLink> links)
        {
            if (bridge.Travel.X != 0 || bridge.Travel.Y <= 0 || bridge.Travel.Y + bridge.Origin.Y < 0)
                return false;
            var inputs = links.Where(l => l.TargetId == bridge.Id).ToArray();
            bool manual = inputs.Any(l => l.Action == MechanismAction.Lock && l.Priority == CommandPriority.Explicit &&
                l.Sensor is SensorKind.Hit or SensorKind.Interact);
            var plates = inputs.Where(l => l.Priority == CommandPriority.Pressure).GroupBy(l => l.SensorId);
            return manual && plates.Any(g =>
                g.Any(l => l.Sensor == SensorKind.Occupied && l.Action == MechanismAction.Hold) &&
                g.Any(l => l.Sensor == SensorKind.Leave && l.Action == MechanismAction.Release));
        }

        static void Devices(RoomLayout r, Dictionary<int, SurfaceDef> surfaces)
        {
            var devices = Index(r.Mechanisms, d => d.Id, "Mechanisms", 64);
            var links = Index(r.Links, l => l.Id, "Links");
            foreach (var s in surfaces.Values)
                if (s.MechanismId != 0)
                    Require(devices.TryGetValue(s.MechanismId, out var m) && m.SurfaceId == s.Id &&
                        m.Kind is MechanismKind.Bridge or MechanismKind.Brick, $"Surfaces[{s.Id}].MechanismId");
            foreach (var d in devices.Values)
            {
                string p = $"Mechanisms[{d.Id}]";
                Require(d.Kind > MechanismKind.None && d.Kind <= MechanismKind.Winch && Rect(d.Area) &&
                    d.Origin.X >= d.Area.X0 && d.Origin.X < d.Area.X1 && d.Origin.Z >= d.Area.Z0 &&
                    d.Origin.Z < d.Area.Z1 && d.Origin.Y >= -64 * P && d.Origin.Y <= 256 * P &&
                    d.Travel.X >= -640 * P && d.Travel.X <= 640 * P && d.Travel.Z == 0 &&
                    d.Travel.Y >= -256 * P && d.Travel.Y <= 256 * P, p + ".Area/Travel");
                Require(d.SurfaceId == 0 || surfaces.ContainsKey(d.SurfaceId), p + ".SurfaceId");
                int warning = d.Kind switch {
                    MechanismKind.Barrel => 33,
                    MechanismKind.Brazier => 36,
                    MechanismKind.Log => 42,
                    MechanismKind.ArrowWall => 48,
                    MechanismKind.FallingBrick => 54,
                    MechanismKind.FallingFire => 84,
                    _ => 0
                };
                Require(d.WarningTicks >= warning && d.WarningTicks <= 3600 && d.ActiveTicks >= 0 &&
                    d.ActiveTicks <= 3600 && d.CooldownTicks >= 0 && d.CooldownTicks <= 3600 &&
                    d.PeriodTicks >= 0 && d.PeriodTicks <= 3600 &&
                    d.AttackId == (warning == 0 ? 0 : 200 + (int)d.Kind), p + ".Timing/AttackId");
                if (d.Kind is MechanismKind.Brick or MechanismKind.Bridge)
                    Require(d.Enabled && surfaces.TryGetValue(d.SurfaceId, out var s) && s.MechanismId == d.Id &&
                        s.Bounds.Equals(d.Area) && s.TopY == d.Origin.Y &&
                        (d.Kind != MechanismKind.Bridge || BridgeReady(d, links.Values)), p + ".Actuator");
                if (d.Kind is MechanismKind.Log or MechanismKind.ArrowWall) Require(d.Travel.X != 0, p + ".Travel.X");
                if (d.Kind is MechanismKind.FallingBrick or MechanismKind.FallingFire)
                    Require(d.Travel.Y < 0 && r.RoomId != 12, p + ".Travel.Y or duel");
            }
            if (devices.Values.Any(d => d.Kind == MechanismKind.Barrel))
                Require(devices.Values.All(d => d.PeriodTicks == 0) &&
                    links.Values.All(l => l.Sensor is SensorKind.Hit or SensorKind.Interact or SensorKind.Chain ||
                        devices.TryGetValue(l.TargetId, out var target) && target.Kind == MechanismKind.Bridge),
                    "Mechanisms automatic barrel ignition");
            foreach (var l in links.Values)
                Require(devices.ContainsKey(l.SensorId) && devices.ContainsKey(l.TargetId) && l.DelayTicks >= 1 &&
                    l.DelayTicks <= 3600 && l.Sensor <= SensorKind.Chain && l.Action <= MechanismAction.Reset &&
                    l.Priority <= CommandPriority.Explicit, $"Links[{l.Id}]");
        }

        internal static Round2Book Copy(Round2Book b) => new Round2Book {
            Enemies = b.Enemies.ToArray(), Attacks = b.Attacks.ToArray(),
            Chunks = b.Chunks.Select(c => new ChunkLayout {
                ChunkId = c.ChunkId, Width = c.Width, Origin = c.Origin, Left = c.Left, Right = c.Right,
                Surfaces = c.Surfaces.ToArray(), Anchors = c.Anchors.ToArray(), Mechanisms = c.Mechanisms.ToArray(),
                Links = c.Links.ToArray(), Spawns = c.Spawns.ToArray(), Targets = c.Targets.ToArray()
            }).ToArray(),
            Rooms = b.Rooms.Select(r => new RoomLayout {
                RoomId = r.RoomId, MapId = r.MapId, Entry = r.Entry, Door = r.Door, Director = r.Director,
                Objective = r.Objective, Anchors = r.Anchors.ToArray(), Surfaces = r.Surfaces.ToArray(),
                Edges = r.Edges.ToArray(), Mechanisms = r.Mechanisms.ToArray(), Links = r.Links.ToArray(),
                Targets = r.Targets.ToArray(), Spawns = r.Spawns.ToArray(), SafeRoute = r.SafeRoute.ToArray()
            }).ToArray()
        };
    }
}
