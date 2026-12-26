#if M2_INTEGRATION
using System;
using System.Text.Json;
using Westward.Content;
using Westward.Contracts;
using Westward.Data;

// Plain field/array serialization harness. Real Unity compilation is a separate check.
namespace UnityEngine
{
    public class ScriptableObject
    {
        public static implicit operator bool(ScriptableObject asset) => asset != null;
    }
}

static class AssetChecks
{
    static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };
    static string Json(object o) => JsonSerializer.Serialize(o, o.GetType(), Options);

    internal static void Run()
    {
        foreach (int rev in new[] { 2, 3, 4 })
        {
            var source = CampaignRules.Create(rev);
            var asset = new GameRulesAsset {
                Enemies = new EnemyBookAsset(), Rooms = new RoomBookAsset(), Rewards = new RewardBookAsset()
            };
            if (rev == 2)
            {
                asset.LoadDefaults(); asset.Enemies.LoadDefaults(); asset.Rooms.LoadDefaults(); asset.Rewards.LoadDefaults();
            }
            else
            {
                asset.Load(source); asset.Enemies.Load(source); asset.Rooms.Load(source); asset.Rewards.Load(source);
            }
            var baseline = Json(source);
            var expected = Json(new RulesCompiler().Compile(source));
            source.Rooms.Rooms[0].ChunkIds[0] = source.Enemies.Boss.AboveHalf[0] =
                source.Rewards.RelicIds[0] = source.Heal.ElevatedRoomIds[0] = 999;
            if (source is GameRulesV3 v3) v3.Round2.Chunks[0].Anchors[0].Foot.X = 0;
            if (source is GameRulesV4 v4) v4.Round3.Weapons[2].Capacity = 99;
            var loaded = JsonSerializer.Deserialize<GameRulesAsset>(Json(asset), Options);
            if (!loaded.Validate().Ok || Json(loaded.ToDto()) != baseline || Json(loaded.Compile()) != expected)
                throw new Exception($"V{rev} data roundtrip");
            var copy = loaded.ToDto();
            copy.Rooms.Chunks[0].SpawnSlotIds[0] = copy.Enemies.Boss.BelowHalf[0] =
                copy.TierRecoveryPct[0] = copy.Rewards.SupplyIds[0] = 999;
            if (copy is GameRulesV3 newer) newer.Round2.Rooms[0].SafeRoute[0].Ticks = 0;
            if (copy is GameRulesV4 newerV4) newerV4.Round3.Weapons[0].MeleeDamage = 0;
            if (Json(loaded.ToDto()) != baseline) throw new Exception($"V{rev} leaked asset reference");
            if (rev >= 3)
            {
                loaded.Rooms.Layouts[5].Director.MarkerTicks = 53;
                if (loaded.Compile().Round2.Rooms[5].Director.MarkerTicks != 53)
                    throw new Exception("overwrote authored director");
                loaded.Rooms.Layouts[5].SafeRoute = null;
                if (loaded.Validate().Ok) throw new Exception("invented route");
            }
            else
            {
                loaded.Revision = 3;
                if (loaded.Validate().Ok) throw new Exception("accepted mixed versions");
            }
            Console.WriteLine($"PASS V{rev} defaults -> four authoring assets -> DTO -> compiled snapshot");
        }
    }
}
#endif
