using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        public bool TutorialEnabled { get; private set; } = true;
        public byte TutorialStep => view?.TutorialStep ?? 0;
        int doorTick = -1;

        public void SetTutorialEnabled(bool enabled)
        {
            TutorialEnabled = enabled;
            UpdateTutorial();
        }

        void TouchDoor()
        {
            if (doorTick == tick) return;
            doorTick = tick;
            Emit(Round2Events.LockedDoorTouched, player.Id, (int)objective.Kind,
                objective.Required - objective.Done, subject: EntityKind.Actor);
        }

        WorldPoint ObjectiveMarker(out int id)
        {
            id = objective.Critical.Id;
            if (key.Id != 0) return key.Foot;
            if (objective.Critical.Kind == EntityKind.Actor && FindActor(id) is Actor actor)
                return actor.Foot;
            if (objective.Kind == ObjectiveKind.Hold)
            {
                var zone = map.Objective.Zone;
                return new WorldPoint { X = (zone.X0 + zone.X1) / 2, Z = (zone.Z0 + zone.Z1) / 2 };
            }
            var marker = map.Entry.Foot;
            long best = long.MaxValue;
            foreach (var g in goals)
            {
                if (g.Done) continue;
                long distance = DistanceSquared(g.At.Foot, player.Foot);
                if (distance >= best) continue;
                best = distance;
                marker = g.At.Foot;
                id = g.Entity.Id;
            }
            return marker;
        }

        void UpdateTutorial()
        {
            if (weapon == null) return;
            byte step = 0;
            int id = 0;
            WorldPoint marker = default;
            if (phase == RunPhase.Combat && (TutorialEnabled && room.Id <= 2 ||
                view.Interaction.Kind == InteractionKind.LockedDoor))
            {
                marker = ObjectiveMarker(out id);
                if (TutorialEnabled && room.Id == 1)
                {
                    if (objective.Done == 0 && player.Foot.X < 230 * P) step = 1;
                    else if (objective.Done == 1 && player.Foot.X >= 200 * P && player.Foot.X <= 325 * P)
                    {
                        step = 2;
                        marker = new WorldPoint { X = 288 * P, Z = player.Foot.Z };
                        id = 0;
                    }
                    else step = 3;
                }
                else if (TutorialEnabled && room.Id == 2 && objective.Done == 0) step = 5;
            }
            else if (TutorialEnabled && phase == RunPhase.ExitReady && room.Id <= 2)
            {
                step = 4;
                marker = map.Door.Foot;
                id = map.Door.Id;
            }
            view.TutorialTarget = marker;
            if (step == view.TutorialStep) return;
            view.TutorialStep = step;
            Emit(Round2Events.TutorialStepChanged, player.Id, step, id, subject: EntityKind.Actor);
        }
    }
}
