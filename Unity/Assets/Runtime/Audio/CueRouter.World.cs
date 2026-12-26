using Westward.Contracts;

namespace Westward
{
    public sealed partial class CueRouter
    {
        partial void Visit(Frame frame, ref int instance)
        {
            if (frame.World != null) instance = frame.World.RoomInstance;
        }

        partial void WorldLocks(Frame frame, ref int warning)
        {
            var world = frame.World;
            Pressure |= world.SpawnCount > 0;
            for (int i = 0; i < world.ThreatCount; i++)
            {
                var t = world.Threats[i];
                if (t.Source.RoomInstance != visit || (t.Targets & TargetMask.Player) == 0 ||
                    t.LockTick > frame.Tick || frame.Tick >= t.EndTick)
                    continue;
                Pressure = true;
                bool gun = t.Source.Kind == EntityKind.Actor && t.Shape == ShapeKind.GunLine;
                if (frame.Tick < t.StartTick)
                    Lock(t.ActivationId, t.LockTick, gun ? t.Source.Id : 0, t.StartTick, ref warning);
                else if (gun && frame.Tick == t.StartTick && liveLocks.Add(t.ActivationId) &&
                    !seenLocks.Contains(t.ActivationId))
                    pendingShots.Add((t.Source.Id, t.StartTick, t.ActivationId));
            }
        }

        partial void WorldShot(Frame frame, int owner, int tick, int activation, ref bool confirmed)
        {
            // The western gate's second lock replaces the first Fire pose with
            // Aim on the same tick. The published shot or relock confirms it.
            var world = frame.World;
            for (int i = 0; i < world.ThreatCount; i++)
            {
                var t = world.Threats[i];
                if (t.Source.RoomInstance != visit || t.Source.Kind != EntityKind.Actor ||
                    t.Source.Id != owner || t.Shape != ShapeKind.GunLine)
                    continue;
                if (t.ActivationId == activation ? t.StartTick == tick : t.LockTick == tick)
                {
                    confirmed = true;
                    return;
                }
            }
        }

        partial void Slide(Frame frame, ref bool sliding)
        {
            var world = frame.World;
            if (world == null) return;
            for (int i = 0; i < world.BodyCount; i++)
            {
                var body = world.Bodies[i];
                if (body.Entity.Kind != EntityKind.Actor || body.Entity.RoomInstance != visit ||
                    body.Entity.Id != player) continue;
                sliding = body.Sliding;
                return;
            }
        }

        partial void WorldCue(Frame frame, SimEvent e, ref string key, ref float gain)
        {
            var world = frame.World;
            if (world == null || e.RoomInstance != visit) return;
            switch (e.Kind)
            {
                case Round2Events.MeleeSlash:
                    if (!extended || Repeated(e)) return;
                    key = "afterimage_whoosh";
                    gain *= .95f;
                    return;
                case Round2Events.DoubleJumped:
                    if (extended) key = "afterimage_whoosh";
                    gain *= .6f;
                    return;
                case Round2Events.LockedDoorTouched:
                    key = "gate_slam";
                    gain *= .44f;
                    return;
                case Round2Events.TargetLockChanged:
                    if (extended && e.C == 1 && e.B > 0) key = "menu_confirm";
                    gain *= .32f;
                    return;
                case Round2Events.Landed:
                    if (e.A != player || !extended || e.Value < 2 * WorldUnits.Pixel) return;
                    key = "afterimage_whoosh";
                    gain *= .22f;
                    return;
                case Round2Events.ObjectiveAdvanced:
                    // The final step gets the single gate sound in Flush.
                    if (!extended || e.Value >= world.Objective.Required) return;
                    key = "menu_confirm";
                    gain *= .6f;
                    return;
                case Round2Events.DefenseSpent:
                    // Both a mirror and a ward may shatter on one hit.
                    if (e.A != player || e.Value <= 0 || Repeated(e)) return;
                    key = "prop_break";
                    gain *= .48f;
                    return;
                case Round2Events.PrecisionHit:
                    return; // Aim marker and hit spark only. Keep the gold accent distinct.
                case Round2Events.MechanismChanged:
                    if (Repeated(e, e.B)) return;
                    break;
                default: return;
            }
            // Read the phase from the event, even when the final snapshot is
            // several ticks past it. Only the kind is borrowed from the frame.
            for (int i = 0; i < world.MechanismCount; i++)
            {
                var d = world.Mechanisms[i];
                if (d.Entity.RoomInstance != visit || d.Entity.Kind != EntityKind.Mechanism ||
                    d.Entity.Id != e.A) continue;
                var phase = (MechanismPhase)e.B;
                if (phase == MechanismPhase.Active)
                {
                    switch (d.Kind)
                    {
                        case MechanismKind.Barrel:
                        case MechanismKind.Brazier:
                        case MechanismKind.FallingFire:
                        case MechanismKind.FallingBrick:
                        case MechanismKind.Brick:
                            key = "prop_break";
                            gain *= .76f;
                            return;
                        case MechanismKind.ArrowWall:
                        case MechanismKind.Spring:
                            if (extended) key = "afterimage_whoosh";
                            gain *= .55f;
                            return;
                        case MechanismKind.Bridge:
                        case MechanismKind.Winch:
                        case MechanismKind.Log:
                            // OpenExit locks bridges automatically. Do not double the latch.
                            if (frame.Phase == RunPhase.Combat) key = "gate_winch_start";
                            gain *= .45f;
                            return;
                    }
                }
                else if ((phase == MechanismPhase.Held && d.Kind == MechanismKind.Plate) ||
                         (phase == MechanismPhase.Warning && d.Kind == MechanismKind.Brick))
                {
                    key = "gate_winch_start";
                    gain *= .35f;
                }
                return; // Dangerous warnings come from admitted Threats, never twice.
            }
        }
    }
}
