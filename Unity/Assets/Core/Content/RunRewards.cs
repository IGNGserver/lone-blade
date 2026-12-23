using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    // One instance per run. (cycle, cleared room) identifies the draft transition.
    // The simulation owns timers and spends one-shot effects during the next encounter.
    public sealed class RunRewards
    {
        readonly CompiledRules rules;
        readonly WeaponDef weapon;
        readonly Dictionary<int, CardDef> cards;
        readonly Dictionary<int, int> ranks = new Dictionary<int, int>();
        readonly HashSet<int> owned = new HashSet<int>();
        readonly HashSet<int> unlocked;
        readonly uint seed;
        readonly int mode;
        int nextDraft, cycle;
        int[] offer;

        public RunRewards(CompiledRules rules, uint seed, int weaponId = 1, IEnumerable<int> unlocks = null, int mode = 0)
        {
            this.rules = rules;
            this.seed = seed;
            this.mode = mode;
            nextDraft = Progression.StartRoom(mode);
            unlocked = new HashSet<int>(unlocks ?? Array.Empty<int>());
            if (weaponId != 1 && !unlocked.Contains(weaponId)) throw new ArgumentException(nameof(weaponId));
            weapon = rules.Weapons.Single(w => w.Id == weaponId);
            cards = rules.Rewards.Cards.ToDictionary(c => c.Id);
            Stats = rules.Start;
        }

        public StatBlock Stats { get; private set; }
        public bool InstantReload { get; private set; }
        public int Ward { get; private set; }
        public int Rank(int id) => ranks.TryGetValue(id, out int rank) ? rank : 0;
        public int RelicBonus(int id) => owned.Contains(id) ? cards[id].Amount : 0;

        public int ShotDamage(float distanceX, bool counter)
        {
            int damage = Math.Abs(distanceX) <= weapon.NearX ? weapon.Damage : weapon.FarDamage;
            return (damage + Stats.Damage - rules.Start.Damage) * (counter ? 2 : 1);
        }

        public int CounterWindow => CampaignRules.CounterTicks + RelicBonus((int)RewardEffect.Bell);
        public int EchoDamage => Stats.Damage * RelicBonus((int)RewardEffect.EchoShot) / 100;

        public int[] Offer(int clearedRoom, int currentCycle = 0)
        {
            if (currentCycle != cycle || clearedRoom != nextDraft || clearedRoom >= 12)
                return Array.Empty<int>();
            offer ??= Rewards.Draft(rules, seed, clearedRoom, ranks, owned, unlocked, mode, cycle);
            return (int[])offer.Clone();
        }

        // Applied only to a successful pick from the current offer. No healing on death,
        // retries, stale menu input or a repeated delivery of the same room transition.
        public bool TryEnter(int clearedRoom, int cardId, ref int hp, int currentCycle = 0)
        {
            if (hp <= 0 || currentCycle != cycle || clearedRoom != nextDraft || offer == null ||
                Array.IndexOf(offer, cardId) < 0) return false;

            var card = cards[cardId];
            InstantReload = card.Effect == RewardEffect.SupplyReload;
            Ward = card.Effect == RewardEffect.SupplyWard ? card.Amount : 0;
            if (card.Kind == CardKind.Relic) owned.Add(cardId);
            if (card.Kind == CardKind.Stat)
            {
                ranks[cardId] = Rank(cardId) + 1;
                Stats = BuildStats();
            }
            if (card.Effect == RewardEffect.Vitality || card.Effect == RewardEffect.SupplyHeal)
                hp = Math.Min(Stats.MaxHp, hp + card.Amount);

            offer = null;
            nextDraft++;
            hp = Rewards.FloorHeal(rules.Heal, hp, Stats.MaxHp, nextDraft);
            return true;
        }

        // The boss has no draft. Only the optional repeat mode wraps to room 5.
        public bool TryNextCycle(int completedCycle, ref int hp)
        {
            if (mode != 1 || hp <= 0 || completedCycle != cycle || nextDraft != 12 || cycle == int.MaxValue)
                return false;
            cycle++;
            nextDraft = Progression.StartRoom(mode);
            InstantReload = false;
            Ward = 0;
            hp = Rewards.FloorHeal(rules.Heal, hp, Stats.MaxHp, nextDraft);
            return true;
        }

        StatBlock BuildStats()
        {
            var s = rules.Start;
            int Gain(int id) => Rank(id) == 0 ? 0 : cards[id].Amount * Rank(id);
            int tempo = Rank(3), mobility = Rank(4);
            return new StatBlock(s.MaxHp + Gain(1), s.Damage + Gain(2), s.FireIntervalTicks - Gain(3),
                s.ManualReloadTicks - 6 * tempo, s.EmptyReloadTicks - 9 * tempo, s.WalkSpeed + Gain(4),
                s.DepthSpeed + 4 * mobility, s.RollCooldownTicks - 9 * mobility);
        }
    }
}
