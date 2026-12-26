#if M4M5_INTEGRATION
using Westward.Contracts;

// Only the test assembly compiles these fixtures. The full campaign uses
// no shortcuts. The room sweep selects its starting room, then drives input.
namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        internal void Arena(int id, bool quiet = true)
        {
            EnterRoom(id - 1);
            if (quiet) director.Next = int.MaxValue;
            Publish();
        }

        internal Actor Hero => player;
        internal int Budget => director.Points;
        internal int Supplied => supplied ? 1 : 0;
        internal int Rest => director.Rest;
        internal void Armor() { mirrorReady = ward = true; }
        internal void Buff() { boots = true; bonusWindow = 18; }

        internal void Stand(int x, int z = -4, int y = 0, int support = 10)
        {
            Place(player, new Anchor { Id = map.Entry.Id, SurfaceId = support,
                Foot = new WorldPoint { X = x * P, Z = z * P, Y = y * P } });
            UpdateInteraction();
            Publish();
        }

        internal Actor Add(EnemyKind kind, int x, int z = -4, int y = 0, int floor = 10, bool critical = false)
        {
            var at = new Anchor { Id = 1, SurfaceId = floor,
                Foot = new WorldPoint { X = x * P, Z = z * P, Y = y * P } };
            Materialize(new SpawnIntent { EnemyId = (int)kind, Priority = kind == EnemyKind.Boss ?
                SpawnPriority.Boss : critical ? SpawnPriority.Critical : SpawnPriority.Ordinary }, at);
            Publish();
            return enemies[^1];
        }

        internal void Force(Actor e, int delay = 1, int moveId = 0, int damage = 15)
        {
            var def = moveId == 0 ? e.Def.Attacks[0] : BossMove(moveId);
            var t = LockWorld(e, def, Volume(e, def));
            t.ActivationId = Activation();
            t.Damage = damage;
            t.EndTick += tick + delay - t.StartTick;
            t.StartTick = tick + delay;
            books[booked++] = new Booking { Owner = e, Lock = t, Now = t, Move = def };
            e.Booking = t.ActivationId;
        }

        internal bool Probe(Threat t, bool direct = true) => CanBook(t, direct);
        internal void ArmCounter(Actor e)
        {
            counterOwner = e.Id;
            counterEnd = tick + 48;
            counterAttack = Activation();
            belt = true;
        }

        internal void Refill() { Ammo = MagazineCapacity; shotReady = reloadEnd = 0; }
        internal void SuppressDamage() => graceEnd = int.MaxValue;
        internal void EmptyGun() { Ammo = 0; reloadEnd = tick + 90; shotReady = tick + 90; }
        internal void DelaySlide(int ticks) => player.Body.SlideCooldownTicks = ticks;
        internal void Ready(int delay) { foreach (var a in enemies) a.Ready = tick + delay; }
        internal void SetLife(int n) => player.Hp = n;
        internal void Lifted(Actor a, int y) { a.Body.Foot.Y = y * P; a.Body.SupportId = 0; }
        internal void SwitchOrder() => enemies.Reverse();
    }
}
#endif
