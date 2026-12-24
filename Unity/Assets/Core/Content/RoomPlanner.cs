using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    public readonly struct Placement
    {
        public readonly int Id, X, Y;
        public Placement(int id, int x, int y) { Id = id; X = x; Y = y; }
    }

    public sealed class RoomPlan
    {
        public const int MarkerTicks = 45, SafeTicks = 30, BreathTicks = 48;
        public const int EntryX = 55, EntryY = 306, GateReach = 32;
        public int RoomId, TemplateId, District, ExitX, Attempts, LiveCap;
        public int FirstWaveDelay, FallInterval;
        public PropKind? FirstWaveDrop;
        // Zero-based wave index. The second brazier is inert throughout the opener.
        public int ActivationWave(int propId) => RoomId == 7 && propId == 22 ? 1 : 0;
        public int MarkerDuration(int wave) => RoomId == 1 && wave == 0 ? 0 : MarkerTicks;
        public bool UsedFallback;
        public string LastFailure;
        public int[] ChunkIds, HazardIds;
        public Placement[] Props, Spawns;
        public int[][] Packets, SpawnIndices;
        public int Total => Packets.Sum(packet => packet.Length);

        // Recheck at materialization. A relocated marker needs a fresh full tell.
        public Placement SafeSpawn(int slot, float playerX)
        {
            if (TrySafeSpawn(slot, playerX, null, out var point)) return point;
            throw new InvalidOperationException("No safe spawn side");
        }

        // Reserve pending markers by slot ID. If all safe slots are taken, keep the
        // next actor in reserve instead of stacking it on another marker.
        public bool TrySafeSpawn(int slot, float playerX, ISet<int> reserved, out Placement point)
        {
            point = Spawns[slot];
            if (Math.Abs(point.X - playerX) >= 100 && reserved?.Contains(point.Id) != true) return true;
            float best = -1;
            foreach (var alternative in Spawns)
            {
                float distance = Math.Abs(alternative.X - playerX);
                if (distance < 100 || distance <= best || reserved?.Contains(alternative.Id) == true) continue;
                best = distance;
                point = alternative;
            }
            return best >= 100;
        }
    }

    public sealed class RoomPlanner
    {
        const int MaxAttempts = 8;
        static readonly int[] Centres = { 160, 280, 400 };
        static readonly int[] Lanes = { 295, 306, 317 };
        readonly Dictionary<int, RoomDef> rooms;
        readonly Dictionary<int, ChunkDef[][]> choices;
        readonly Dictionary<int, RoomDef> open;
        readonly Dictionary<int, EnemyKind> kinds;
        readonly Dictionary<EnemyKind, int> enemyIds;

        public RoomPlanner(CompiledRules rules)
        {
            if (rules.Revision == GameEntry.Round2Revision)
                throw new ArgumentException("Use Round2Planner for Revision 3", nameof(rules));
            rooms = rules.Rooms.Rooms.ToDictionary(r => r.Id);
            var chunks = rules.Rooms.Chunks.ToDictionary(c => c.Id);
            choices = rooms.Values.ToDictionary(r => r.Id, r => r.ChunkIds.Select(id => chunks[id])
                .GroupBy(c => c.Socket).OrderBy(g => g.Key)
                .Select(g => g.OrderBy(c => c.Id).ToArray()).ToArray());
            open = rules.Rooms.FallbackRoomIds.Select(id => rooms[id]).ToDictionary(r => r.District);
            kinds = rules.Enemies.Enemies.ToDictionary(e => e.Id, e => e.Kind);
            enemyIds = kinds.ToDictionary(pair => pair.Value, pair => pair.Key);
        }

        // Contract v0 has no prop table. Tens digit encodes the family, units the instance.
        internal static bool IsProp(int id) => id >= 11 && id <= 39 && id % 10 != 0;

        public static PropKind Kind(int id)
        {
            if (!IsProp(id)) throw new ArgumentOutOfRangeException(nameof(id));
            return (PropKind)(id / 10 - 1);
        }

        public RoomPlan Plan(uint seed, int room, int mode = 0, int cycle = 0, int tier = 0)
        {
            if (tier < 0 || tier > 2) throw new ArgumentOutOfRangeException(nameof(tier));
            if (cycle < 0 || (mode == 0 && cycle != 0)) throw new ArgumentOutOfRangeException(nameof(cycle));
            if (room < Progression.StartRoom(mode) || !rooms.TryGetValue(room, out var template))
                throw new ArgumentOutOfRangeException(nameof(room));
            var layout = SeedStream.For(seed, mode, cycle, room, StreamId.Layout);
            var waves = SeedStream.For(seed, mode, cycle, room, StreamId.Waves);
            var result = new RoomPlan
            {
                RoomId = room, District = template.District, ExitX = room >= 9 ? 516 : 587,
                LiveCap = template.District == 1 ? 3 : 4,
                FirstWaveDrop = room switch
                {
                    2 or 8 => PropKind.Medicine, 5 or 10 => PropKind.Ammo, _ => null
                },
                Packets = Packets(template, ref waves, tier, cycle)
            };
            for (int i = 1; i <= MaxAttempts; i++)
            {
                result.Attempts = i;
                string failure = Place(result, template, ref layout);
                if (failure == null) break;
                result.LastFailure = failure;
                if (!template.Fixed && i < MaxAttempts) continue;
                result.UsedFallback = true;
                string error = Place(result, open[template.District], ref layout);
                if (error != null) throw new InvalidOperationException("Invalid open preset: " + error);
                break;
            }
            if (Array.IndexOf(result.HazardIds, CampaignRules.FallingFire) >= 0)
            {
                result.FallInterval = tier == 2 ? 420 : 480;
                if (room == 9) result.FirstWaveDelay = CampaignRules.FirstFallTicks + CampaignRules.FallLockTicks;
            }
            AssignSpawns(result, ref waves);
            return result;
        }

        // Each entry addresses Spawns by index, including any reserves after the live cap.
        static void AssignSpawns(RoomPlan plan, ref SeedStream random)
        {
            int n = plan.Spawns.Length;
            plan.SpawnIndices = new int[plan.Packets.Length][];
            for (int wave = 0; wave < plan.Packets.Length; wave++)
            {
                var indices = new int[plan.Packets[wave].Length];
                int start = plan.RoomId == 1 ? 1 : random.Index(n);
                for (int j = 0; j < indices.Length; j++) indices[j] = (start + j) % n;
                if (plan.RoomId == 1 && wave == 0)
                    indices[0] = Array.FindIndex(plan.Spawns, p => p.X == 315);
                if (plan.RoomId == 12)
                    indices[0] = Array.FindIndex(plan.Spawns, p => p.X == 465);
                if (plan.RoomId == 4 && wave == plan.Packets.Length - 1)
                {
                    indices[0] = Array.FindLastIndex(plan.Spawns, p => p.X < 220);
                    indices[1] = Array.FindIndex(plan.Spawns, p => p.X > 400);
                    int next = 0;
                    for (int j = 2; j < indices.Length; j++)
                    {
                        while (next < n && (next == indices[0] || next == indices[1])) next++;
                        indices[j] = next++ % n;
                    }
                }
                plan.SpawnIndices[wave] = indices;
            }
        }

        string Place(RoomPlan plan, RoomDef template, ref SeedStream random)
        {
            var props = new List<Placement>();
            var spawns = new List<Placement>();
            plan.TemplateId = template.TemplateId;
            plan.HazardIds = template.HazardIds.ToArray();
            plan.ChunkIds = new int[3];
            foreach (var group in choices[template.Id])
            {
                var chunk = group[random.Index(group.Length)];
                int index = chunk.Socket - 1;
                int x = Centres[index];
                plan.ChunkIds[index] = chunk.Id;
                if (chunk.PropIds.Length > 1) return "socket occupied twice";
                foreach (int id in chunk.PropIds)
                {
                    int y = template.Fixed || plan.RoomId == 2 ? Lanes[0] : Lanes[random.Index(3)];
                    if (x - 16 <= 105 || x + 16 >= 470) return "reserved band";
                    props.Add(new Placement(id, x, y));
                }

                // Two opposite slot offsets leave the expanded obstacle clear even at Y=306.
                int side = index == 0 ? -1 : 1;
                if (index == 1 && !template.Fixed && random.Index(2) == 0) side = -1;
                foreach (int id in chunk.SpawnSlotIds.OrderBy(n => n))
                {
                    var point = new Placement(id, x + side * 36, side > 0 ? 295 : 317);
                    if (index == 1 && side == 1 && plan.RoomId == 1) point = new Placement(id, 315, 306);
                    if (index == 2 && side == 1 && plan.RoomId == 12) point = new Placement(id, 465, 306);
                    spawns.Add(point);
                    side *= -1;
                }
            }

            if (props.Select(p => p.Id).Distinct().Count() != props.Count) return "duplicate prop";
            if (props.Count(p => Kind(p.Id) == PropKind.Barrel) > 2) return "barrel cap";
            if (spawns.Select(p => p.Id).Distinct().Count() != spawns.Count ||
                !spawns.Any(p => p.X < 220) || !spawns.Any(p => p.X > 340) ||
                spawns.Max(p => p.X) - spawns.Min(p => p.X) < 200) return "spawn sides";
            // Even the outermost 60px blast and 64px burn cannot reach the entry wait point.
            if (props.Any(p => p.X - 64 <= 55 || p.X + 64 >= 470)) return "hazard escape";
            var wood = props.Where(p => Kind(p.Id) == PropKind.Wood).ToArray();
            if (wood.Length > 2) return "wood cap";
            if (!Connected(wood, RoomPlan.EntryX, plan.ExitX)) return "blocked route";
            plan.Props = props.ToArray();
            plan.Spawns = spawns.ToArray();
            return null;
        }

        // Include both exact endpoints even on a partial final grid step. Test swept
        // horizontal and vertical segments against half-open expanded 44x12 boxes.
        public static bool Connected(Placement[] wood, int fromX = 25, int toX = 615, int fromY = 306)
        {
            int startRow = Array.IndexOf(Lanes, fromY);
            if (startRow == -1) throw new ArgumentOutOfRangeException(nameof(fromY));
            int step = Math.Sign(toX - fromX);
            int distance = Math.Abs(toX - fromX);
            int columns = (distance + 3) / 4 + 1;
            var seen = new bool[columns * 3];
            var queue = new Queue<int>();
            int X(int col) => fromX + step * Math.Min(4 * col, distance);

            void Visit(int x, int y, int col, int row)
            {
                if (col < 0 || col >= columns || row < 0 || row >= 3) return;
                int node = row * columns + col;
                if (seen[node]) return;
                int nx = X(col), ny = Lanes[row];
                foreach (var w in wood)
                    if (Math.Max(x, nx) >= w.X - 22 && Math.Min(x, nx) < w.X + 22 &&
                        Math.Max(y, ny) >= w.Y - 6 && Math.Min(y, ny) < w.Y + 6) return;
                seen[node] = true;
                queue.Enqueue(node);
            }

            Visit(fromX, fromY, 0, startRow);
            while (queue.Count != 0)
            {
                int node = queue.Dequeue();
                int col = node % columns, row = node / columns;
                if (col == columns - 1 && row == 1) return true;
                int x = X(col), y = Lanes[row];
                Visit(x, y, col + 1, row);
                Visit(x, y, col - 1, row);
                Visit(x, y, col, row - 1);
                Visit(x, y, col, row + 1);
            }
            return false;
        }

        int[][] Packets(RoomDef room, ref SeedStream random, int tier, int cycle)
        {
            int[] ids = room.Packets;
            if (room.Id == 1) return new[] { new[] { ids[0] }, new[] { ids[1] }, new[] { ids[2], ids[3] } };
            if (room.Id == 12) return new[] { ids.ToArray() };
            var roster = ids.ToList();
            var result = new List<int[]>();
            int[] finale = null;
            if (room.Id == 5 || room.Id == 8)
            {
                int count = room.Id == 5 ? 1 : 2;
                var shields = roster.Where(id => kinds[id] == EnemyKind.Shield).Take(count).ToArray();
                foreach (int shield in shields) roster.Remove(shield);
                if (room.Id == 5) result.Add(shields);
                else finale = shields;
            }
            if (room.Id == 11)
            {
                result.Add(roster.GetRange(0, 3).ToArray());
                roster.RemoveRange(0, 3);
            }
            int first = result.Count;
            while (roster.Count > 0)
            {
                int size = roster.Count == 4 ? 4 : Math.Min(3, roster.Count);
                result.Add(roster.GetRange(0, size).ToArray());
                roster.RemoveRange(0, size);
            }
            // The open district preset in room 5 fixes its layout, not the groups after its opener.
            for (int i = result.Count - 1; i > first; --i)
            {
                int j = first + random.Index(i - first + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }
            if (finale != null) result.Add(finale);
            // Extra actors are queued behind the authored finale, never a new wave.
            int last = result.Count - 1;
            var tail = result[last].ToList();
            if (tier >= 1 && room.Id >= 3) tail.Add(enemyIds[EnemyKind.Axe]);
            for (int i = 0; i < Math.Min(3, cycle); i++) tail.Add(enemyIds[EnemyKind.Gunner]);
            result[last] = tail.ToArray();
            return result.ToArray();
        }
    }
}
