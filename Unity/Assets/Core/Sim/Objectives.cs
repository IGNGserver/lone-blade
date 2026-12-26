using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        struct Goal
        {
            public EntityRef Entity;
            public Anchor At;
            public int Hp, Activation;
            public bool Done;
        }

        ObjectiveState objective;
        Goal[] goals;
        Anchor key, supply;
        PropKind? supplyKind;
        bool supplied, holding;
        int outsideTicks, criticalDeath, lit;
        Anchor deathSite;
        InteractionCandidate pressed;
        int interactionSeq;
        const int SupplyId = 10000;

        void BeginObjectives()
        {
            var def = map.Objective;
            objective = new ObjectiveState { Objective = Reference(EntityKind.Objective, def.Id),
                Kind = def.Kind, Phase = ObjectivePhase.Active, Required = def.Required,
                RemainingTicks = def.DurationTicks };
            goals = new Goal[map.Targets.Count];
            for (int i = 0; i < goals.Length; i++)
            {
                var t = map.Targets[i];
                goals[i] = new Goal { Entity = Reference(t.Kind, t.Id), At = AnchorAt(t.AnchorId), Hp = t.Durability };
            }
            holding = supplied = false;
            key = supply = default;
            supplyKind = round2.Supply(room.Id);
            outsideTicks = 0;
            BeginObjectiveSignals();
        }

        void BeginObjectiveSignals()
        {
            lit = criticalDeath = 0;
            lastDeath = null;
        }

        bool Supported(Anchor a)
        {
            foreach (ref readonly var s in World.Surfaces)
                if (s.Definition.Id == a.SurfaceId && s.Enabled && s.Definition.TopY + s.Offset.Y == a.Foot.Y)
                    return Within(s.Definition.Bounds, new WorldPoint {
                        X = a.Foot.X - s.Offset.X, Z = a.Foot.Z - s.Offset.Z });
            return false;
        }

        bool Near(Anchor a, int x = 22, int z = 5) =>
            a.SurfaceId != 0 && player.Body.SupportId == a.SurfaceId && player.Foot.Y == a.Foot.Y &&
            Math.Abs(player.Foot.X - a.Foot.X) <= x * P && Math.Abs(player.Foot.Z - a.Foot.Z) <= z * P;

        bool CanExit => Near(map.Door, 32) && Supported(map.Door);

        // Only stable, reachable ground accepts a drop. In particular, don't
        // leave a key on a disappearing brick or below the street after a fall.
        Anchor DropSite(Actor actor)
        {
            var fallback = AnchorAt(map.Objective.DropAnchorId);
            if (actor == null || actor.Body.SupportId == 0) return fallback;
            var at = new Anchor { Foot = actor.Foot, SurfaceId = actor.Body.SupportId, Id = fallback.Id };
            if (!Supported(at)) return fallback;
            for (int i = 0; i < map.Anchors.Count; i++)
                if (map.Anchors[i].SurfaceId == at.SurfaceId) return at;
            return fallback;
        }

        void MarkCritical(Actor actor)
        {
            objective.Critical = actor.Entity;
            actor.Critical = true;
        }

        void DeathSignal(Actor actor, int activation)
        {
            lastDeath = actor;
            if (!Same(objective.Critical, actor.Entity)) return;
            criticalDeath = activation;
            deathSite = DropSite(actor);
        }

        // HP is settled by M4 during the batch. Only AdvanceObjective consumes
        // the destruction edges, and only if the player survived the batch.
        void DamageGoal(EntityRef target, int amount, TargetMask source, int activation)
        {
            if (objective.Kind != ObjectiveKind.Destroy || (map.Objective.AcceptedSources & source) == 0) return;
            for (int i = 0; i < goals.Length; i++)
            {
                ref var g = ref goals[i];
                if (g.Hp <= 0 || !Same(g.Entity, target)) continue;
                g.Hp = Math.Max(0, g.Hp - amount);
                if (g.Hp == 0) g.Activation = activation;
                return;
            }
        }

        void AdvanceObjective()
        {
            var def = map.Objective;
            int before = objective.Done;
            if (def.Kind == ObjectiveKind.Hold)
            {
                if (Within(def.Zone, player.Foot))
                {
                    holding = true;
                    outsideTicks = 0;
                    objective.Flags |= ObjectiveFlags.InZone;
                }
                else
                {
                    objective.Flags &= ~ObjectiveFlags.InZone;
                    if (holding && outsideTicks <= def.GraceTicks) outsideTicks++;
                }
                if (holding && outsideTicks <= def.GraceTicks && --objective.RemainingTicks == 0)
                    Progress(default, Activation());
            }
            else if (def.Kind == ObjectiveKind.Key)
            {
                if (criticalDeath != 0)
                {
                    key = deathSite;
                    objective.Critical = Reference(EntityKind.Pickup, def.Id);
                    objective.Flags |= ObjectiveFlags.KeyDropped;
                    Breathe(90);
                }
                else if (key.Id != 0)
                {
                    if (!Supported(key)) key = AnchorAt(def.DropAnchorId);
                    if (Near(key))
                    {
                        key = default;
                        objective.Flags = ObjectiveFlags.KeyHeld;
                        Progress(objective.Critical, Activation());
                        objective.Critical = default;
                    }
                }
            }
            else if (def.Kind == ObjectiveKind.Boss)
            {
                if (criticalDeath != 0)
                {
                    Progress(objective.Critical, criticalDeath);
                    objective.Critical = default;
                }
            }
            else
            {
                for (int i = 0; i < goals.Length; i++)
                {
                    ref var goal = ref goals[i];
                    if (goal.Done) continue;
                    bool done = def.Kind switch {
                        ObjectiveKind.Destroy => goal.Activation != 0,
                        ObjectiveKind.Collect => Near(goal.At),
                        ObjectiveKind.Light => lit == goal.Entity.Id,
                        _ => false
                    };
                    if (!done) continue;
                    goal.Done = true;
                    Progress(goal.Entity, goal.Activation != 0 ? goal.Activation : Activation());
                }
            }

            if (before == 0 && objective.Done > 0 && room.Id == 7)
                for (int i = 0; i < map.Mechanisms.Count; i++)
                {
                    var d = map.Mechanisms[i];
                    if (d.Kind == MechanismKind.Brazier && !d.Enabled)
                        devices.Signal(d.Id, SensorKind.Interact, objective.Objective);
                }
            if (!supplied && supplyKind.HasValue && (lastDeath != null || objective.Done > before ||
                holding && objective.RemainingTicks <= def.DurationTicks / 2))
            {
                supplied = true;
                supply = DropSite(lastDeath ?? player);
            }
        }

        void Progress(EntityRef target, int activation)
        {
            if (objective.Phase != ObjectivePhase.Active) return;
            objective.Done++;
            Emit(Round2Events.ObjectiveAdvanced, objective.Objective.Id, target.Id, activation, objective.Done,
                subject: EntityKind.Objective, target: target.Kind);
            if (objective.Done != objective.Required) return;
            objective.Phase = ObjectivePhase.Completed;
            objective.CompletedThisTick = true;
            objective.Flags |= ObjectiveFlags.Completed;
            Emit(Round2Events.ObjectiveDone, objective.Objective.Id, (int)objective.Kind, activation,
                objective.Done, subject: EntityKind.Objective);
        }

        void CollectSupply()
        {
            if (supply.Id == 0 || !Near(supply, 22, 9)) return;
            if (supplyKind == PropKind.Medicine && player.Hp < player.MaxHp)
            {
                int heal = Math.Min(18, player.MaxHp - player.Hp);
                player.Hp += heal;
                Emit(SimEventKind.HealApplied, player.Id, room.Id, SupplyId, heal, subject: EntityKind.Actor);
            }
            else if (supplyKind == PropKind.Ammo && Ammo < MagazineCapacity)
            {
                Ammo = MagazineCapacity;
                reloadEnd = 0;
                Emit(SimEventKind.ReloadDone, player.Id, SupplyId, value: Ammo, subject: EntityKind.Actor,
                    target: EntityKind.Pickup);
            }
            else return;
            supply = default;
        }

        void UpdateInteraction()
        {
            InteractionCandidate next = default;
            int best = int.MaxValue;
            void Offer(InteractionKind kind, EntityRef target, Anchor at)
            {
                int score = Math.Abs(at.Foot.X - player.Foot.X) + Math.Abs(at.Foot.Z - player.Foot.Z);
                if (score > best || score == best &&
                    (kind == InteractionKind.LockedDoor || target.Id >= next.Target.Id)) return;
                best = score;
                next = new InteractionCandidate { Kind = kind, Target = target,
                    Position = at.Foot, SurfaceId = at.SurfaceId };
            }

            if (phase == RunPhase.ExitReady && CanExit)
                Offer(InteractionKind.Exit, Reference(EntityKind.Exit, map.Door.Id), map.Door);
            if (phase == RunPhase.Combat)
                foreach (var g in goals)
                    if (!g.Done && Near(g.At) && g.Entity.Kind != EntityKind.Actor)
                        Offer(g.Entity.Kind == EntityKind.Objective ? InteractionKind.Light :
                            g.Entity.Kind == EntityKind.Prop ? InteractionKind.ShootProp : InteractionKind.Pickup,
                            g.Entity, g.At);
            if (next.Kind == InteractionKind.None)
                for (int i = 0; i < devices.Count; i++)
                {
                    var d = devices.View(i, out _);
                    if (d.Kind != MechanismKind.Lever) continue;
                    var at = new Anchor { SurfaceId = d.SurfaceId, Foot = d.Position };
                    if (Near(at)) Offer(InteractionKind.Lever, d.Entity, at);
                }
            if (weapon != null && phase == RunPhase.Combat && Near(map.Door, 38) && Supported(map.Door))
                Offer(InteractionKind.LockedDoor, Reference(EntityKind.Exit, map.Door.Id), map.Door);
            if (next.Kind == InteractionKind.None && Ammo < MagazineCapacity && reloadEnd <= tick &&
                phase == RunPhase.Combat) next.Kind = InteractionKind.Reload;
            var old = view.Interaction;
            next.Sequence = next.Kind == old.Kind && Same(next.Target, old.Target) ? old.Sequence : ++interactionSeq;
            view.Interaction = next;
            if (next.Kind == InteractionKind.LockedDoor && old.Kind != next.Kind) TouchDoor();
        }

        void Use(in TickInput input)
        {
            var candidate = view.Interaction;
            if (input.UsePressed && candidate.Kind == InteractionKind.LockedDoor) TouchDoor();
            if (input.UsePressed) pressed = candidate;
            if (input.FireHeld && (pressed.Kind != InteractionKind.None || input.UseHeld))
                pressed = default;
            if (!input.UseReleased) return;
            var request = pressed;
            pressed = default;
            if (request.Kind == InteractionKind.None || request.Sequence != candidate.Sequence ||
                !Same(request.Target, candidate.Target)) return;
            switch (request.Kind)
            {
                case InteractionKind.Lever: devices.Signal(request.Target.Id, SensorKind.Interact, player.Entity); break;
                case InteractionKind.Light: lit = request.Target.Id; break;
                case InteractionKind.Reload: if (Ammo < MagazineCapacity && reloadEnd <= tick) Reload(false); break;
            }
        }

        // WorldFrame has typed bodies but no dedicated array for objective
        // markers. A completed lamp remains in place with zero marker height.
        void PublishObjectives(Frame f)
        {
            void Marker(EntityRef entity, Anchor at, int height)
            {
                view.Bodies[view.BodyCount++] = new BodyView { Entity = entity, Foot = at.Foot,
                    Height = height * P, SupportId = at.SurfaceId, Shadow = locomotion.Shadow(at.Foot, World) };
            }
            foreach (var g in goals)
            {
                if (g.Entity.Kind == EntityKind.Actor || g.Done && g.Entity.Kind != EntityKind.Objective) continue;
                Marker(g.Entity, g.At, g.Done ? 0 : 24);
                if (g.Entity.Kind != EntityKind.Prop) continue;
                var pos = locomotion.Space.Project(g.At.Foot, view.Camera);
                f.Props[f.PropCount++] = new PropView { Id = g.Entity.Id, X = pos.X, Y = pos.FootY,
                    Kind = PropKind.Wood, Durability = g.Hp };
            }
            if (key.Id != 0) Marker(objective.Critical, key, 12);
            if (supply.Id == 0) return;
            Marker(Reference(EntityKind.Pickup, SupplyId), supply, 12);
            var p = locomotion.Space.Project(supply.Foot, view.Camera);
            f.Props[f.PropCount++] = new PropView { Id = SupplyId, Kind = supplyKind.Value,
                Durability = 1, X = p.X, Y = p.FootY };
        }
    }
}
