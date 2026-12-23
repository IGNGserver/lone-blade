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
                ActiveTargetSeconds = d.ActiveTargetSeconds, Fixed = d.Fixed, ChunkIds = d.ChunkIds,
                Packets = d.Packets, HazardIds = d.HazardIds
            };

            internal RoomDef ToDto() => new RoomDef
            {
                Id = Id, District = District, TemplateId = TemplateId,
                ActiveTargetSeconds = ActiveTargetSeconds, Fixed = Fixed, ChunkIds = ChunkIds,
                Packets = Packets, HazardIds = HazardIds
            };
        }

        [Serializable]
        public sealed class Chunk
        {
            public int Id, Socket;
            public int[] PropIds, SpawnSlotIds;

            internal static Chunk From(ChunkDef d) => new Chunk
            {
                Id = d.Id, Socket = d.Socket, PropIds = d.PropIds, SpawnSlotIds = d.SpawnSlotIds
            };

            internal ChunkDef ToDto() => new ChunkDef
            {
                Id = Id, Socket = Socket, PropIds = PropIds, SpawnSlotIds = SpawnSlotIds
            };
        }

        public Room[] Rooms;
        public Chunk[] Chunks;
        public int[] FallbackRoomIds;

        public void LoadDefaults()
        {
            var book = CampaignRules.Create().Rooms;
            Rooms = book.Rooms.Select(Room.From).ToArray();
            Chunks = book.Chunks.Select(Chunk.From).ToArray();
            FallbackRoomIds = book.FallbackRoomIds;
        }

        internal RoomBook ToDto() => new RoomBook
        {
            Rooms = Rooms?.Select(r => r?.ToDto()).ToArray(),
            Chunks = Chunks?.Select(c => c?.ToDto()).ToArray(),
            FallbackRoomIds = FallbackRoomIds
        };
    }
}
