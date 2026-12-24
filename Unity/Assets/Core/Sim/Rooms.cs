using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Sim
{
    // Implemented by the composition root. Core Sim stays independent of Content and Unity.
    public interface ICampaign
    {
        int Total { get; }
        int ExitX { get; }
        int LiveCap { get; }
        int FallInterval { get; }
        bool DelayWave { get; }
        PropKind? Drop { get; }
        int PacketSize(int wave);
        bool Locate(int wave, int index, float x, ISet<int> reserved, out CombatSim.Spawn marker, int tick);
        bool Choose(int id, ref int hp);
        StatBlock Stats { get; }
        int WeaponId { get; }
        int ShotDamage(float distance);
        int EchoDamage { get; }
        int Relic(int id);
        bool InstantReload { get; }
    }

    public sealed partial class CombatSim
    {
        readonly Func<RoomDef, Placement[]> layout;
        readonly Func<RoomDef, int[]> draft;
        readonly ICampaign campaign;
        readonly Queue<int> displaced = new Queue<int>();
        readonly HashSet<int> reserved = new HashSet<int>();
        int wave, packetStart, total;
        RoomDef room;
        bool awaitFirstFall, firstWave;
        Prop delayedBrazier;
        int roomIndex, queued, packetEnd, waveAt;
        uint waveSeed;
        int Remaining => enemies.Count + pending.Count + displaced.Count + total - queued;
        float GateX => campaign?.ExitX ?? (room.Id >= 9 ? 516 : 587);
        bool NearExit => Math.Abs(player.X - GateX) <= 32;
        public int Selection { get; private set; } = -1;
        readonly int[] cards = new int[3];
        public IReadOnlyList<int> Cards => cards;

        public readonly struct Spawn
        {
            public readonly int EnemyId, X, Y, At;
            internal readonly int Slot, Index;
            internal Spawn(int id, int x, int y, int at, int slot = 0, int index = 0)
            {
                EnemyId = id;
                X = x;
                Y = y;
                At = at;
                Slot = slot;
                Index = index;
            }
        }

        readonly List<Spawn> pending = new List<Spawn>(4);
        public IReadOnlyList<Spawn> Markers => pending;

        void EnterRoom(int index)
        {
            roomIndex = index;
            if (round2 != null) { EnterWorld(index + 1); return; }
            room = rules.Rooms.Rooms[index];
            roomStart = tick;
            phase = RunPhase.Combat;
            queued = packetEnd = waveAt = 0;
            lastImpact = tick - 24;
            boss = null;
            firstWave = true;
            delayedBrazier = null;
            nextFall = room.Id == 12 || room.HazardIds.Length == 0 ? 0 : tick + 6 * SimTime.Hz;
            awaitFirstFall = room.Id == 9 && nextFall != 0;
            // Dedicated wave stream. Mix the run seed, room and stream number,
            // then xorshift32 once per reserved spawn. No presentation reads.
            waveSeed = unchecked((uint)Seed ^ (uint)room.Id * 0x9e3779b9u ^ 2u);
            if (waveSeed == 0) waveSeed = 1;
            props.Clear();
            if (layout != null)
            {
                int barrels = 0, braziers = 0;
                foreach (var spot in layout(room))
                {
                    if (spot.Kind == PropKind.Barrel && ++barrels > 2)
                        throw new ArgumentException(nameof(layout));
                    var p = new Prop(spot);
                    if (room.Id == 7 && spot.Kind == PropKind.Brazier && ++braziers == 2)
                    {
                        delayedBrazier = p;
                        p.Enabled = false;
                    }
                    props.Add(p);
                }
            }
            else
            {
                foreach (int id in room.ChunkIds)
                    foreach (var chunk in rules.Rooms.Chunks)
                        if (chunk.Id == id)
                            foreach (int prop in chunk.PropIds)
                            {
                                if (prop != 11) throw new ArgumentException(nameof(layout));
                                props.Add(new Prop(new Placement(prop, PropKind.Wood, 160, 295)));
                            }
            }
            total = campaign?.Total ?? room.Packets.Length;
            wave = -1;
            reserved.Clear();
            if (campaign != null)
            {
                nextFall = campaign.FallInterval == 0 ? 0 : tick + 6 * SimTime.Hz;
                awaitFirstFall = campaign.DelayWave;
            }
            if (index > 0 && campaign == null)
            {
                int hp = player.Hp;
                player.Hp = EntryHealth(hp, player.MaxHp, room.Id, rules.Heal);
                Emit(SimEventKind.HealApplied, player.Id, room.Id, value: player.Hp - hp);
            }
            ResetPlayer();
            BeginPacket();
        }

        public static int EntryHealth(int hp, int max, int roomId, HealRule rule)
        {
            if (hp <= 0) return 0;
            int pct = Array.IndexOf(rule.ElevatedRoomIds, roomId) >= 0 ? rule.ElevatedPct : rule.NormalPct;
            return Math.Min(max, Math.Max(hp + 8, (max * pct + 99) / 100));
        }

        void BeginPacket()
        {
            waveAt = 0;
            if (campaign != null)
            {
                packetStart = queued;
                packetEnd = queued + campaign.PacketSize(++wave);
                Reserve();
                return;
            }
            int count = room.Id == 1 ? (queued < 2 ? 1 : 2) : 3;
            if (room.Id == 5 && queued == 0) count = 1;
            int left = room.Packets.Length - queued;
            if (room.Id == 8 && left > 2)
            {
                // Keep the authored shield pair together without a singleton
                // immediately before them.
                int beforeFinale = left - 2;
                count = beforeFinale == 4 ? 2 : Math.Min(count, beforeFinale);
            }
            packetEnd = Math.Min(room.Packets.Length, queued + count);
            if (room.Id == 12 && queued == 0 && packetEnd == 1)
                SpawnEnemy(room.Packets[queued++], 465, 306);
            else if (room.Id == 1 && queued == 0 && packetEnd > 0)
                SpawnEnemy(room.Packets[queued++], 315, 306);
            else Reserve();
        }

        void Reserve()
        {
            if (campaign != null)
            {
                if (awaitFirstFall) return;
                while ((displaced.Count > 0 || queued < packetEnd) && enemies.Count + pending.Count < campaign.LiveCap)
                {
                    int index = displaced.Count > 0 ? displaced.Peek() : queued - packetStart;
                    if (!campaign.Locate(wave, index, player.X, reserved, out var marker, tick)) break;
                    if (displaced.Count > 0) displaced.Dequeue();
                    else queued++;
                    if (marker.At == tick || room.Id == 12)
                        SpawnEnemy(marker.EnemyId, marker.X, marker.Y);
                    else
                    {
                        reserved.Add(marker.Slot);
                        pending.Add(marker);
                    }
                }
                return;
            }
            int cap = room.District == 1 ? 3 : 4;
            while (queued < packetEnd && enemies.Count + pending.Count < cap)
            {
                if (awaitFirstFall && Enemy(room.Packets[queued]).Kind != EnemyKind.Gunner) break;
                waveSeed ^= waveSeed << 13;
                waveSeed ^= waveSeed >> 17;
                waveSeed ^= waveSeed << 5;
                int x = 370 + (int)(waveSeed % 4) * 40;
                int y = 295 + 11 * (queued % 3);
                if (room.Id == 4 && packetEnd == room.Packets.Length && queued == packetEnd - 1) x = 110;
                if (!ValidSpawn(x, y)) x = FarSpawnX(y);
                pending.Add(new Spawn(room.Packets[queued++], x, y, tick + 45));
            }
        }

        bool ValidSpawn(int x, int y) => Math.Abs(player.X - x) >= 100 && Math.Abs(GateX - x) > 32 &&
            Cover(x, y, x, y, true) == null;

        int FarSpawnX(int y)
        {
            if (player.X < 320) return GateX == 587 ? 540 : 555;
            return ValidSpawn(110, y) ? 110 : 25;
        }

        void UpdateWaves()
        {
            if (waveAt == tick) BeginPacket();
            Reserve();
            for (int i = 0; i < pending.Count; )
            {
                var m = pending[i];
                if (m.At > tick) { i++; continue; }
                if (campaign != null)
                {
                    if (Math.Abs(m.X - player.X) < 100)
                    {
                        reserved.Remove(m.Slot);
                        // A lost slot must never materialize from an expired warning.
                        if (campaign.Locate(wave, m.Index, player.X, reserved, out var moved, tick))
                        {
                            pending[i++] = moved;
                            reserved.Add(moved.Slot);
                        }
                        else
                        {
                            displaced.Enqueue(m.Index);
                            pending.RemoveAt(i);
                        }
                        continue;
                    }
                    reserved.Remove(m.Slot);
                }
                else if (!ValidSpawn(m.X, m.Y))
                {
                    pending[i++] = new Spawn(m.EnemyId, FarSpawnX(m.Y), m.Y, tick + 45);
                    continue;
                }
                SpawnEnemy(m.EnemyId, m.X, m.Y);
                pending.RemoveAt(i);
            }
        }

        EnemyDef Enemy(int id)
        {
            foreach (var def in rules.Enemies.Enemies)
                if (def.Id == id) return def;
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        void SpawnEnemy(int id, int x, int y)
        {
            var def = Enemy(id);
            var actor = new Actor {
                Id = ++nextActor, Def = def, Hp = def.Hp, MaxHp = def.Hp, X = x, Y = y,
                Facing = player.X < x ? -1 : 1, Ready = tick + 30, PoseStart = tick
            };
            enemies.Add(actor);
            if (def.Kind == EnemyKind.Boss) StartBoss(actor);
        }

        void FinishWave()
        {
            if (!firstWave || pending.Count > 0 || displaced.Count > 0 || queued < packetEnd ||
                enemies.Count == 0 || player.Hp == 0) return;
            foreach (var enemy in enemies)
                if (enemy.Hp > 0) return;
            firstWave = false;
            if (delayedBrazier != null) delayedBrazier.Enabled = true;
            if (queued == total) return;
            PropKind? drop = campaign != null ? campaign.Drop : room.Id switch {
                2 or 8 => PropKind.Medicine, 5 or 10 => PropKind.Ammo, _ => null
            };
            if (!drop.HasValue) return;
            var kind = drop.Value;
            int id = 1;
            foreach (var p in props) id = Math.Max(id, p.Id + 1);
            props.Add(new Prop(new Placement(id, kind, (int)lastDeath.X, (int)lastDeath.Y)));
        }

        void CollectSupplies()
        {
            foreach (var p in props)
            {
                if (p.State != PropState.Idle || Math.Abs(player.X - p.X) > 22 ||
                    Math.Abs(player.Y - p.Y) > 9) continue;
                if (p.Kind == PropKind.Medicine && player.Hp < player.MaxHp)
                {
                    int heal = Math.Min(18, player.MaxHp - player.Hp);
                    player.Hp += heal;
                    Emit(SimEventKind.HealApplied, player.Id, room.Id, p.Id, heal);
                }
                else if (p.Kind == PropKind.Ammo && Ammo < Capacity)
                {
                    Ammo = Capacity;
                    reloadEnd = 0;
                    Emit(SimEventKind.ReloadDone, player.Id, p.Id, value: Ammo);
                }
                else continue;
                p.State = PropState.Spent;
                p.Durability = 0;
            }
        }

        void CancelDanger()
        {
            pending.Clear();
            reserved.Clear();
            displaced.Clear();
            nextFall = waveAt = 0;
            attacks.Clear();
            impacts.Clear();
            foreach (var p in props)
            {
                if (p.Kind == PropKind.Wood) continue;
                p.State = PropState.Spent;
                p.Until = 0;
            }
            counterEnd = 0;
            bufferedFire = reloadArmed = false;
        }

        void ClearRoom()
        {
            phase = RunPhase.ExitReady;
            if (round2 == null) CancelDanger();
            else StopWorld();
            Emit(SimEventKind.RoomCleared, room.Id, room.District, value: tick - roomStart, flags: 4);
            if (room.Id == 4 || room.Id == 8)
            {
                Seals++;
                Emit(SimEventKind.ProfileAward, 1, room.Id, room.Id == 4 ? 1 : 2, 1, 4);
            }
            Emit(SimEventKind.ExitReady, room.Id);
        }

        void ExitRoom()
        {
            accumulated = 0;
            if (roomIndex + 1 == rules.Rooms.Rooms.Length)
            {
                phase = RunPhase.Won;
                Emit(SimEventKind.RunWon, room.Id, value: tick, flags: 4);
                if (room.Id == 12)
                {
                    Seals += 3;
                    Emit(SimEventKind.ProfileAward, 1, room.Id, 4, 3, 4);
                }
                return;
            }
            phase = RunPhase.Draft;
            Selection = 0;
            // The host can supply the campaign draw without a dependency on Content.
            if (round2 != null) Array.Copy(round2.Rewards.Offer(room.Id), cards, cards.Length);
            else if (draft != null) Array.Copy(draft(room), cards, cards.Length);
            else
            {
                foreach (var card in rules.Rewards.Cards)
                {
                    if (card.Effect == RewardEffect.Damage) cards[0] = card.Id;
                    if (card.Effect == RewardEffect.Bell) cards[1] = card.Id;
                    if (card.Effect == RewardEffect.Mobility) cards[2] = card.Id;
                }
            }
            Emit(SimEventKind.DraftOffered, cards[0], cards[1], cards[2]);
        }

        void Choose(in TickInput input)
        {
            Selection = (Selection + input.NavEdge + 3) % 3;
            if (input.Pick >= 1 && input.Pick <= 3) Selection = input.Pick - 1;
            else if (!input.UsePressed) return;
            int id = cards[Selection];
            foreach (var card in rules.Rewards.Cards)
            {
                if (card.Id != id) continue;
                int before = player.Hp;
                if (round2 != null)
                {
                    var rewards = round2.Rewards;
                    if (!rewards.TryEnter(room.Id, id, ref player.Hp)) return;
                    player.MaxHp = rewards.Stats.MaxHp;
                    bonusWindow = rewards.RelicBonus((int)RewardEffect.Bell);
                    belt = rewards.RelicBonus((int)RewardEffect.Quickbelt) > 0;
                    wedge = rewards.RelicBonus((int)RewardEffect.FireWedge) > 0;
                    mirror = rewards.RelicBonus((int)RewardEffect.HeartMirror) > 0;
                    echo = rewards.RelicBonus((int)RewardEffect.EchoShot) > 0;
                    boots = rewards.RelicBonus((int)RewardEffect.TravelBoots) > 0;
                    instantReload = rewards.InstantReload;
                    ward |= card.Effect == RewardEffect.SupplyWard;
                }
                else if (campaign == null) ApplyCard(card);
                else
                {
                    if (!campaign.Choose(id, ref player.Hp)) throw new InvalidOperationException(nameof(id));
                    player.MaxHp = campaign.Stats.MaxHp;
                    bonusWindow = campaign.Relic((int)RewardEffect.Bell);
                    belt = campaign.Relic((int)RewardEffect.Quickbelt) > 0;
                    wedge = campaign.Relic((int)RewardEffect.FireWedge) > 0;
                    mirror = campaign.Relic((int)RewardEffect.HeartMirror) > 0;
                    echo = campaign.Relic((int)RewardEffect.EchoShot) > 0;
                    boots = campaign.Relic((int)RewardEffect.TravelBoots) > 0;
                    instantReload = campaign.InstantReload;
                    ward |= card.Effect == RewardEffect.SupplyWard;
                }
                Emit(SimEventKind.RewardTaken, id);
                Selection = -1;
                Array.Clear(cards, 0, cards.Length);
                EnterRoom(roomIndex + 1);
                if (campaign != null || round2 != null)
                    Emit(SimEventKind.HealApplied, player.Id, room.Id, value: player.Hp - before);
                return;
            }
        }
    }
}
