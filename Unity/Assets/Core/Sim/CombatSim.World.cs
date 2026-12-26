using System;
using Westward.Contracts;
using Westward.Spatial;

namespace Westward.Sim
{
    // Composition root supplies Content method groups. No V2 packet, spawn or
    // wave queries are made on the new path.
    public delegate bool TraverseEdge(RoomBlueprint map, NavigationEdge edge, EnemyMotion motion,
        out RouteStep[] route);

    public interface IRound2Rewards
    {
        int[] Offer(int room);
        bool TryEnter(int room, int card, ref int hp);
        StatBlock Stats { get; }
        int WeaponId { get; }
        int ShotDamage(float distance);
        int EchoDamage { get; }
        int RelicBonus(int id);
        bool InstantReload { get; }
    }

    public sealed class Round2Setup
    {
        internal readonly IRoomSource Rooms;
        internal readonly IRound2Rewards Rewards;
        internal readonly TraverseEdge Traverse;
        internal readonly Func<int, EnemyKind[]> Roster;
        internal readonly Func<EnemyKind, int> Cost;
        internal readonly Func<int, PropKind?> Supply;
        internal readonly Func<int, Func<int, int>> DirectorStream;

        public Round2Setup(IRoomSource rooms, IRound2Rewards rewards, TraverseEdge traverse,
            Func<int, EnemyKind[]> roster, Func<EnemyKind, int> cost, Func<int, PropKind?> supply,
            Func<int, Func<int, int>> directorStream)
        {
            Rooms = rooms ?? throw new ArgumentNullException(nameof(rooms));
            Rewards = rewards ?? throw new ArgumentNullException(nameof(rewards));
            Traverse = traverse ?? throw new ArgumentNullException(nameof(traverse));
            Roster = roster ?? throw new ArgumentNullException(nameof(roster));
            Cost = cost ?? throw new ArgumentNullException(nameof(cost));
            Supply = supply ?? throw new ArgumentNullException(nameof(supply));
            DirectorStream = directorStream ?? throw new ArgumentNullException(nameof(directorStream));
        }
    }

    public sealed partial class CombatSim
    {
        const int P = WorldUnits.Pixel, MaxEnemies = 4, MaxThreats = 12, MaxProjectiles = 8;
        readonly Round2Setup round2;
        int visit;
        RoomBlueprint map;
        Locomotion locomotion;
        Mechanisms devices;
        CollisionSnapshot World => devices.Snapshot;
        BodyView[] occupants;
        WorldFrame view => Frame.World;
        public RoomBlueprint Blueprint => map;
        public int EnemyId(int actorId) => FindActor(actorId)?.Def?.Id ?? 0;

        Actor FindActor(int id)
        {
            if (id == player.Id) return player;
            foreach (var e in enemies) if (e.Id == id) return e;
            return null;
        }

        int Activation() => checked(++nextAttack);
        EntityRef Reference(EntityKind kind, int id) =>
            new EntityRef { RoomInstance = visit, Kind = kind, Id = id };
        static bool Same(EntityRef a, EntityRef b) =>
            a.RoomInstance == b.RoomInstance && a.Kind == b.Kind && a.Id == b.Id;
        static WorldPoint Lift(WorldPoint p, int dy) { p.Y += dy; return p; }
        static bool Within(XZRect r, WorldPoint p) =>
            p.X >= r.X0 && p.X < r.X1 && p.Z >= r.Z0 && p.Z < r.Z1;

        Anchor AnchorAt(int id)
        {
            for (int i = 0; i < map.Anchors.Count; i++)
                if (map.Anchors[i].Id == id) return map.Anchors[i];
            throw new ArgumentException($"Room {room.Id} anchor {id}");
        }

        EnemyMotion Ability(int enemyId)
        {
            foreach (var m in rules.Round2.Enemies) if (m.EnemyId == enemyId) return m;
            throw new ArgumentException($"Missing motion for {enemyId}");
        }

        void EnterWorld(int roomId)
        {
            room = Array.Find(rules.Rooms.Rooms, r => r.Id == roomId);
            map = round2.Rooms.Open(roomId);
            if (room == null || map == null || map.RoomId != roomId)
                throw new InvalidOperationException($"Missing room {roomId}");
            visit++;
            roomStart = tick;
            phase = RunPhase.Combat;
            enemies.Clear();
            boss = null;
            enraged = false;
            lastImpact = tick - 24;
            locomotion ??= new Locomotion(new SpatialQueries(), SpatialQueries.Shadow,
                SpatialQueries.Trace, SpatialQueries.CanMove);
            devices = new Mechanisms(visit, map, locomotion, Activation);
            occupants ??= new BodyView[1 + MaxEnemies];
            Frame.World = new WorldFrame {
                RoomInstance = visit,
                Bodies = new BodyView[1 + MaxEnemies + map.Targets.Count + 2],
                Mechanisms = new MechanismView[devices.Count], Surfaces = new SurfaceState[map.Surfaces.Count],
                Spawns = new SpawnIntent[MaxEnemies], Projectiles = new ProjectileView[MaxProjectiles],
                Threats = new Threat[MaxThreats]
            };
            if (rules.Round3 != null && weapon == null) Equip();
            ResetPlayer();
            var stats = round2.Rewards.Stats;
            player.Spec = weapon == null ? MotionSpec.Player : MotionSpec.PlayerRound3;
            player.Spec.WalkPixelsPerSecond = stats.WalkSpeed;
            player.Spec.DepthPixelsPerSecond = stats.DepthSpeed;
            player.Spec.SlideCooldownTicks = stats.RollCooldownTicks;
            Place(player, map.Entry);
            if (weapon != null) ResetWeapon();
            InterruptActions();
            ResetAim();
            BeginObjectives();
            BeginNavigation();
            BeginDirector();
            BeginBookings();
            RefreshDevices(false);
            UpdateInteraction();
            UpdateTutorial();
        }

        void Materialize(SpawnIntent m, Anchor at)
        {
            var def = Enemy(m.EnemyId);
            var ability = Ability(def.Id);
            var actor = new Actor { Id = ++nextActor, Def = def, Hp = def.Hp, MaxHp = def.Hp,
                Navigation = new NavigationState(), Ability = ability, Spec = ability.Motion, Facing = player.Foot.X < at.Foot.X ? -1 : 1,
                Ready = tick + 30, PoseStart = tick };
            if (weapon != null) actor.Statuses = new ActiveStatus[StatusCount];
            Place(actor, at);
            enemies.Add(actor);
            if (m.Priority != SpawnPriority.Ordinary) MarkCritical(actor);
            if (m.Priority == SpawnPriority.Boss) StartBoss(actor);
        }

        void Place(Actor a, Anchor at)
        {
            a.Memory = default;
            a.Body = new BodyState { Entity = Reference(EntityKind.Actor, a.Id), Foot = at.Foot,
                Facing = a.Facing, AirJumpsRemaining = a.Spec.MaxAirJumps, SupportId = at.SurfaceId, SafeAnchor = at };
            a.Before = at.Foot;
            Project(a);
        }

        void Project(Actor a)
        {
            var point = locomotion.Space.Project(a.Foot, view.Camera);
            a.X = point.X;
            a.Y = point.FootY;
            a.Facing = a.Body.Facing;
        }

        void InterruptActions()
        {
            player.Memory = default;
            player.Body.JumpBufferTicks = player.Body.SlideBufferTicks = player.Body.CoyoteTicks = 0;
            pressed = default;
            fireTap = default;
        }

        ReadOnlySpan<BodyView> Occupants()
        {
            int count = 0;
            occupants[count++] = locomotion.View(player.Spec, player.Body, World);
            if (phase == RunPhase.Combat)
                foreach (var e in enemies)
                    if (e.Hp > 0) occupants[count++] = locomotion.View(e.Spec, e.Body, World);
            return occupants.AsSpan(0, count);
        }

        // The only V3 tick. All hit tests use the same, still immutable, surface snapshot.
        void PlayWorld(in TickInput input)
        {
            BeginMechanismTick();
            bool exiting = phase == RunPhase.ExitReady && CanExit && input.UsePressed;
            objective.CompletedThisTick = false;
            BeginObjectiveSignals();
            if (exiting)
            {
                objective.Phase = ObjectivePhase.Departed;
                view.Interaction = default;
                ExitRoom();
                UpdateTutorial();
                return;
            }

            if (weapon != null) TickStatuses();
            MovePlayer(input, out bool fire);
            if (weapon != null)
            {
                view.Camera.Lift = Math.Min(24 * P, Math.Max(0, player.Foot.Y - 48 * P) / 3);
                Project(player);
            }
            if (phase == RunPhase.Combat)
                foreach (var e in enemies) if (e.Hp > 0) MoveEnemy(e);
            devices.Observe(Occupants());
            UpdateInteraction();
            Use(input);
            if (phase == RunPhase.ExitReady)
            {
                CollectSupply();
                RefreshDevices(true);
                return;
            }

            AdmitMechanisms();
            Span<SpawnIntent> ready = stackalloc SpawnIntent[MaxEnemies];
            int count = UpdateReservations(input, ready);
            for (int i = 0; i < count; i++)
            {
                var m = ready[i];
                for (int j = 0; j < map.Spawns.Count; j++)
                    if (map.Spawns[j].Id == m.SlotId)
                    {
                        Materialize(m, AnchorAt(map.Spawns[j].AnchorId));
                        break;
                    }
            }
            foreach (var e in enemies) Decide(e);
            AimAndFire(input, fire);
            ResolveWorld();
            enemies.RemoveAll(e => e.Hp <= 0);
            if (player.Hp <= 0)
            {
                phase = RunPhase.Lost;
                player.SetPose(ActorPose.Down, tick);
                accumulated = 0;
                StopWorld();
                Emit(SimEventKind.RunLost, room.Id, value: tick, flags: 6);
            }
            else
            {
                AdvanceObjective();
                if (objective.Phase == ObjectivePhase.Completed)
                {
                    objective.Phase = ObjectivePhase.ExitReady;
                    objective.Flags |= ObjectiveFlags.ExitReady;
                    ClearRoom();
                }
                else
                {
                    AdvanceDuel();
                    ProposeSpawns(input);
                    if (director.Retire != 0)
                    {
                        enemies.Remove(FindActor(director.Retire));
                        director.Retire = 0;
                    }
                }
                CollectSupply();
                UpdateInteraction();
            }
            if (weapon != null && phase == RunPhase.Combat) ValidateLock(input);
            UpdateTutorial();
            RefreshDevices(true);
        }

        void StopWorld()
        {
            devices.OpenExit();
            StopDirector();
            ClearBookings();
            InterruptActions();
            counterEnd = 0;
            view.Interaction = default;
            manualLockTarget = default;
            SetAim(default);
            foreach (var e in enemies)
            {
                e.Booking = 0;
                e.SetPose(ActorPose.Idle, tick);
            }
        }

        void RefreshDevices(bool emit)
        {
            for (int i = 0; i < devices.Count; i++)
            {
                var d = devices.View(i, out bool changed);
                if (suppressed[i]) continue;
                if (phase == RunPhase.ExitReady && d.Kind == MechanismKind.Smoke)
                {
                    changed = view.Mechanisms[i].Phase != MechanismPhase.Spent;
                    d.Phase = MechanismPhase.Spent;
                    d.RemainingTicks = 0;
                }
                view.Mechanisms[i] = d;
                if (emit && changed)
                    Emit(Round2Events.MechanismChanged, d.Entity.Id, (int)d.Phase, d.ActivationId,
                        d.RemainingTicks, subject: EntityKind.Mechanism);
            }
            view.MechanismCount = devices.Count;
        }

        void PublishWorld(Frame f)
        {
            f.AttackCount = f.PropCount = 0;
            view.BodyCount = 0;
            view.Bodies[view.BodyCount++] = locomotion.View(player.Spec, player.Body, World);
            foreach (var e in enemies)
                view.Bodies[view.BodyCount++] = locomotion.View(e.Spec, e.Body, World);
            view.TopologyVersion = devices.TopologyVersion;
            World.Surfaces.CopyTo(view.Surfaces);
            view.SurfaceCount = view.Surfaces.Length;
            view.Defenses = (mirrorReady ? DefenseFlags.Mirror : 0) | (ward ? DefenseFlags.Ward : 0);
            view.ComboTicks = Math.Max(0, comboEnd - tick);
            view.Combo = view.ComboTicks > 0 ? combo : 0;
            view.Objective = objective;
            PublishObjectives(f);
            PublishSpawns();
            var gate = locomotion.Space.Project(map.Door.Foot, view.Camera);
            f.Exit = new ExitView { Id = map.Door.Id, X = gate.X, Y = gate.FootY,
                CanUse = phase == RunPhase.ExitReady && CanExit, State = phase == RunPhase.ExitReady ?
                    ExitState.Ready : phase == RunPhase.Won || phase == RunPhase.Draft ? ExitState.Open : ExitState.Locked };
        }
    }
}
