using System;
using Westward.Contracts;

namespace Westward.Sim
{
    // Extra pure queries are injected alongside ISpatialQueries until the
    // shared interface exposes receiving surfaces, ray casts and clearance.
    public delegate ShadowAnchor ShadowQuery(in WorldPoint point, in CollisionSnapshot world);
    public delegate HitResult TraceQuery(in WorldPoint start, in WorldPoint end, int room,
        in CollisionSnapshot world, bool moving);
    public delegate bool ClearanceQuery(in SurfaceState proposed, ReadOnlySpan<BodyView> actors,
        in MotionSpec spec, in CollisionSnapshot world);

    // Per actor, reset on room entry, death and input interruption.
    public struct MotionMemory
    {
        public bool BufferedFire;
        public float DriftX, DriftZ;
        public int DriftTicks;
    }

    public sealed class Locomotion
    {
        public readonly ISpatialQueries Space;
        public readonly ShadowQuery Shadow;
        public readonly TraceQuery Trace;
        public readonly ClearanceQuery CanMove;

        public Locomotion(ISpatialQueries space, ShadowQuery shadow, TraceQuery trace, ClearanceQuery canMove)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            Shadow = shadow ?? throw new ArgumentNullException(nameof(shadow));
            Trace = trace ?? throw new ArgumentNullException(nameof(trace));
            CanMove = canMove ?? throw new ArgumentNullException(nameof(canMove));
        }

        public static bool Protected(in MotionSpec spec, in BodyState body) =>
            body.SlideTicks > 0 && spec.SlideTicks - body.SlideTicks < spec.InvulnerableTicks;

        public BodyView View(in MotionSpec spec, in BodyState body, in CollisionSnapshot world) =>
            new BodyView { Entity = body.Entity, Foot = body.Foot, SupportId = body.SupportId,
                Height = body.SlideTicks > 0 ? spec.SlidingHeight : spec.StandingHeight,
                Sliding = body.SlideTicks > 0, Shadow = Shadow(body.Foot, world) };

        // Caller verifies route, margin and future threat safety before offering
        // this anchor. Rescue, invulnerability and HP remain combat decisions.
        public static bool Remember(ref BodyState body, in Anchor safe)
        {
            if (body.StableTicks < 12 || body.SupportId == 0 || body.SupportId != safe.SurfaceId ||
                safe.Id <= 0 || body.Foot.Y != safe.Foot.Y) return false;
            body.SafeAnchor = safe;
            return true;
        }

        // One call per simulated tick. 'fire' is an intent, never a shot or
        // ammo mutation. M4 owns reload, weapon gates, HP and the event stream.
        public MotionResult Step(in MotionSpec spec, in BodyState body, in TickInput input,
            in CollisionSnapshot world, ref MotionMemory memory, out bool fire, bool mud = false)
        {
            var intent = input;
            if (input.Interrupt || input.PausePressed)
            {
                memory = default;
                fire = false;
                return Space.StepBody(spec, body, input, world);
            }
            if (mud && body.SupportId != 0 && !input.JumpPressed && body.JumpBufferTicks == 0 &&
                body.SlideTicks <= 1 && !input.SlidePressed)
            {
                if (intent.X != 0 || intent.Y != 0)
                {
                    memory.DriftX = input.X;
                    memory.DriftZ = input.Y;
                    memory.DriftTicks = 4;
                }
                else if (memory.DriftTicks > 0)
                {
                    float scale = memory.DriftTicks-- / 5f;
                    intent.X = memory.DriftX * scale;
                    intent.Y = memory.DriftZ * scale;
                }
                var slow = spec;
                slow.WalkPixelsPerSecond = spec.WalkPixelsPerSecond * 4 / 5;
                slow.DepthPixelsPerSecond = spec.DepthPixelsPerSecond * 4 / 5;
                return Finish(Space.StepBody(slow, body, intent, world), input, ref memory, out fire);
            }
            memory.DriftTicks = 0;
            return Finish(Space.StepBody(spec, body, intent, world), input, ref memory, out fire);
        }

        static MotionResult Finish(MotionResult result, in TickInput input, ref MotionMemory memory, out bool fire)
        {
            int slide = result.Body.SlideTicks;
            fire = slide == 0 && (input.FireHeld || memory.BufferedFire);
            memory.BufferedFire = slide > 0 && (memory.BufferedFire ||
                slide <= SimTime.RollExitBufferTicks && input.FireHeld);
            if (result.Body.SupportId == 0) memory.DriftTicks = 0;
            return result;
        }
    }
}
