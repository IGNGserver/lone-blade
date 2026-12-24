using System;
using System.Linq;
using UnityEngine;
using Westward.Content;
using Westward.Contracts;

namespace Westward.Data
{
    public sealed class RoomBookAsset : ScriptableObject
    {
        [Serializable]
        public sealed class Room
        {
            public int Id, District, TemplateId, ActiveTargetSeconds;
            public bool Fixed;
            public int[] ChunkIds, Packets, HazardIds;

            internal static Room From(RoomDef d) => new Room
            {
                Id = d.Id, District = d.District, TemplateId = d.TemplateId,
                ActiveTargetSeconds = d.ActiveTargetSeconds, Fixed = d.Fixed, ChunkIds = d.ChunkIds?.ToArray(),
                Packets = d.Packets?.ToArray(), HazardIds = d.HazardIds?.ToArray()
            };

            internal RoomDef ToDto() => new RoomDef
            {
                Id = Id, District = District, TemplateId = TemplateId,
                ActiveTargetSeconds = ActiveTargetSeconds, Fixed = Fixed, ChunkIds = ChunkIds?.ToArray(),
                Packets = Packets?.ToArray(), HazardIds = HazardIds?.ToArray()
            };
        }

        [Serializable]
        public sealed class Chunk
        {
            public int Id, Socket;
            public int[] PropIds, SpawnSlotIds;

            internal static Chunk From(ChunkDef d) => new Chunk
            {
                Id = d.Id, Socket = d.Socket, PropIds = d.PropIds?.ToArray(), SpawnSlotIds = d.SpawnSlotIds?.ToArray()
            };

            internal ChunkDef ToDto() => new ChunkDef
            {
                Id = Id, Socket = Socket, PropIds = PropIds?.ToArray(), SpawnSlotIds = SpawnSlotIds?.ToArray()
            };
        }

        public Room[] Rooms;
        public Chunk[] Chunks;
        public int[] FallbackRoomIds;

        public Round2Rows.RoomLayoutRow[] Layouts;
        public Round2Rows.ChunkLayoutRow[] MapChunks;

        public void LoadDefaults() => Load(CampaignRules.Create());

        public void Load(GameRules rules)
        {
            var book = rules.Rooms;
            var v3 = (rules as GameRulesV3)?.Round2;
            Layouts = v3?.Rooms.Select(Round2Rows.RoomLayoutRow.From).ToArray();
            MapChunks = v3?.Chunks.Select(Round2Rows.ChunkLayoutRow.From).ToArray();
            Rooms = book.Rooms.Select(Room.From).ToArray();
            Chunks = book.Chunks.Select(Chunk.From).ToArray();
            FallbackRoomIds = book.FallbackRoomIds?.ToArray();
        }

        internal RoomBook ToDto() => new RoomBook
        {
            Rooms = Rooms?.Select(r => r?.ToDto()).ToArray(),
            Chunks = Chunks?.Select(c => c?.ToDto()).ToArray(),
            FallbackRoomIds = FallbackRoomIds?.ToArray()
        };
    }
}
