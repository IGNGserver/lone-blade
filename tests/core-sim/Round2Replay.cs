#if M4M5_INTEGRATION
using System;
using System.Diagnostics;
using Westward.Contracts;
using Westward.Content;
using Westward.Sim;

static partial class Round2Checks
{
    sealed class ReplayRooms : IRoomSource
    {
        readonly Round2Planner planner;
        public uint Seed;
        public ReplayRooms(int tier) { planner = new Round2Planner(rules, 1, tier); }
        public RoomBlueprint Open(int roomId) => planner.Plan(Seed, roomId).Room;
    }

    static ulong Summary(CombatSim s)
    {
        ulong value = 14695981039346656037UL;
        void Add(int n) => value = unchecked((value ^ (uint)n) * 1099511628211UL);
        void Position(WorldPoint p) { Add(p.X); Add(p.Z); Add(p.Y); }
        var f = s.Frame;
        var w = f.World;
        Add(f.Tick); Add((int)f.Phase); Add(f.Kills); Add(s.Ammo); Add(s.CooldownTicks);
        Add(s.CounterTicks); Add(s.ReloadTicks); Add(s.Seals); Add((int)w.Defenses);
        Add(w.TopologyVersion); Add(w.Objective.Done); Add((int)w.Objective.Flags);
        Add(w.Objective.RemainingTicks); Add(w.Objective.Critical.Id); Add(w.Interaction.Sequence);
        Add(w.Aim.Target.Id); Add((int)w.Aim.Mode); Position(w.Aim.Impact); Add(w.Aim.BlockedBy.Id);
        for (int i = 0; i < f.ActorCount; i++)
        {
            var a = f.Actors[i];
            Add(a.Id); Add((int)a.Hp); Add(a.Facing); Add((int)a.Pose); Add(a.Flags);
        }
        for (int i = 0; i < w.BodyCount; i++)
        {
            var b = w.Bodies[i];
            Add((int)b.Entity.Kind); Add(b.Entity.Id); Position(b.Foot); Add(b.SupportId); Add(b.Height);
        }
        for (int i = 0; i < w.SurfaceCount; i++)
        {
            var m = w.Surfaces[i];
            Add(m.Definition.Id); Position(m.Offset); Add(m.Enabled ? 1 : 0);
        }
        for (int i = 0; i < w.MechanismCount; i++)
        {
            var d = w.Mechanisms[i];
            Add(d.ActivationId); Add((int)d.Phase); Add(d.RemainingTicks); Position(d.Position);
        }
        for (int i = 0; i < w.SpawnCount; i++)
        {
            var m = w.Spawns[i];
            Add(m.ReservationId); Add(m.SlotId); Add(m.EnemyId); Add(m.DueTick); Position(m.Foot);
        }
        for (int i = 0; i < w.ThreatCount; i++)
        {
            var t = w.Threats[i];
            Add(t.ActivationId); Add(t.AttackId); Add(t.StartTick); Add(t.EndTick);
            Position(t.Path.Start); Position(t.Path.End); Add(t.Bounds.Z0); Add(t.MinY); Add(t.MaxY);
        }
        for (int i = 0; i < w.ProjectileCount; i++) Position(w.Projectiles[i].Position);
        for (int i = 0; i < s.Events.Count; i++)
        {
            var e = s.Events[i];
            Add(e.Seq); Add(e.Tick); Add((int)e.Kind); Add(e.A); Add(e.B); Add(e.C); Add(e.Value); Add(e.Flags);
        }
        return value;
    }

    static void Replay()
    {
        var sources = new[] { new ReplayRooms(0), new ReplayRooms(1), new ReplayRooms(2) };
        const int length = 240;
        var trace = new ulong[length + 1];
        ulong total = 0;
        for (int seed = 1; seed <= 1000; seed++)
        {
            int tier = seed / 12 % 3, room = 1 + seed % 12;
            var source = sources[tier];
            source.Seed = (uint)seed;
            foreach (int rate in new[] { 60, 30, 120 })
            {
                var s = New(tier, seed, 1, source);
                if (room != 1) s.Arena(room, false);
                void Compare()
                {
                    int tick = s.Frame.Tick;
                    ulong state = Summary(s);
                    if (rate == 60) { trace[tick] = state; total = unchecked(total * 31 + state); }
                    else if (trace[tick] != state) throw new Exception($"Replay {rate} Hz diverged at {Where(s)}");
                    s.ClearEvents();
                }
                TickInput Next(int t)
                {
                    Compare();
                    return new TickInput {
                        X = t <= 114 || t > 195 ? 1 : -1, Y = (t / 45 + seed) % 3 - 1, AimX = 1,
                        FireHeld = (t + seed) % 7 <= 1, JumpPressed = t == 70 || t == 190,
                        JumpHeld = t >= 70 && t < 107, SlidePressed = t == 134,
                        UsePressed = t == 55, UseReleased = t == 56
                    };
                }
                for (int frame = 0; frame < length * rate / 60; frame++) s.Advance(1d / rate, Next);
                Compare();
                Check(s.Frame.Tick == length, "clock replay");
            }
        }
        Console.WriteLine($"PASS V3 1000 representative rooms x {length} ticks at 30/60/120 Hz digest={total:X16}");
    }

    static void Reinforcements()
    {
        var s = Arena(10, false);
        s.Stand(210);
        s.SuppressDamage();
        int kills = 0, lastId = 1, lastMark = 0, arrivals = 0, supplies = 0;
        for (int tick = 1; tick <= 36000; tick++)
        {
            var f = s.Frame;
            int closest = 0;
            for (int i = 1; i < f.ActorCount; i++)
                if (closest == 0 || Math.Abs(f.Actors[i].X - 210) < Math.Abs(f.Actors[closest].X - 210))
                    closest = i;
            s.Step(closest == 0 ? default : Point(f.World.Bodies[closest]));
            for (int i = 1; i < f.ActorCount; i++)
            {
                if (f.Actors[i].Id <= lastId) continue;
                Check(Math.Abs(f.Actors[i].X - f.Actors[0].X) >= 100, "point blank arrival");
                arrivals++;
                lastId = f.Actors[i].Id;
            }
            for (int i = 0; i < f.World.SpawnCount; i++)
            {
                var m = f.World.Spawns[i];
                if (m.WarningTick != tick) continue;
                Check(m.ReservationId > lastMark && m.DueTick - tick >= 45, "activation or warning reused");
                lastMark = m.ReservationId;
            }
            for (int i = 0; i < s.Events.Count; i++)
                if (s.Events[i].Kind == SimEventKind.ReloadDone && s.Events[i].TargetKind == EntityKind.Pickup)
                    supplies++;
            if (tick % 6000 == 0)
            {
                Check(f.Kills > kills && s.Seals == 0 && supplies <= 1, "director stopped or farmable");
                kills = f.Kills;
            }
            s.ClearEvents();
        }
        Check(kills > 50 && arrivals >= kills && s.Supplied == 1, "continuous replenishment");
        Console.WriteLine($"PASS V3 36000 turnover ticks arrivals={arrivals} kills={kills} one supply, zero seals");
    }

    static void Pressure()
    {
        var s = Arena(10, false);
        s.Stand(238);
        s.SuppressDamage();
        int actors = 0, markers = 0, threats = 0, shots = 0, locks = 0, maxEvents = 0;
        long first = 0, last = 0;
        var w = s.Frame.World;
        var watch = Stopwatch.StartNew();
        for (int t = 1; t <= 37800; t++)
        {
            s.Step(default);
            actors = Math.Max(actors, s.Frame.RemainingEnemies);
            markers = Math.Max(markers, w.SpawnCount);
            threats = Math.Max(threats, w.ThreatCount);
            shots = Math.Max(shots, w.ProjectileCount);
            int ranged = 0, lobs = 0;
            void Add(int id) { if (id == 1 || id == 6) ranged++; if (id == 6) lobs++; }
            for (int i = 1; i < s.Frame.ActorCount; i++) Add(s.EnemyId(s.Frame.Actors[i].Id));
            for (int i = 0; i < w.SpawnCount; i++) Add(w.Spawns[i].EnemyId);
            for (int i = 0; i < w.ThreatCount; i++)
                if (w.Threats[i].LockTick == t && w.Threats[i].Source.Kind == EntityKind.Actor) locks++;
            Check(ranged <= 2 && lobs <= 1 && s.Frame.RemainingEnemies + w.SpawnCount <= 4 &&
                s.Budget <= 4 && s.Frame.Phase == RunPhase.Combat && s.Seals == 0, "sustained pressure");
            maxEvents = Math.Max(maxEvents, s.Events.Count);
            s.ClearEvents();
            if (t == 1800) first = GC.GetAllocatedBytesForCurrentThread();
            if (t == 19800) last = GC.GetAllocatedBytesForCurrentThread();
        }
        long end = GC.GetAllocatedBytesForCurrentThread();
        Check(actors == 4 && markers > 0 && threats <= 12 && shots <= 8 && maxEvents < 32 &&
            locks > 100 && s.Events.Count == 0, $"peaks {actors}/{markers}/{threats}/{shots} attacks={locks}");
        Console.WriteLine($"PASS V3 36000 pressure ticks after warmup, actors={actors} markers={markers} " +
            $"threats={threats} projectiles={shots} locks={locks} events/tick<={maxEvents} " +
            $"alloc bytes by half={last-first}/{end-last} elapsed={watch.ElapsedMilliseconds}ms");
    }
}
#endif
