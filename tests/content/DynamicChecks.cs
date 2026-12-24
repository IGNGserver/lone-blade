#if M2_INTEGRATION
using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;
using Westward.Spatial;

static class DynamicChecks
{
    static readonly Locomotion Move = new Locomotion(new SpatialQueries(), SpatialQueries.Shadow,
        SpatialQueries.Trace, SpatialQueries.CanMove);

    // Exercise optional paths on the actual shipped chunk geometry too. No
    // synthetic surface offsets or actor teleports between the start and finish.
    internal static void Detour(RoomBlueprint room)
    {
        int id = room.RoomId;
        if (id != 1 && id != 5 && !room.Mechanisms.Any(d => d.Kind == MechanismKind.Bridge)) return;
        const int P = 256;
        int seq = 0, tick = 0, top = int.MinValue;
        var m = new Mechanisms(1, room, Move, () => ++seq);
        var actor = new EntityRef { RoomInstance = 1, Id = 1, Kind = EntityKind.Actor };
        var body = new BodyState { Entity = actor, Foot = room.Entry.Foot, SupportId = room.Entry.SurfaceId };
        var actors = new BodyView[1];
        var output = new Threat[Mechanisms.MaxNodes];
        var memory = new MotionMemory();
        bool bounced = false, carried = false;
        void Step(float x = 0, float z = 0, bool launch = false, bool held = false)
        {
            if (++tick > 600) throw new Exception($"detour {id} stalled X={body.Foot.X / P}");
            m.Advance(tick, default, actors);
            var intent = new TickInput { X = x, Y = z, JumpPressed = launch, JumpHeld = held };
            var result = Move.Step(MotionSpec.Player, body, intent, m.Snapshot, ref memory, out _, m.InMud(body));
            bounced |= m.Bounce(ref result);
            actors[0] = Move.View(MotionSpec.Player, result.Body, m.Snapshot);
            m.Observe(actors);
            int n = m.Collect(m.Snapshot, default, output);
            for (int i = 0; i < n; i++)
                if (Move.Space.Query(new HitQuery {
                    Threat = output[i], Target = actor, TargetGroup = TargetMask.Player,
                    Foot = result.Body.Foot, PreviousFoot = body.Foot, Height = actors[0].Height
                }, m.Snapshot).Reason
                    == HitReason.Hit) throw new Exception($"detour {id} hit at {tick}");
            if (result.Body.SupportId == 15)
            {
                carried |= body.SupportId == 15 && result.Body.Foot.Y > body.Foot.Y;
                top = Math.Max(top, result.Body.Foot.Y);
            }
            body = result.Body;
            if (body.Foot.Y < 0) throw new Exception($"detour {id} fell at {tick}");
        }
        void Walk(int x) { while (body.Foot.X < x * P) Step(1); }
        if (id == 1)
        {
            Walk(164);
            while (body.Foot.Z > -11 * P) Step(z: -1);
            Walk(380);
            while (body.Foot.Z < -2 * P) Step(z: 1);
            Walk(600);
            if (body.SupportId != room.Door.SurfaceId) throw new Exception("first rear bypass");
            return;
        }
        while (body.Foot.Z < 8 * P) Step(z: 1);
        if (id == 5)
        {
            int spring = room.Mechanisms.Single(d => d.Kind == MechanismKind.Spring).Origin.X / P;
            Walk(spring - 79);
            Step(1, 0, true, true);
            for (int n = 0; n < 37; n++) Step(1, 0, false, true);
            for (int n = 0; n < 16; n++) Step();
            if (!bounced || body.Foot.Y < 60 * P) throw new Exception("spring did not launch");
            return;
        }
        int plate = room.Mechanisms.Single(d => d.Kind == MechanismKind.Plate).Origin.X / P;
        int deck = room.Mechanisms.Single(d => d.Kind == MechanismKind.Bridge).Origin.X / P;
        Walk(plate);
        if (id >= 11)
        {
            Step(1, 0, true, true);
            while (body.Foot.X < deck * P) Step(1, 0, false, true);
            for (int n = 0; n < 42; n++) Step(held: true);
            if (!carried || top != 32 * P) throw new Exception($"lift {id} top={top} carried={carried}");
        }
        else for (int n = 0; n < 65; n++) Step();
        Walk(deck + 72);
        if (top < 0 || body.SupportId != 11) throw new Exception($"bridge {id} dismount");
        for (int i = 0; i < 160; i++) Step();
        if (m.Snapshot.Surfaces.ToArray().Single(s => s.Definition.Id == 15).Offset.Y != 0)
            throw new Exception($"bridge {id} did not return");
    }

    internal static void Replay(RoomBlueprint room, bool trigger = false)
    {
        int seq = 0, tick = 0;
        var m = new Mechanisms(1, room, Move, () => ++seq);
        var player = new EntityRef { RoomInstance = 1, Id = 1, Kind = EntityKind.Actor };
        var b = new BodyState {
            Entity = player, Foot = room.Entry.Foot,
            Facing = 1, SupportId = room.Entry.SurfaceId, StableTicks = 12
        };
        var actors = new BodyView[1];
        var output = new Threat[Mechanisms.MaxNodes];
        var memory = new MotionMemory();
        int cartHits = 0;
        foreach (var step in room.SafeRoute)
        {
            for (int j = 0; j < step.Ticks; j++)
            {
                m.Advance(++tick, default, actors);
                if (trigger && tick == 1)
                    foreach (var d in room.Mechanisms)
                        if (d.Kind is MechanismKind.Brick or MechanismKind.Winch)
                            m.Signal(d.Id, SensorKind.Hit, player);
                var result = Move.Step(MotionSpec.Player, b, step.Input, m.Snapshot, ref memory, out _, m.InMud(b));
                m.Bounce(ref result);
                actors[0] = Move.View(MotionSpec.Player, result.Body, m.Snapshot);
                m.Observe(actors);
                int count = m.Collect(m.Snapshot, default, output);
                for (int k = 0; k < count; k++)
                {
                    if (trigger && room.RoomId == 6 && output[k].Source.Id == 41)
                    {
                        var cart = room.Targets[0];
                        var foot = room.Anchors.Single(a => a.Id == cart.AnchorId).Foot;
                        var query = new HitQuery {
                            Threat = output[k], Foot = foot, PreviousFoot = foot,
                            Height = 24 * 256, TargetGroup = TargetMask.Props,
                            Target = new EntityRef { RoomInstance = 1, Id = cart.Id, Kind = cart.Kind }
                        };
                        if (m.TryDamage(query, out var damage, out _))
                        {
                            if (damage.Amount != 20 || !damage.Instigator.Equals(player) ||
                                m.TryDamage(query, out _, out _)) throw new Exception("cart damage attribution");
                            cartHits++;
                        }
                    }
                    var q = new HitQuery {
                        Target = player, TargetGroup = TargetMask.Player,
                        Foot = result.Body.Foot, PreviousFoot = b.Foot, Height = actors[0].Height, Threat = output[k]
                    };
                    if (Move.Space.Query(q, m.Snapshot).Reason == HitReason.Hit)
                        throw new Exception($"room {room.RoomId} unsafe tick {tick} from {q.Threat.Source.Id}");
                }
                b = result.Body;
            }
            if (b.SupportId != step.EndSurfaceId) throw new Exception($"room {room.RoomId} lost path at {tick}");
        }
        if (b.SupportId != room.Door.SurfaceId || Math.Abs(b.Foot.X - room.Door.Foot.X) > 32 ||
            Math.Abs(b.Foot.Z - room.Door.Foot.Z) > 32) throw new Exception($"room {room.RoomId} door");
        if (trigger && room.RoomId == 6 && cartHits != 1) throw new Exception("barrel chain missed cart");
        if (room.Mechanisms.Any(d => d.Kind == MechanismKind.Bridge) && m.TopologyVersion == 0)
            throw new Exception($"room {room.RoomId} bridge did not move");
    }
}
#endif
