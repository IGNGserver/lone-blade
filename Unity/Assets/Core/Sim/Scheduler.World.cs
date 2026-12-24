using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public enum BookingRefusal : byte { None, Capacity, Spacing, Concurrent, NoEscape, Horizon }

    public sealed partial class CombatSim
    {
        struct Booking
        {
            public Threat Lock, Now;
            public Actor Owner;
            public AttackDef Move;
            public bool Released, Completed, WalkExit;
            public int Departed;
            public bool Direct => Owner != null && Lock.Shape != ShapeKind.FallingColumn;
        }

        Booking[] books;
        int booked;
        Threat[] proposals;
        int proposalCount;
        MechanismCommand[] commands;
        int commandCount;
        int[] retryAt;
        bool[] suppressed;
        SurfaceState[] forecast;
        MechanismView[] currentDevices;
        public BookingRefusal LastRefusal { get; private set; }
        public int Refusals { get; private set; }

        void BeginBookings()
        {
            books = new Booking[MaxThreats];
            booked = commandCount = 0;
            proposals = new Threat[devices.Count];
            commands = new MechanismCommand[devices.Count];
            suppressed = new bool[devices.Count];
            retryAt = new int[devices.Count];
            currentDevices = new MechanismView[devices.Count];
            forecast = new SurfaceState[map.Surfaces.Count];
            BeginContacts();
        }

        void ClearBookings()
        {
            booked = view.ThreatCount = view.ProjectileCount = commandCount = 0;
            Array.Clear(retryAt, 0, retryAt.Length);
            Array.Clear(suppressed, 0, suppressed.Length);
        }

        static bool Projectile(in Threat t) => t.Path.Kind != TrajectoryKind.Stationary;

        void QueueDevice(EntityRef device, MechanismAction action, int due)
        {
            int id = Activation();
            commands[commandCount++] = new MechanismCommand { ActivationId = id, CauseId = id,
                Source = device, Target = device, Instigator = device, EffectiveTick = due,
                Action = action, Priority = CommandPriority.Explicit };
        }

        void BeginMechanismTick()
        {
            int keep = 0;
            for (int i = 0; i < booked; i++)
            {
                var b = books[i];
                if (b.Completed || b.Lock.EndTick <= tick) continue;
                books[keep++] = b;
            }
            booked = keep;
            for (int i = 0; i < retryAt.Length; i++)
            {
                suppressed[i] = false;
                if (retryAt[i] != tick) continue;
                QueueDevice(view.Mechanisms[i].Entity, MechanismAction.Activate, tick);
                retryAt[i] = 0;
            }
            devices.Advance(tick, commands.AsSpan(0, commandCount), Occupants());
            commandCount = 0;
            proposalCount = devices.Collect(World, default, proposals);
            for (int i = 0; i < devices.Count; i++) currentDevices[i] = devices.View(i, out _);
            // A manual stop can revoke a device. Surviving warnings retain
            // their original timing, active projectiles get M3's exact slice.
            keep = 0;
            for (int i = 0; i < booked; i++)
            {
                var b = books[i];
                if (b.Owner == null)
                {
                    int j = 0;
                    while (j < proposalCount && proposals[j].ActivationId != b.Lock.ActivationId) j++;
                    if (j == proposalCount) continue;
                    b.Now = proposals[j];
                }
                books[keep++] = b;
            }
            booked = keep;
        }

        void AdmitMechanisms()
        {
            for (int j = 0; j < proposalCount; j++)
            {
                var t = proposals[j];
                if (t.LockTick != tick) continue;
                bool manual = Same(t.Instigator, player.Entity) &&
                    (t.Shape == ShapeKind.Barrel || t.Shape == ShapeKind.Brazier);
                if (CanBook(t, false, manual))
                {
                    books[booked++] = new Booking { Lock = t, Now = t };
                    continue;
                }
                // Release only a NEW proposal, before making its warning
                // visible. A deferred activation gets a fresh ID and full tell.
                for (int i = 0; i < devices.Count; i++)
                {
                    if (currentDevices[i].Entity.Id != t.Source.Id) continue;
                    suppressed[i] = true;
                    QueueDevice(t.Source, MechanismAction.Release, tick + 1);
                    retryAt[i] = tick + 15;
                    break;
                }
            }
        }

        bool Refuse(BookingRefusal reason)
        {
            LastRefusal = reason;
            Refusals++;
            return false;
        }

        bool CanBook(in Threat candidate, bool direct, bool manual = false)
        {
            int locks = 0, flying = 0;
            if (booked >= MaxThreats) return Refuse(BookingRefusal.Capacity);
            if (!manual && candidate.StartTick - lastImpact < 24) return Refuse(BookingRefusal.Spacing);
            for (int i = 0; i < booked; i++)
            {
                ref readonly var b = ref books[i];
                if (b.Completed) continue;
                if (b.Direct && !b.Released) locks++;
                if (Projectile(b.Lock)) flying++;
                if (!manual && Math.Abs(b.Lock.StartTick - candidate.StartTick) < 24)
                    return Refuse(BookingRefusal.Spacing);
            }
            if (direct && locks >= (room.Id <= 2 ? 1 : 2)) return Refuse(BookingRefusal.Concurrent);
            if (Projectile(candidate) && flying >= MaxProjectiles) return Refuse(BookingRefusal.Capacity);
            return manual || Escape(candidate);
        }

        // Warning paths for moving devices describe the entire trip. At impact
        // the M1 query takes one relative segment, except for true ballistics.
        static WorldPoint Along(WorldPoint a, WorldPoint b, int n, int total) => new WorldPoint {
            X = a.X + (int)((long)(b.X - a.X) * n / total),
            Z = a.Z + (int)((long)(b.Z - a.Z) * n / total),
            Y = a.Y + (int)((long)(b.Y - a.Y) * n / total)
        };

        static Threat Slice(Threat t, int at)
        {
            int total = t.EndTick - t.StartTick;
            if (total <= 1 || t.Path.Kind == TrajectoryKind.Stationary || t.Path.Kind == TrajectoryKind.Ballistic) return t;
            int n = at - t.StartTick;
            var origin = t.Path.Start;
            t.Path.Start = Along(origin, t.Path.End, n, total);
            t.Path.End = Along(origin, t.Path.End, n + 1, total);
            int dx = t.Path.Start.X - origin.X, dz = t.Path.Start.Z - origin.Z, dy = t.Path.Start.Y - origin.Y;
            t.Bounds.X0 += dx;
            t.Bounds.X1 += dx;
            t.Bounds.Z0 += dz;
            t.Bounds.Z1 += dz;
            t.MinY += dy;
            t.MaxY += dy;
            return t;
        }

        void ResetForecast() => World.Surfaces.CopyTo(forecast);

        CollisionSnapshot Forecast(int offset)
        {
            for (int i = 0; i < forecast.Length; i++)
            {
                ref var s = ref forecast[i];
                s.PreviousOffset = s.Offset;
                if (s.Definition.MechanismId == 0) continue;
                for (int j = 0; j < currentDevices.Length; j++)
                {
                    var d = currentDevices[j];
                    if (d.Entity.Id != s.Definition.MechanismId) continue;
                    var def = DeviceDef(d.Entity.Id);
                    if (d.Kind == MechanismKind.Brick)
                    {
                        int life = d.RemainingTicks + (d.Phase == MechanismPhase.Warning ?
                            (def.ActiveTicks > 0 ? def.ActiveTicks : 15) : 0);
                        if ((d.Phase == MechanismPhase.Warning || d.Phase == MechanismPhase.Active)
                            && offset >= life) s.Enabled = false;
                    }
                    if (d.Kind != MechanismKind.Bridge) break;
                    int ticks = def.ActiveTicks > 0 ? def.ActiveTicks : 60;
                    int progress = d.Phase switch {
                        MechanismPhase.Active => ticks - d.RemainingTicks + offset,
                        MechanismPhase.Returning => d.RemainingTicks - offset,
                        MechanismPhase.Held when d.RemainingTicks > 0 => ticks - Math.Max(0, offset - d.RemainingTicks + 1),
                        _ => -1
                    };
                    if (progress != -1 || d.Phase == MechanismPhase.Returning)
                        s.Offset = Along(default, def.Travel, Math.Clamp(progress, 0, ticks), ticks);
                    break;
                }
            }
            return new CollisionSnapshot(tick + offset, devices.TopologyVersion, forecast);
        }

        MechanismDef DeviceDef(int id)
        {
            for (int i = 0; i < map.Mechanisms.Count; i++)
                if (map.Mechanisms[i].Id == id) return map.Mechanisms[i];
            throw new ArgumentException(nameof(id));
        }

        bool DangerAt(WorldPoint p, int duration)
        {
            for (int i = 0; i < booked; i++)
            {
                var t = books[i].Lock;
                if (t.StartTick > tick + duration || books[i].Completed) continue;
                // Conservative broad phase for spawn and rescue anchors.
                int dx = Projectile(t) ? t.Path.End.X - t.Path.Start.X : 0;
                int dz = Projectile(t) ? t.Path.End.Z - t.Path.Start.Z : 0;
                if (p.X >= t.Bounds.X0 + Math.Min(0, dx) && p.X <= t.Bounds.X1 + Math.Max(0, dx) &&
                    p.Z >= t.Bounds.Z0 + Math.Min(0, dz) && p.Z <= t.Bounds.Z1 + Math.Max(0, dz)) return true;
            }
            return false;
        }

        static HitQuery QueryFor(in Threat t, EntityRef target, TargetMask mask, WorldPoint previous,
            WorldPoint foot, int height) => new HitQuery { Threat = t, Target = target, TargetGroup = mask,
                PreviousFoot = previous, Foot = foot, Height = height };

        bool PredictedHit(in Threat t, in BodyState next, WorldPoint previous, in CollisionSnapshot snapshot)
        {
            if (snapshot.Tick < t.StartTick || snapshot.Tick >= t.EndTick) return false;
            var q = QueryFor(Slice(t, snapshot.Tick), player.Entity, TargetMask.Player, previous,
                next.Foot, next.SlideTicks > 0 ? player.Spec.SlidingHeight : player.Spec.StandingHeight);
            return locomotion.Space.Query(q, snapshot).Reason == HitReason.Hit;
        }

        // A conservative witness, not a reach rectangle. React after 12 ticks,
        // walk a straight course, optionally jump or slide. Require a settled
        // landing and check every intervening tick against all prior bookings.
        bool Escape(in Threat candidate)
        {
            int through = candidate.EndTick;
            for (int i = 0; i < booked; i++)
                if (!books[i].Completed) through = Math.Max(through, books[i].Lock.EndTick);
            int length = through - tick + 12;
            if (length > 420) return Refuse(BookingRefusal.Horizon);
            for (int action = 0; action < 4; action++)
            for (int direction = 0; direction < 9; direction++)
            {
                int x = direction < 3 ? 0 : direction % 2 == 0 ? 1 : -1;
                int z = direction == 0 || direction == 3 || direction == 4 ? 0 :
                    direction == 1 || direction == 5 || direction == 6 ? -1 : 1;
                int launch = action == 1 ? candidate.StartTick - tick - 10 :
                    action == 2 ? 13 : candidate.StartTick - tick - 3;
                if (action != 0 && launch <= 12 || action == 3 && x == 0) continue;
                var body = player.Body;
                var memory = player.Memory;
                ResetForecast();
                for (int step = 1; step <= length + 60; step++)
                {
                    var snapshot = Forecast(step);
                    var input = new TickInput {
                        X = step > 12 && step <= 58 ? x : 0, Y = step > 12 && step <= 40 ? z : 0,
                        JumpPressed = (action == 1 || action == 2) && step == launch,
                        JumpHeld = step <= 12 ? !player.Body.JumpReleased : action == 1 || action == 2,
                        SlidePressed = action == 3 && step == launch
                    };
                    var moveResult = locomotion.Step(player.Spec, body, input, snapshot, ref memory, out _, devices.InMud(body));
                    var next = moveResult.Body;
                    if ((moveResult.Contacts & Contacts.OutOfBounds) != 0) break;
                    if ((moveResult.Contacts & Contacts.Landed) != 0 && SpringLanding(next)) break;
                    if (!Locomotion.Protected(player.Spec, next))
                    {
                        bool hit = PredictedHit(candidate, next, body.Foot, snapshot);
                        for (int j = 0; j < booked && !hit; j++)
                            if (!books[j].Completed) hit = PredictedHit(books[j].Lock, next, body.Foot, snapshot);
                        if (hit) break;
                    }
                    body = next;
                    if (step >= length && body.StableTicks >= 12 && body.SlideTicks == 0) return true;
                }
            }
            return Refuse(BookingRefusal.NoEscape);
        }

        bool SpringLanding(in BodyState body)
        {
            for (int i = 0; i < map.Mechanisms.Count; i++)
            {
                var d = map.Mechanisms[i];
                if (d.Kind == MechanismKind.Spring && body.SupportId == d.SurfaceId && Within(d.Area, body.Foot))
                    return true;
            }
            return false;
        }
    }
}
