using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        int lastImpact, nextFall;

        void UpdateEnemies()
        {
            foreach (var e in enemies)
            {
                if (e == boss) { UpdateBoss(); continue; }
                if (e.Locked != null)
                {
                    var attack = e.Locked;
                    if (attack.Area.Kind == AttackKind.AxeWedge &&
                        attack.Impact - tick <= e.Def.Attacks[0].B)
                        e.SetPose(ActorPose.Peak, tick);
                    continue;
                }
                if (tick < e.Ready) continue;
                if (tick < e.Recovery)
                {
                    e.SetPose(ActorPose.Recover, tick);
                    continue;
                }
                float delta = player.X - e.X;
                if (delta != 0) e.Facing = Math.Sign(delta);
                if (e.Reposition > 0)
                {
                    e.Reposition--;
                    Walk(e, -e.Facing);
                    continue;
                }
                bool wood = false;
                if (Math.Abs(delta) > e.Def.PreferRange)
                {
                    bool stopped = Walk(e, e.Facing);
                    e.Blocked = stopped ? e.Blocked + 1 : 0;
                    if (e.Def.BlockedWoodTicks <= 0 || e.Blocked < e.Def.BlockedWoodTicks) continue;
                    wood = true;
                }
                var def = e.Def.Attacks[0];
                var area = Lock(e, def, out Prop blocker);
                if (wood && blocker == null) continue;
                e.SetPose(ActorPose.Aim, tick);
                if (!CanBook(area, def.LockTicks, true))
                {
                    if (++e.Rejected == 60)
                    {
                        e.Rejected = 0;
                        e.Reposition = 15;
                    }
                    continue;
                }
                e.Rejected = e.Blocked = 0;
                e.Locked = new Attack(++nextAttack, tick, def.LockTicks, area, def.Damage, e, blocker: blocker);
                attacks.Add(e.Locked);
                e.SetPose(ActorPose.Windup, tick);
            }
        }

        bool Walk(Actor e, int direction)
        {
            e.SetPose(ActorPose.Walk, tick);
            float x = e.X;
            Move(e, Travel(e.Def.Speed, direction, ref e.RemainderX), 0);
            return x == e.X;
        }

        Footprint Lock(Actor e, AttackDef def, out Prop blocker)
        {
            bool gun = def.Shape == ShapeKind.GunLine;
            var kind = def.Shape switch {
                ShapeKind.GunLine => e == boss ? AttackKind.BossGun : AttackKind.GunLine,
                ShapeKind.Bayonet => AttackKind.Bayonet,
                ShapeKind.AxeWedge => AttackKind.AxeWedge,
                ShapeKind.ShieldBash => AttackKind.ShieldBash,
                _ => throw new NotSupportedException(nameof(def.Shape))
            };
            float end = gun ? (e.Facing > 0 ? 615 : 25) : e.X + e.Facing * def.A;
            float y = gun ? player.Y : e.Y;
            blocker = Cover(e.X, y, end, y);
            // A melee pursuer can stop in the two-pixel collision margin
            // outside the wood's shot rectangle. It must still be able to chop.
            if (!gun && blocker == null && e.Blocked > 0)
                blocker = Cover(e.X, y, end, y, true);
            if (blocker != null)
            {
                float near = blocker.X - e.Facing * 16;
                end = (near - e.X) * e.Facing < 0 ? e.X : near;
            }
            return new Footprint(kind, e.X, e.Facing, Math.Abs(end - e.X), y, gun ? def.A : 0);
        }

        // Reserve the actual impact, never move an existing warning. Environmental
        // fire shares the gap but does not spend a direct windup slot.
        bool CanBook(Footprint area, int delay, bool direct)
        {
            int impact = tick + delay, locks = 0;
            if (impact - lastImpact < 24) return false;
            foreach (var a in attacks)
            {
                if (a.Direct) locks++;
                if ((a.Direct || a.Area.Kind == AttackKind.FallingFire) && Math.Abs(a.Impact - impact) < 24)
                    return false;
                if (!direct && a.Area.Kind == AttackKind.FallingFire) return false;
            }
            if (direct && locks >= (room.Id <= 2 ? 1 : 2)) return false;
            return HasEscape(area, delay);
        }

        // Walk to a sample point at the fastest legal speed, then hold there.
        // Check prior bookings at their impact along this path.
        bool HasEscape(Footprint area, int delay)
        {
            float range = WalkSpeed * delay / (float)SimTime.Hz;
            float left = Math.Max(25, player.X - range), right = Math.Min(615, player.X + range);
            for (int row = 295; row <= 317; row += 11)
            {
                if (Math.Abs(row - player.Y) * SimTime.Hz > DepthSpeed * delay) continue;
                for (float x = left; ; x = Math.Min(right, x + 4))
                {
                    if (!area.Contains(x, row) && Cover(player.X, player.Y, x, row, true) == null
                        && SafePath(x, row, delay)) return true;
                    if (x == right) break;
                }
            }
            return false;
        }

        bool SafePath(float x, float y, int delay)
        {
            float travel = SimTime.Hz * Math.Max(Math.Abs(x - player.X) / WalkSpeed,
                Math.Abs(y - player.Y) / DepthSpeed);
            foreach (var a in attacks)
            {
                int first = Math.Max(1, a.Impact - tick);
                int last = Math.Min(delay, a.Impact - tick + (a.Burning ? 119 : 0));
                for (int t = first; t <= last; t++)
                {
                    float fraction = t >= travel ? 1 : t / travel;
                    if (a.Area.Contains(player.X + (x - player.X) * fraction,
                        player.Y + (y - player.Y) * fraction)) return false;
                }
            }
            return true;
        }

        static Footprint FallAt(float x) => new Footprint(AttackKind.FallingFire, x - 62, 1, 124);

        void ScheduleFall()
        {
            if (nextFall == 0 || tick < nextFall) return;
            var area = FallAt(player.X);
            if (!CanBook(area, 84, false)) return;
            attacks.Add(new Attack(++nextAttack, tick, 84, area, 20));
            nextFall = tick + (campaign?.FallInterval ?? (Tier == 2 ? 7 : 8) * SimTime.Hz);
        }

        void ResolveAttacks()
        {
            Attack perfect = null;
            int method = 0;
            // Append-only during resolution, including new fuses. Compact after
            // the pass to preserve attack-ID order and settle trades before clear.
            int count = attacks.Count;
            for (int i = 0; i < count; i++)
            {
                var a = attacks[i];
                if (a.Direct && a.Attacker.Hp <= 0) continue;
                if (tick < a.Impact) continue;
                // One-frame impact for the presenter, outside future bookings.
                if (!a.Burning) impacts.Add(a.View(tick));
                if (!a.Direct)
                {
                    if (a.Area.Kind == AttackKind.FallingFire)
                    {
                        lastImpact = tick;
                        bool startWave = awaitFirstFall;
                        awaitFirstFall = false;
                        if (startWave && campaign != null) Reserve();
                    }
                    a.Done = !ResolveHazard(a);
                    if (a.Attacker != null && a.Attacker.Hp > 0) FinishBossImpact();
                    continue;
                }
                lastImpact = tick;
                a.Done = true;
                var e = a.Attacker;
                bool inside = a.Area.Contains(player.X, player.Y);
                bool blocked = a.Blocker != null && a.Blocker.Hittable && !inside;
                if (blocked) StrikeProp(a.Blocker, e.Id, e.Facing);
                StrikeScenery(a, inside);
                if (inside) Hurt(a.Damage, a);
                if (perfect == null && tick >= graceEnd && !blocked && ClearLine(e, player.X, player.Y)
                    && (inside ? Age < 8 && a.InsideBeforeMove : a.Departure >= tick - 8))
                {
                    perfect = a;
                    method = inside || a.RolledOut ? 1 : 0;
                }

                if (e == boss) FinishBossImpact();
                else
                {
                    e.Locked = null;
                    int recovery = e.Def.Attacks[0].RecoveryTicks;
                    int pct = rules.TierRecoveryPct[Tier];
                    e.Recovery = tick + (recovery * pct + 99) / 100;
                    bool bash = a.Area.Kind == AttackKind.ShieldBash;
                    e.SetPose(bash ? ActorPose.Bash : a.Area.Kind == AttackKind.GunLine ?
                        ActorPose.Fire : ActorPose.Strike, tick);
                    if (bash) Move(e, e.Facing * 48, 0);
                }
            }
            attacks.RemoveAll(a => a.Done || (a.Direct && a.Attacker.Hp <= 0));
            if (perfect == null || tick < graceEnd || perfect.Attacker.Hp <= 0) return;
            counterAttack = perfect.Id;
            counterOwner = perfect.Owner;
            counterEnd = tick + 48 + bonusWindow;
            if (method == 0 && boots) nextRoll = Math.Max(tick, nextRoll - 24);
            Emit(SimEventKind.PerfectDodge, counterOwner, counterAttack, method, CounterTicks);
        }
    }
}
