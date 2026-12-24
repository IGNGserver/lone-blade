using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        sealed class Director
        {
            public readonly SpawnIntent[] Queue = new SpawnIntent[MaxEnemies];
            public readonly int[] LastUse;
            public readonly Func<int, int> Draw;
            public readonly EnemyKind[] Roster;
            public int Count, Points, RefillAt, Next, Rest, LastSide, CriticalSince;
            public bool Introduced;
            public int Retire;

            public Director(Round2Setup setup, RoomBlueprint map, int start)
            {
                Draw = setup.DirectorStream(map.RoomId);
                Roster = setup.Roster(map.RoomId);
                LastUse = new int[map.Spawns.Count];
                Points = Math.Min(3, map.Director.BudgetCap);
                Next = start + map.Director.SafeStartTicks;
                RefillAt = Next + map.Director.RefillTicks;
                CriticalSince = Next;
            }

            public void Remove(int index)
            {
                Count--;
                for (int j = index; j < Count; j++) Queue[j] = Queue[j + 1];
            }
        }

        Director director;
        void BeginDirector()
        {
            director = new Director(round2, map, tick);
            if (map.Director.CriticalSeats == 0) return;
            int left = int.MaxValue, right = int.MinValue;
            for (int i = 0; i < map.Spawns.Count; i++)
            {
                var slot = map.Spawns[i];
                if (!slot.CriticalFallback || !Connected(slot.AnchorId, map.Objective.CriticalEnemyId)) continue;
                var at = AnchorAt(slot.AnchorId);
                if (!Supported(at)) continue;
                left = Math.Min(left, at.Foot.X);
                right = Math.Max(right, at.Foot.X);
            }
            if ((long)right - left < 2 * Math.Max(100 * P, map.Director.MinDistanceX))
                throw new ArgumentException($"Room {room.Id} requires two reachable critical spawn slots");
        }
        void StopDirector() => director.Count = 0;
        void PublishSpawns()
        {
            view.SpawnCount = director.Count;
            Array.Copy(director.Queue, view.Spawns, director.Count);
        }

        void Breathe(int duration)
        {
            director.Rest = Math.Max(director.Rest, tick + duration);
            // Withdraw ordinary intents, never a published attack. Rebooking
            // after the rest always starts a new, full marker.
            for (int i = director.Count - 1; i >= 0; i--)
            {
                var m = director.Queue[i];
                if (m.Priority == SpawnPriority.Ordinary) Refund(i);
            }
        }

        void Refund(int index)
        {
            int enemyId = director.Queue[index].EnemyId;
            director.Points = Math.Min(map.Director.BudgetCap,
                director.Points + round2.Cost(Enemy(enemyId).Kind));
            director.Remove(index);
        }

        int LiveCap => Math.Min(MaxEnemies, map.Director.LiveCap);

        int LandingX(in TickInput input)
        {
            if (player.Body.SupportId != 0 && player.Body.SlideTicks == 0) return player.Foot.X;
            var b = player.Body;
            var memory = player.Memory;
            var intent = new TickInput { X = input.X, Y = input.Y, JumpHeld = input.JumpHeld };
            ResetForecast();
            for (int i = 1; i <= 72; i++)
            {
                var snapshot = Forecast(i);
                var result = locomotion.Step(player.Spec, b, intent, snapshot, ref memory, out _, devices.InMud(b));
                b = result.Body;
                if ((result.Contacts & Contacts.OutOfBounds) != 0) return b.SafeAnchor.Foot.X;
                if (b.SupportId != 0 && b.SlideTicks == 0) break;
            }
            return b.Foot.X;
        }

        static bool Overlap(WorldPoint a, WorldPoint b, int horizontal) =>
            Math.Abs(a.X - b.X) < horizontal * P && Math.Abs(a.Z - b.Z) < 8 * P &&
            Math.Abs(a.Y - b.Y) < 42 * P;

        bool SafeSlot(int index, int landing, int skip, bool critical, int enemyId)
        {
            var slot = map.Spawns[index];
            if (critical && !slot.CriticalFallback) return false;
            var a = AnchorAt(slot.AnchorId);
            var p = a.Foot;
            int margin = Math.Max(100 * P, map.Director.MinDistanceX);
            if (Math.Abs(player.Foot.X - p.X) < margin || Math.Abs(landing - p.X) < margin ||
                Math.Abs(map.Door.Foot.X - p.X) <= 32 * P || !Supported(a) || !Connected(a.Id, enemyId)) return false;
            foreach (var e in enemies) if (e.Hp > 0 && Overlap(p, e.Foot, 32)) return false;
            for (int i = 0; i < director.Count; i++)
                if (i != skip && Overlap(p, director.Queue[i].Foot, 32)) return false;
            foreach (var g in goals)
                if (!g.Done && g.Entity.Kind != EntityKind.Actor && Overlap(p, g.At.Foot, 24)) return false;
            for (int i = 0; i < map.Mechanisms.Count; i++)
            {
                var m = map.Mechanisms[i];
                if (m.Kind == MechanismKind.Lever && Overlap(p, m.Origin, 24)) return false;
            }
            return !DangerAt(p, map.Director.MarkerTicks + 30);
        }

        bool ReserveWorld(int enemyId, SpawnPriority priority, int landing, int skip = -1)
        {
            int best = -1, score = int.MinValue;
            for (int i = 0; i < map.Spawns.Count; i++)
            {
                if (!SafeSlot(i, landing, skip, priority != SpawnPriority.Ordinary, enemyId)) continue;
                var slot = map.Spawns[i];
                var p = AnchorAt(slot.AnchorId).Foot;
                int side = Math.Sign(p.X - player.Foot.X);
                int value = Math.Min(Math.Abs(p.X - player.Foot.X), Math.Abs(p.X - landing)) / P;
                if (director.LastUse[i] > 0) value -= Math.Max(0, 180 - (tick - director.LastUse[i]));
                if (side != director.LastSide) value += 40;
                var kind = Enemy(enemyId).Kind;
                if (p.Y > 0 && (kind == EnemyKind.Gunner || kind == EnemyKind.Thrower)) value += 96;
                if (value < score || value == score && slot.Id > map.Spawns[best].Id) continue;
                best = i;
                score = value;
            }
            if (best < 0) return false;
            var chosen = map.Spawns[best];
            var foot = AnchorAt(chosen.AnchorId).Foot;
            director.LastUse[best] = tick;
            director.LastSide = Math.Sign(foot.X - player.Foot.X);
            int seat = skip >= 0 ? skip : director.Count++;
            director.Queue[seat] = new SpawnIntent { ReservationId = Activation(), Priority = priority,
                EnemyId = enemyId, SlotId = chosen.Id, WarningTick = tick, Foot = foot,
                DueTick = tick + Math.Max(45, map.Director.MarkerTicks) };
            return true;
        }

        int UpdateReservations(in TickInput input, Span<SpawnIntent> ready)
        {
            int count = 0;
            int landing = 0;
            for (int i = 0; i < director.Count && count < ready.Length;)
            {
                var m = director.Queue[i];
                if (m.DueTick > tick) { i++; continue; }
                if (landing == 0) landing = LandingX(input);
                int slot = 0;
                while (map.Spawns[slot].Id != m.SlotId) slot++;
                if (enemies.Count + count >= LiveCap ||
                    !SafeSlot(slot, landing, i, m.Priority != SpawnPriority.Ordinary, m.EnemyId))
                {
                    if (ReserveWorld(m.EnemyId, m.Priority, landing, i)) i++;
                    else if (m.Priority == SpawnPriority.Ordinary) Refund(i);
                    else director.Remove(i);
                    continue;
                }
                director.Remove(i);
                ready[count++] = m;
                if (m.Priority == SpawnPriority.Ordinary) director.Introduced = true;
            }
            return count;
        }

        bool WaitingForCritical()
        {
            if (map.Director.CriticalSeats == 0 || objective.Critical.Id != 0) return false;
            for (int i = 0; i < director.Count; i++)
                if (director.Queue[i].Priority != SpawnPriority.Ordinary) return false;
            return true;
        }

        void RecoverSeat()
        {
            // A stale ordinary seat can be released, never count it as a kill.
            // Do not erase a tell or a projectile to make space.
            if (tick - director.CriticalSince < 120) return;
            for (int i = director.Count - 1; i >= 0; i--)
                if (director.Queue[i].Priority == SpawnPriority.Ordinary) { Refund(i); return; }
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e.Critical || e.Booking != 0) continue;
                director.Retire = e.Id;
                return;
            }
        }

        void ProposeSpawns(in TickInput input)
        {
            var settings = map.Director;
            if (tick < director.Rest || RoomTicks % settings.EvaluationTicks != 0 || tick < director.Next) return;
            int seats = enemies.Count + director.Count;
            if (WaitingForCritical())
            {
                if (seats >= LiveCap || !ReserveWorld(map.Objective.CriticalEnemyId, settings.Duel ?
                    SpawnPriority.Boss : SpawnPriority.Critical, LandingX(input))) RecoverSeat();
                return;
            }
            if (settings.Duel) return;
            if (seats >= LiveCap)
            {
                director.Points = Math.Min(1, director.Points);
                director.RefillAt = tick + settings.RefillTicks;
                return;
            }
            if (tick >= director.RefillAt)
            {
                director.Points = Math.Min(settings.BudgetCap, director.Points + 1);
                director.RefillAt = tick + settings.RefillTicks;
            }
            if (seats == 0) director.Points = Math.Max(1, director.Points);
            int ranged = 0, throwers = 0;
            void Include(EnemyKind kind)
            {
                if (kind == EnemyKind.Gunner || kind == EnemyKind.Thrower) ranged++;
                if (kind == EnemyKind.Thrower) throwers++;
            }
            foreach (var e in enemies) Include(e.Def.Kind);
            for (int i = 0; i < director.Count; i++)
            {
                if (!director.Introduced && director.Queue[i].Priority == SpawnPriority.Ordinary) return;
                Include(Enemy(director.Queue[i].EnemyId).Kind);
            }
            int n = director.Roster.Length;
            int first = director.Introduced ? director.Draw(n) : 0;
            for (int k = 0; k < (director.Introduced ? n : 1); k++)
            {
                var kind = director.Roster[(first + k) % n];
                if (kind == EnemyKind.Thrower && throwers > 0 ||
                    (kind == EnemyKind.Gunner || kind == EnemyKind.Thrower) && ranged >= 2) continue;
                int cost = round2.Cost(kind);
                if (cost > director.Points) continue;
                foreach (var def in rules.Enemies.Enemies)
                    if (def.Kind == kind && ReserveWorld(def.Id, SpawnPriority.Ordinary, LandingX(input)))
                    {
                        director.Points -= cost;
                        director.Next = tick + 60;
                        return;
                    }
                return;
            }
        }
    }
}
