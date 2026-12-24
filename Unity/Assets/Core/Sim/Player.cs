using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        int rollStart, rollDirection, graceEnd, reloadEnd, shotReady, nextRoll;
        int counterEnd, counterOwner, counterAttack, bonusWindow, bonusDamage, mobility;
        bool bufferedFire, reloadArmed;
        bool mirror, mirrorReady, ward, belt, boots, wedge, echo, instantReload;
        Actor lastDeath;
        int tempo;

        void ApplyCard(CardDef card)
        {
            switch (card.Effect)
            {
                case RewardEffect.Vitality:
                    player.MaxHp += card.Amount;
                    player.Hp += card.Amount;
                    break;
                case RewardEffect.Damage: bonusDamage += card.Amount; break;
                case RewardEffect.Tempo: tempo++; break;
                case RewardEffect.Mobility: mobility += card.Amount; break;
                case RewardEffect.Bell: bonusWindow = card.Amount; break;
                case RewardEffect.Quickbelt: belt = true; break;
                case RewardEffect.FireWedge: wedge = true; break;
                case RewardEffect.HeartMirror: mirror = true; break;
                case RewardEffect.EchoShot: echo = true; break;
                case RewardEffect.TravelBoots: boots = true; break;
                case RewardEffect.SupplyHeal: player.Hp = Math.Min(player.MaxHp, player.Hp + 20); break;
                case RewardEffect.SupplyReload: instantReload = true; break;
                case RewardEffect.SupplyWard: ward = true; break;
            }
        }

        void Reload(bool empty)
        {
            if (instantReload)
            {
                instantReload = false;
                Ammo = Capacity;
                Emit(SimEventKind.ReloadDone, player.Id, value: Ammo);
            }
            else if (round2 != null)
                reloadEnd = tick + (empty ? round2.Rewards.Stats.EmptyReloadTicks : round2.Rewards.Stats.ManualReloadTicks);
            else if (campaign != null)
                reloadEnd = tick + (empty ? campaign.Stats.EmptyReloadTicks : campaign.Stats.ManualReloadTicks);
            else reloadEnd = tick + (empty ? rules.Start.EmptyReloadTicks - 9 * tempo :
                rules.Start.ManualReloadTicks - 6 * tempo);
        }

        TickInput fireTap;
        int WalkSpeed => campaign?.Stats.WalkSpeed ?? rules.Start.WalkSpeed + mobility;
        int DepthSpeed => campaign?.Stats.DepthSpeed ?? rules.Start.DepthSpeed + mobility / 2;
        int Age => tick - rollStart;
        bool Protected => tick < graceEnd || (round2 == null ? Age < 12 :
            Locomotion.Protected(player.Spec, player.Body));
        public int Ammo { get; private set; }
        public int RollTicks => round2 == null ? Math.Max(0, 15 - Age) : Math.Max(0, player.Body.SlideTicks - 1); // unplayed movement ticks for the latch
        public int CooldownTicks => round2 == null ? Math.Max(0, nextRoll - tick) : player.Body.SlideCooldownTicks;
        public int ReloadTicks => Math.Max(0, reloadEnd - tick);
        public int CounterTicks => Math.Max(0, counterEnd - tick);

        void ResetPlayer()
        {
            mirrorReady = mirror;
            lastDeath = null;
            player.X = 55;
            player.Y = 306;
            player.Facing = 1;
            player.RemainderX = player.RemainderY = 0;
            player.Pose = ActorPose.Idle;
            player.PoseStart = tick;
            Ammo = Capacity;
            rollStart = tick - 16;
            graceEnd = reloadEnd = shotReady = nextRoll = counterEnd = 0;
            counterOwner = counterAttack = 0;
            bufferedFire = reloadArmed = false;
        }

        // Units are 1/256 px. Keep the division remainder for subpixel stick input.
        static float Travel(int speed, float axis, ref int remainder)
        {
            int input = (int)Math.Round(Math.Max(-1, Math.Min(1, axis)) * 256);
            int distance = speed * input + remainder;
            remainder = distance % SimTime.Hz;
            return (distance / SimTime.Hz) / 256f;
        }

        void BeginPlayerTick(in TickInput input)
        {
            if (reloadEnd == tick)
            {
                Ammo = Capacity;
                Emit(SimEventKind.ReloadDone, player.Id, value: Ammo);
            }
            if (Age >= 16)
            {
                if (input.X != 0) player.Facing = Math.Sign(input.X);
                if ((input.RollPressed || input.RollExitBuffered) && tick >= nextRoll)
                {
                    rollDirection = player.Facing;
                    rollStart = tick;
                    nextRoll = tick + (campaign?.Stats.RollCooldownTicks ?? rules.Start.RollCooldownTicks - mobility / 8 * 9);
                    reloadArmed = false;
                }
            }
            float x = player.X, y = player.Y;
            float dx = Age < 16 ? rollDirection * 345f / SimTime.Hz :
                Travel(WalkSpeed, input.X, ref player.RemainderX);
            Move(player, dx, Travel(DepthSpeed, input.Y, ref player.RemainderY));
            player.SetPose(Age < 16 ? ActorPose.Roll : x != player.X || y != player.Y ?
                ActorPose.Walk : input.Point ? ActorPose.Aim : ActorPose.Idle, tick);

            foreach (var a in attacks)
            {
                if (!a.Direct || a.Impact - tick > 8 || tick < graceEnd) continue;
                a.InsideBeforeMove = a.Area.Contains(x, y);
                if (a.InsideBeforeMove && !a.Area.Contains(player.X, player.Y)
                    && ClearLine(a.Attacker, x, y))
                {
                    a.Departure = tick;
                    a.RolledOut = Age < 16;
                }
            }
        }

        void Hurt(int amount, Attack a)
        {
            if (Protected || player.Hp <= 0) return;
            if (mirrorReady) amount = Math.Max(1, amount - 8);
            if (ward) amount = Math.Max(1, amount - 5);
            mirrorReady = ward = false;
            player.Hp = Math.Max(0, player.Hp - amount);
            if (player.Hp == 0) Cause = a.Area.Kind;
            graceEnd = tick + 33;
            player.SetPose(ActorPose.Hit, tick);
            Emit(SimEventKind.Damage, player.Id, a.Owner, a.Id, amount, (byte)(player.Hp == 0 ? 2 : 0));
        }

        void Shoot(in TickInput input)
        {
            if (Age < 16)
            {
                if (Age >= 16 - SimTime.RollExitBufferTicks && input.FireHeld)
                {
                    bufferedFire = true;
                    fireTap = input;
                }
                return;
            }
            if (input.UsePressed) reloadArmed = true;
            bool fire = input.FireHeld || bufferedFire;
            var aim = bufferedFire && !input.FireHeld ? fireTap : input;
            bufferedFire = false;
            if (fire && (aim.UseHeld || aim.UsePressed)) reloadArmed = false;
            bool gold = counterEnd >= tick;
            if (fire && (gold || (tick >= shotReady && tick >= reloadEnd && Ammo > 0)))
            {
                Fire(aim, gold);
                reloadArmed = false;
            }
            else if (!input.UseHeld && reloadArmed)
            {
                if (Ammo < Capacity && reloadEnd <= tick) Reload(false);
                reloadArmed = false;
            }
        }

        void Fire(in TickInput input, bool gold)
        {
            int weapon = campaign?.WeaponId ?? rules.Weapons[0].Id;
            var target = Aim(input, gold, out Prop prop);
            float x = target?.X ?? prop?.X ?? input.AimX;
            if ((target != null || prop != null || input.Point) && x != player.X)
                player.Facing = Math.Sign(x - player.X);
            player.SetPose(ActorPose.Fire, tick);
            shotReady = tick + (campaign?.Stats.FireIntervalTicks ?? rules.Start.FireIntervalTicks - 2 * tempo);
            if (gold) counterEnd = 0;
            else Ammo--;
            Emit(SimEventKind.Shot, player.Id, weapon, value: Ammo, flags: (byte)(gold ? 1 : 0));
            if (!gold && Ammo == 0) Reload(true);
            if (prop != null)
            {
                StrikeProp(prop, player.Id, player.Facing);
                return;
            }
            if (target == null) return;
            int damage = campaign?.ShotDamage(target.X - player.X) ?? rules.Start.Damage + bonusDamage;
            if (gold) damage *= 2;
            else if (ShieldUp(target) && (player.X - target.X) * target.Facing >= 0)
                damage = (damage + 1) / 2;
            byte fatal = (byte)(damage >= target.Hp ? 2 : 0);
            if (gold)
            {
                Counters++;
                if (belt)
                {
                    Ammo = Math.Min(Capacity, Ammo + 2);
                    if (Ammo == Capacity) reloadEnd = 0;
                }
                Emit(SimEventKind.CounterHit, player.Id, target.Id, counterAttack, damage, (byte)(fatal | 1));
            }
            else Emit(SimEventKind.ShotHit, target.Id, weapon, value: damage, flags: fatal);
            DamageEnemy(target, damage, player.Id);
            if (gold && echo)
            {
                foreach (var other in enemies)
                {
                    if (other == target || Math.Abs(other.X - target.X) > 90 ||
                        Cover(target.X, target.Y, other.X, other.Y) != null) continue;
                    DamageEnemy(other, campaign?.EchoDamage ?? damage / 4, player.Id);
                    break;
                }
            }
        }

        bool ShieldUp(Actor e) => e.Def.Kind == EnemyKind.Shield && tick >= e.Recovery;

        void DamageEnemy(Actor e, int damage, int source)
        {
            if (e.Hp <= 0) return;
            e.Hp = Math.Max(0, e.Hp - damage);
            if (e.Hp != 0) return;
            lastDeath = e;
            kills++;
            Emit(SimEventKind.EnemyDied, e.Id, source, flags: 2);
        }

        Actor Aim(in TickInput input, bool gold, out Prop prop)
        {
            prop = null;
            int direction = Math.Sign(input.X);
            if (input.Point || input.UseHeld || input.UsePressed)
            {
                foreach (var p in props)
                {
                    if (!p.Hittable) continue;
                    if (input.Point)
                    {
                        if (Math.Abs(input.AimX - p.X) > 16 || Math.Abs(input.AimY - p.Y + 12) > 16) continue;
                    }
                    else if (direction * (p.X - player.X) < 0) continue;
                    if (prop == null || Closer(p.X, p.Y, p.Id, prop.X, prop.Y, prop.Id)) prop = p;
                }
                if (prop != null)
                {
                    prop = Cover(player.X, player.Y, prop.X, prop.Y) ?? prop;
                    return null;
                }
            }
            Actor best = null, blocked = null;
            foreach (var e in enemies)
            {
                if (input.Point)
                {
                    if (Math.Abs(e.X - input.AimX) > 16 || Math.Abs(e.Y - 32 - input.AimY) > 32) continue;
                }
                else if (direction * (e.X - player.X) < 0) continue;
                var cover = Cover(player.X, player.Y, e.X, e.Y);
                if (cover != null)
                {
                    if (blocked == null || Closer(e.X, e.Y, e.Id, blocked.X, blocked.Y, blocked.Id))
                    {
                        blocked = e;
                        prop = cover;
                    }
                    continue;
                }
                if (!input.Point && gold && e.Id == counterOwner) { best = e; break; }
                if (best == null || Closer(e.X, e.Y, e.Id, best.X, best.Y, best.Id)) best = e;
            }
            if (best != null) prop = null;
            return best;
        }

        bool Closer(float x, float y, int id, float otherX, float otherY, int otherId)
        {
            float dx = Math.Abs(x - player.X) - Math.Abs(otherX - player.X);
            float dy = Math.Abs(y - player.Y) - Math.Abs(otherY - player.Y);
            return dx < 0 || (dx == 0 && (dy < 0 || (dy == 0 && id < otherId)));
        }
    }
}
