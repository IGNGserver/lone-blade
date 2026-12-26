using System;
using Westward.Contracts;

namespace Westward.Spatial
{
    public sealed partial class SpatialQueries
    {
        public const int FallLimit = -64 * P;

        static int Travel(int speed, int axis, ref int remainder)
        {
            int distance = checked(speed * axis + remainder);
            remainder = distance % SimTime.Hz;
            return distance / SimTime.Hz;
        }

        static int Age(int ticks) => ticks > 0 ? ticks - 1 : 0;

        static bool Support(in MotionSpec spec, in BodyState body, in CollisionSnapshot world,
            out WorldPoint carry)
        {
            carry = default;
            if (body.SupportId == 0) return false;
            foreach (ref readonly var s in world.Surfaces)
            {
                if (!s.Enabled || s.Definition.Id != body.SupportId) continue;
                if (body.Foot.Y != s.Definition.TopY + s.PreviousOffset.Y ||
                    !Overlaps(body.Foot, s.PreviousOffset, s.Definition.Bounds, spec.HalfX, spec.HalfZ)) return false;
                carry = Minus(s.Offset, s.PreviousOffset);
                return true;
            }
            return false;
        }

        public MotionResult StepBody(in MotionSpec spec, in BodyState body, in TickInput intent,
            in CollisionSnapshot world)
        {
            if (spec.HalfX <= 0 || spec.HalfZ <= 0 || spec.Gravity >= 0 || spec.StandingHeight <= 0 ||
                spec.SlidingHeight < 0 || spec.WalkPixelsPerSecond < 0 || spec.DepthPixelsPerSecond < 0 ||
                spec.MaxAirJumps < 0 || spec.DoubleJumpSpeed < 0)
                throw new ArgumentOutOfRangeException(nameof(spec));
            if (!(intent.X >= -1 && intent.X <= 1 && intent.Y >= -1 && intent.Y <= 1))
                throw new ArgumentOutOfRangeException(nameof(intent));
            double length = Math.Sqrt((double)intent.X * intent.X + (double)intent.Y * intent.Y);
            double scale = P / Math.Max(1, length);
            int x = (int)Math.Round(intent.X * scale), z = (int)Math.Round(intent.Y * scale);
            var b = body;
            var result = new MotionResult();
            if (intent.Interrupt || intent.PausePressed)
            {
                b.JumpBufferTicks = b.SlideBufferTicks = b.CoyoteTicks = 0;
                result.Body = b;
                return result;
            }

            bool supported = Support(spec, body, world, out var carry);
            if (supported) b.AirJumpsRemaining = spec.MaxAirJumps;
            if (!supported && body.SupportId != 0) b.CoyoteTicks = spec.CoyoteTicks;
            b.SlideTicks = supported ? Age(body.SlideTicks) : 0;
            b.SlideCooldownTicks = Age(body.SlideCooldownTicks);
            if (intent.JumpPressed) b.JumpBufferTicks = spec.JumpBufferTicks;
            if (intent.SlidePressed && b.SlideTicks == 0 && (!supported || b.SlideCooldownTicks == 0)) b.SlideBufferTicks = spec.SlideBufferTicks;

            bool canCancel = b.SlideTicks == 0 || spec.SlideTicks - b.SlideTicks >= spec.JumpCancelTicks;
            bool jump = spec.JumpSpeed > 0 && b.JumpBufferTicks > 0 && canCancel &&
                        (supported || b.CoyoteTicks > 0);
            bool airJump = !jump && !supported && b.CoyoteTicks == 0 && intent.JumpPressed &&
                           b.AirJumpsRemaining > 0 && spec.DoubleJumpSpeed > 0;
            bool launched = jump || airJump;
            if (jump)
            {
                b.JumpBufferTicks = b.SlideBufferTicks = b.CoyoteTicks = b.SlideTicks = 0;
                b.Velocity.Y = spec.JumpSpeed;
                b.JumpReleased = false;
                result.Contacts |= Contacts.Launched;
            }
            else if (airJump)
            {
                b.AirJumpsRemaining--;
                b.JumpBufferTicks = b.SlideBufferTicks = b.SlideTicks = 0;
                b.Velocity.Y = spec.DoubleJumpSpeed;
                b.JumpReleased = false;
                result.Contacts |= Contacts.Launched | Contacts.AirJumped;
            }
            else if (!b.JumpReleased && !intent.JumpHeld && b.Velocity.Y > 0)
            {
                b.Velocity.Y = Math.Min(b.Velocity.Y, spec.ReleaseSpeed);
                b.JumpReleased = true;
            }
            if (b.SlideTicks == 0 && x != 0) b.Facing = Math.Sign(x);
            if (b.Facing == 0) b.Facing = 1;
            if (supported && !launched && b.SlideBufferTicks > 0 && b.SlideTicks == 0 &&
                b.SlideCooldownTicks == 0 && spec.SlideTicks > 0)
            {
                b.SlideBufferTicks = 0;
                b.SlideTicks = spec.SlideTicks;
                b.SlideCooldownTicks = spec.SlideCooldownTicks;
            }

            b.Velocity.X = b.SlideTicks > 0
                ? Travel(spec.SlidePixelsPerSecond, b.Facing * P, ref b.Remainder.X)
                : Travel(spec.WalkPixelsPerSecond, x, ref b.Remainder.X);
            b.Velocity.Z = Travel(spec.DepthPixelsPerSecond, z, ref b.Remainder.Z);
            b.Velocity.Y = checked((supported && !launched ? 0 : b.Velocity.Y) + spec.Gravity);
            var end = Plus(Plus(body.Foot, carry), b.Velocity);
            Clamp(ref end);
            b.SupportId = 0;
            Resolve(spec, world, ref b, end, ref result);
            if (launched && !intent.JumpHeld && b.Velocity.Y > 0)
            {
                // A tap already released at sampling still gets a full first step.
                b.Velocity.Y = Math.Min(b.Velocity.Y, spec.ReleaseSpeed);
                b.JumpReleased = true;
            }

            if (body.SupportId != 0 && b.SupportId != body.SupportId) result.Contacts |= Contacts.LeftSupport;
            if (b.SupportId == 0)
            {
                b.StableTicks = b.SlideTicks = 0;
                b.CoyoteTicks = supported && !launched ? spec.CoyoteTicks : Age(b.CoyoteTicks);
                if (b.Foot.Y < FallLimit) result.Contacts |= Contacts.OutOfBounds;
            }
            else
            {
                b.CoyoteTicks = 0;
                b.AirJumpsRemaining = spec.MaxAirJumps;
                b.StableTicks = b.SupportId == body.SupportId ? body.StableTicks + 1 : 1;
                if (!supported || launched)
                {
                    result.Contacts |= Contacts.Landed;
                    result.ContactSurfaceId = b.SupportId;
                }
                else result.LandingSpeed = 0;
            }

            // Accept the last legal buffer tick on landing. Do not integrate a
            // second displacement. The next step moves unless a spring intervenes.
            bool landed = (result.Contacts & Contacts.Landed) != 0;
            if (landed && b.JumpBufferTicks > 0)
            {
                b.JumpBufferTicks = 1;
                b.SlideBufferTicks = 0;
            }
            else
            {
                b.JumpBufferTicks = Age(b.JumpBufferTicks);
                b.SlideBufferTicks = landed && b.SlideBufferTicks > 0 && b.SlideCooldownTicks <= 1
                    ? 1 : Age(b.SlideBufferTicks);
            }
            result.Displacement = Minus(b.Foot, body.Foot);
            result.Body = b;
            return result;
        }

        static void Clamp(ref WorldPoint p)
        {
            p.X = Math.Max(WorldUnits.MinX, Math.Min(WorldUnits.MaxX, p.X));
            p.Z = Math.Max(WorldUnits.MinZ, Math.Min(WorldUnits.MaxZ, p.Z));
        }

        static bool Crossing(in MotionSpec spec, in SurfaceState s, WorldPoint start, WorldPoint end,
            WorldPoint previous, out Window w)
        {
            var a = Minus(start, previous);
            var b = Minus(end, s.Offset);
            var d = s.Definition;
            if (d.Kind == SurfaceKind.OneWay)
            {
                w = Window.Tick;
                if (a.Y < d.TopY || b.Y > d.TopY || b.Y >= a.Y) return false;
                w.Enter = new Fraction(a.Y - d.TopY, a.Y - b.Y);
                w.Face = Axis.Y;
            }
            // Reserve standing clearance even while sliding. Hurt height is
            // independent and cannot force an expansion inside a ceiling.
            else if (!SweepBox(d, a, b, spec.HalfX, spec.HalfZ, spec.StandingHeight, out w) ||
                w.Face == Axis.None) return false;
            var r = d.Bounds;
            return w.Face != Axis.Y ||
                w.Enter.Inside(a.X, b.X, r.X0 - spec.HalfX, r.X1 + spec.HalfX) &&
                w.Enter.Inside(a.Z, b.Z, r.Z0 - spec.HalfZ, r.Z1 + spec.HalfZ);
        }

        static void Resolve(in MotionSpec spec, in CollisionSnapshot world, ref BodyState b,
            WorldPoint end, ref MotionResult result)
        {
            var start = b.Foot;
            // Each pass fixes one normal and keeps the remaining tangential
            // motion. After two contacts only the last axis can still move.
            var time = new Fraction(0, 1);
            for (int pass = 0; pass < 3; pass++)
            {
                Window best = default;
                SurfaceState hit = default;
                WorldPoint relative = default;
                foreach (ref readonly var s in world.Surfaces)
                {
                    if (!s.Enabled) continue;
                    var prev = time.At(s.PreviousOffset, s.Offset);
                    if (!Crossing(spec, s, start, end, prev, out var w)) continue;
                    if (hit.Enabled)
                    {
                        int cmp = w.Enter.Compare(best.Enter);
                        if (cmp > 0 || cmp == 0 && s.Definition.Id >= hit.Definition.Id) continue;
                    }
                    best = w;
                    hit = s;
                    relative = Minus(Minus(end, start), Minus(s.Offset, prev));
                }
                if (!hit.Enabled) break;
                start = best.Enter.At(start, end);
                const int scale = 1 << 24;
                time = pass == 0 ? best.Enter : new Fraction(best.Enter.At(time.At(0, scale), scale), scale);
                var d = hit.Definition;
                result.ContactSurfaceId = d.Id;
                if (best.Face == Axis.Y)
                {
                    b.Velocity.Y = 0;
                    if (relative.Y < 0)
                    {
                        end.Y = d.TopY + hit.Offset.Y;
                        result.LandingSpeed = -relative.Y;
                        b.SupportId = d.Id;
                    }
                    else
                    {
                        end.Y = d.TopY - d.Thickness + hit.Offset.Y - spec.StandingHeight;
                        result.Contacts |= Contacts.Ceiling;
                    }
                }
                else
                {
                    result.Contacts |= Contacts.Side;
                    if (best.Face == Axis.X)
                    {
                        end.X = hit.Offset.X + (relative.X > 0 ? d.Bounds.X0 - spec.HalfX : d.Bounds.X1 + spec.HalfX);
                        b.Velocity.X = b.Remainder.X = 0;
                    }
                    else
                    {
                        end.Z = hit.Offset.Z + (relative.Z > 0 ? d.Bounds.Z0 - spec.HalfZ : d.Bounds.Z1 + spec.HalfZ);
                        b.Velocity.Z = b.Remainder.Z = 0;
                    }
                }
                // Rounding two opposite displacements separately can leave a
                // one-subpixel gap. Pin the normal to the surface for the next pass.
                var remaining = Minus(hit.Offset, time.At(hit.PreviousOffset, hit.Offset));
                if (best.Face == Axis.Y) start.Y = end.Y - remaining.Y;
                if (best.Face == Axis.X) start.X = end.X - remaining.X;
                if (best.Face == Axis.Z) start.Z = end.Z - remaining.Z;
                Clamp(ref end);
            }
            b.Foot = end;
            if (b.SupportId == 0) return;
            // An edge can be crossed after touching down. Resolve coplanar
            // seams at the final position, independent of authoring order.
            int id = 0;
            foreach (ref readonly var s in world.Surfaces)
                if (s.Enabled && s.Definition.TopY + s.Offset.Y == end.Y &&
                    Overlaps(end, s.Offset, s.Definition.Bounds, spec.HalfX, spec.HalfZ) &&
                    (id == 0 || s.Definition.Id < id)) id = s.Definition.Id;
            b.SupportId = id;
            if (id == 0) result.LandingSpeed = 0;
        }
    }
}
