using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Content
{
    public static class Rewards
    {
        // Ranks and relic ownership use card IDs. Unlocks use CardDef.UnlockId.
        public static int[] Draft(CompiledRules rules, uint seed, int room,
            IReadOnlyDictionary<int, int> ranks = null, ISet<int> owned = null,
            ISet<int> unlocked = null, int mode = 0, int cycle = 0)
        {
            if (room < Progression.StartRoom(mode) || room > 12) throw new ArgumentOutOfRangeException(nameof(room));
            if (cycle < 0 || (mode == 0 && cycle != 0)) throw new ArgumentOutOfRangeException(nameof(cycle));
            if (room == 12) return Array.Empty<int>();
            var random = SeedStream.For(seed, mode, cycle, room, StreamId.Cards);
            var eligible = new List<CardDef>();
            var supplies = new List<CardDef>();
            foreach (var card in rules.Rewards.Cards)
            {
                if (card.UnlockId != 0 && unlocked?.Contains(card.UnlockId) != true) continue;
                if (card.Kind == CardKind.Supply)
                    supplies.Add(card);
                else if (card.Kind == CardKind.Relic)
                {
                    if (owned?.Contains(card.Id) != true) eligible.Add(card);
                }
                else if (ranks == null || !ranks.TryGetValue(card.Id, out int rank) || rank < card.RankCap)
                    eligible.Add(card);
            }

            eligible.Sort((a, b) => a.Id.CompareTo(b.Id));
            supplies.Sort((a, b) => a.Id.CompareTo(b.Id));
            var result = new List<int>(3);
            if (room == 1)
            {
                foreach (var effect in new[] { RewardEffect.Damage, RewardEffect.Bell, RewardEffect.Mobility })
                {
                    var card = eligible.Find(c => c.Effect == effect);
                    if (card != null) result.Add(card.Id);
                }
                if (result.Count == 3) return result.ToArray();
                result.Clear();
            }

            void Take(List<CardDef> pool, CardKind? kind = null)
            {
                var choices = kind.HasValue ? pool.FindAll(c => c.Kind == kind) : pool;
                if (choices.Count == 0) return;
                var card = choices[random.Index(choices.Count)];
                result.Add(card.Id);
                pool.Remove(card);
            }

            Take(eligible, CardKind.Stat);
            Take(eligible, CardKind.Relic);
            while (result.Count < 3 && eligible.Count > 0) Take(eligible);
            while (result.Count < 3 && supplies.Count > 0) Take(supplies);
            if (result.Count != 3)
                throw new InvalidOperationException("Rewards.SupplyIds: insufficient cards outside the fixture opener");
            return result.ToArray();
        }

        // Called once by the transition owner, after applying the selected card.
        public static int FloorHeal(HealRule rule, int hp, int maxHp, int enteringRoom)
        {
            if (maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            if (hp <= 0) return 0;
            int pct = Array.IndexOf(rule.ElevatedRoomIds, enteringRoom) >= 0
                ? rule.ElevatedPct : rule.NormalPct;
            long floor = ((long)maxHp * pct + 99) / 100;
            return (int)Math.Min(maxHp, Math.Max(hp + 8L, floor));
        }
    }
}
