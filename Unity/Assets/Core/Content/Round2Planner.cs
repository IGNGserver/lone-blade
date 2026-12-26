using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    public sealed class Round2Plan
    {
        public uint Seed { get; internal set; }
        public int Tier { get; internal set; }
        public int Attempts { get; internal set; }
        public int ShiftPixels { get; internal set; }
        public bool UsedFallback { get; internal set; }
        public string LastFailure { get; internal set; }
        public RoomBlueprint Room { get; internal set; }
    }

    // One planner per run. Only validated immutable blueprints enter the cache.
    // There are eight possible socket offsets, independent of stream draw order.
    public sealed class Round2Planner : IRoomSource
    {
        static readonly int[] Shifts = { 0, -8, -6, -4, -2, 2, 4, 6 };
        readonly Dictionary<int, RoomLayout> rooms;
        readonly Dictionary<int, ChunkLayout> chunks;
        readonly Dictionary<(int, int, int), RoomBlueprint> cache = new Dictionary<(int, int, int), RoomBlueprint>();
        readonly uint seed;
        readonly int tier, mode, cycle;
        readonly MotionSpec playerMotion;

        public Round2Planner(CompiledRules rules, uint seed, int tier = 0, int mode = 0, int cycle = 0)
        {
            if (rules == null || (rules.Revision != GameEntry.Round2Revision && rules.Revision != GameEntry.Round3Revision) ||
                rules.Round2 == null)
                throw new ArgumentException("Revision 3 or 4 required", nameof(rules));
            if (tier < 0 || tier > 2) throw new ArgumentOutOfRangeException(nameof(tier));
            Progression.StartRoom(mode);
            if (cycle < 0 || (mode == 0 && cycle != 0)) throw new ArgumentOutOfRangeException(nameof(cycle));
            this.seed = seed;
            this.tier = tier;
            this.mode = mode;
            this.cycle = cycle;
            playerMotion = rules.Revision == GameEntry.Round3Revision ? MotionSpec.PlayerRound3 : MotionSpec.Player;
            var data = Round2Validation.Copy(rules.Round2);
            rooms = data.Rooms.ToDictionary(r => r.RoomId);
            chunks = data.Chunks.ToDictionary(c => c.ChunkId);
        }

        public RoomBlueprint Open(int roomId) => Plan(seed, roomId).Room;

        // A composition-root replay may veto a candidate with a specific reason
        // (e.g. new dynamic geometry). It cannot bypass validation of the rescue.
        public Round2Plan Plan(uint runSeed, int roomId, Func<RoomBlueprint, string> reject = null)
        {
            if (roomId < Progression.StartRoom(mode) || !rooms.TryGetValue(roomId, out var r))
                throw new ArgumentOutOfRangeException(nameof(roomId));
            var layout = SeedStream.For(runSeed, mode, cycle, roomId, StreamId.Layout);
            int first = roomId == 1 || roomId == 12 ? 0 : layout.Index(Shifts.Length);
            var result = new Round2Plan { Seed = runSeed, Tier = tier };
            for (int i = 0; i < Shifts.Length; i++)
            {
                int shift = Shifts[(first + i) % Shifts.Length];
                result.Attempts++;
                RoomBlueprint b;
                try { b = Candidate(r, shift, false); }
                catch (ArgumentException e) { result.LastFailure = Failure(shift, e.Message); continue; }
                string reason = reject?.Invoke(b);
                if (!string.IsNullOrEmpty(reason)) { result.LastFailure = Failure(shift, reason); continue; }
                result.Room = b;
                result.ShiftPixels = shift;
                return result;
            }
            result.Room = Candidate(r, 0, true);
            result.UsedFallback = true;
            return result;

            string Failure(int shift, string reason) =>
                $"v3 seed={runSeed} tier={tier} room={roomId} map={r.MapId} shift={shift} attempt={result.Attempts}: {reason}";
        }

        RoomBlueprint Candidate(RoomLayout template, int shift, bool rescue)
        {
            int id = template.RoomId;
            var key = (id, shift, rescue ? 1 : 0);
            if (cache.TryGetValue(key, out var cached)) return cached;
            var mid = rescue ? Round2Maps.Rescue(template) : chunks[template.MapId];
            var r = Round2Maps.Join(template, chunks[1], mid, chunks[3], shift, playerMotion);
            if (tier > 0 && id >= 3 && id <= 11)
                r.Director.RefillTicks = Math.Max(120, r.Director.RefillTicks - 15);
            if (tier == 2)
                for (int i = 0; i < r.Mechanisms.Length; i++)
                    if (r.Mechanisms[i].Kind == MechanismKind.FallingFire && r.Mechanisms[i].PeriodTicks == 480)
                        r.Mechanisms[i].PeriodTicks = 420;
            Round2Validation.Room(r);
            return cache[key] = new RoomBlueprint(r);
        }
    }
}
