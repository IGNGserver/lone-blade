using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        // One boss, one sequence cursor. A pair is a single committed move,
        // but the second aim is sampled only after resolving the first hit.
        Actor boss;
        bool enraged;
        int moveIndex, closingTicks, dashStart, restUntil;
        AttackDef move, followUp;
        const int DashTicks = 15;

        void StartBoss(Actor actor)
        {
            boss = actor;
            boss.Hp = boss.MaxHp = rules.Enemies.Boss.Hp;
            enraged = false;
            moveIndex = closingTicks = dashStart = restUntil = 0;
            move = followUp = null;
        }

        void CheckBossPhase()
        {
            if (boss == null || enraged || boss.Hp <= 0 || boss.Hp > rules.Enemies.Boss.PhaseHp ||
                boss.Locked != null || dashStart != 0) return;
            enraged = true;
            moveIndex = closingTicks = 0;
            restUntil = tick + rules.Enemies.Boss.RestTicks;
            boss.Recovery = restUntil;
            boss.SetPose(ActorPose.Recover, tick);
            Emit(SimEventKind.BossPhase, boss.Id, 2, value: rules.Enemies.Boss.RestTicks, flags: 4);
        }

        AttackDef BossMove(int id)
        {
            foreach (var def in boss.Def.Attacks)
                if (def.Id == id) return def;
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        void MoveBoss(float distance)
        {
            float x = Math.Max(100, Math.Min(530, boss.X + distance));
            Move(boss, x - boss.X, 0);
        }

        void UpdateBoss()
        {
            if (boss.Locked != null || tick < boss.Ready || tick < restUntil) return;
            if (dashStart != 0)
            {
                // Accumulate exactly 110 px in 15 fixed-point steps, even when
                // the target moves behind the committed direction.
                int age = tick - dashStart;
                int dx = age * 110 * 256 / DashTicks - (age - 1) * 110 * 256 / DashTicks;
                MoveBoss(boss.Facing * dx / 256f);
                if (age == DashTicks) dashStart = 0;
                return;
            }

            float delta = player.X - boss.X;
            if (delta != 0) boss.Facing = Math.Sign(delta);
            float gap = Math.Abs(delta);
            if (tick < boss.Recovery)
            {
                // Between tells, pace toward the preferred range. No new hitbox.
                float step = Travel(boss.Def.Speed, 1, ref boss.RemainderX);
                float offset = gap - boss.Def.PreferRange;
                MoveBoss(boss.Facing * Math.Max(-step, Math.Min(step, offset)));
                boss.SetPose(ActorPose.Recover, tick);
                return;
            }
            var book = rules.Enemies.Boss;
            var cycle = enraged ? book.BelowHalf : book.AboveHalf;
            var next = BossMove(cycle[moveIndex]);
            if (next.Shape == ShapeKind.Bayonet && gap >= next.A && closingTicks < 60)
            {
                closingTicks++;
                boss.SetPose(ActorPose.Walk, tick);
                MoveBoss(boss.Facing * Math.Min(Math.Max(0, gap - 40),
                    Travel(boss.Def.Speed, 1, ref boss.RemainderX)));
                return;
            }
            closingTicks = 0;
            moveIndex = (moveIndex + 1) % cycle.Length;
            if (next.Shape == ShapeKind.GunLine && next.LockTicks == 54)
            {
                // Accept either an explicit second ID in the cycle or a single
                // pair ID with the second shot in the attack book.
                var second = BossMove(cycle[moveIndex]);
                if (second.Shape == ShapeKind.GunLine && second.LockTicks == 48)
                {
                    followUp = second;
                    moveIndex = (moveIndex + 1) % cycle.Length;
                }
                else
                {
                    foreach (var def in boss.Def.Attacks)
                        if (def.Shape == ShapeKind.GunLine && def.LockTicks == 48) followUp = def;
                    followUp ??= new AttackDef { Shape = ShapeKind.GunLine, LockTicks = 48,
                        RecoveryTicks = 96, Damage = next.Damage, A = next.A };
                }
            }
            CommitBoss(next);
        }

        void CommitBoss(AttackDef def)
        {
            move = def;
            Prop blocker = null;
            bool fall = def.Shape == ShapeKind.FallingColumn;
            var area = fall ? FallAt(player.X) : Lock(boss, def, out blocker);
            boss.Locked = new Attack(++nextAttack, tick, def.LockTicks, area, def.Damage,
                boss, blocker: blocker);
            attacks.Add(boss.Locked);
            boss.SetPose(def.Shape == ShapeKind.GunLine ? ActorPose.Aim : ActorPose.Windup, tick);
            boss.PoseStart = tick;
        }

        void FinishBossImpact()
        {
            boss.Locked = null;
            if (followUp != null)
            {
                if (player.X != boss.X) boss.Facing = Math.Sign(player.X - boss.X);
                CommitBoss(followUp);
                followUp = null;
                return;
            }
            boss.Recovery = tick + move.RecoveryTicks;
            if (move.Shape == ShapeKind.Bayonet)
            {
                dashStart = tick;
                boss.Recovery += DashTicks;
                boss.SetPose(ActorPose.Thrust, tick);
            }
            else boss.SetPose(move.Shape == ShapeKind.GunLine ? ActorPose.Fire : ActorPose.Strike, tick);
        }
    }
}
