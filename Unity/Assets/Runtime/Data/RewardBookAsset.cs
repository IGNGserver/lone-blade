using System;
using System.Linq;
using UnityEngine;
using Westward.Content;
using Westward.Contracts;

namespace Westward.Data
{
    public sealed class RewardBookAsset : ScriptableObject
    {
        [Serializable]
        public sealed class Card
        {
            public int Id;
            public CardKind Kind;
            public RewardEffect Effect;
            public int Amount, RankCap, UnlockId, SealPrice;

            internal static Card From(CardDef d) => new Card
            {
                Id = d.Id, Kind = d.Kind, Effect = d.Effect, Amount = d.Amount, RankCap = d.RankCap,
                UnlockId = d.UnlockId, SealPrice = d.SealPrice
            };

            internal CardDef ToDto() => new CardDef
            {
                Id = Id, Kind = Kind, Effect = Effect, Amount = Amount, RankCap = RankCap,
                UnlockId = UnlockId, SealPrice = SealPrice
            };
        }

        public Card[] Cards;
        public int[] RelicIds, SupplyIds;

        public void LoadDefaults() => Load(CampaignRules.Create());

        public void Load(GameRules rules)
        {
            var book = rules.Rewards;
            Cards = book.Cards.Select(Card.From).ToArray();
            RelicIds = book.RelicIds?.ToArray();
            SupplyIds = book.SupplyIds?.ToArray();
        }

        internal RewardBook ToDto() => new RewardBook
        {
            Cards = Cards?.Select(c => c?.ToDto()).ToArray(), RelicIds = RelicIds?.ToArray(), SupplyIds = SupplyIds?.ToArray()
        };
    }
}
