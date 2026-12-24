using System;
using System.Linq;
using Westward.Contracts;
using Westward.Content;

static class InvalidChecks
{
    const int P = 256;
    static void MustFail(Action action, string text)
    {
        try { action(); }
        catch (ArgumentException ex) when (ex.Message.Contains(text)) { return; }
        throw new Exception("expected rejection " + text);
    }

    internal static void Run(CompiledRules compiled)
    {
        var compiler = new RulesCompiler();
        var rules = CampaignRules.CreateRound2();
        var good = rules.Round2;
        int rejected = 0;
        void Reject(string path, Action<Round2Book> breakIt)
        {
            rules.Round2 = Round2Validation.Copy(good);
            breakIt(rules.Round2);
            MustFail(() => compiler.Compile(rules), path);
            rejected++;
        }
        Reject("Chunks[101].Seam", b => b.Chunks[2].Left.Clearance = 41 * P);
        Reject("Chunks[101].Seam", b => b.Chunks[2].Left.TopY = 100 * P);
        Reject("Chunks[101]", b => b.Chunks[2].Anchors = null);
        Reject("Rooms[1].MapId", b => b.Rooms[0].MapId = 112);
        Reject("Rooms[6].Mechanisms", b => b.Rooms[5].Mechanisms = null);
        Reject("Rooms[1].Edges", b => b.Rooms[0].Edges[0].ToAnchor = 90);
        Reject("Rooms[6].SafeRoute", b => b.Rooms[5].SafeRoute[0].Ticks++);
        Reject("Rooms[6].SafeRoute", b => b.Rooms[5].SafeRoute[0].Input.X = float.NaN);
        Reject("Rooms[1].SafeRoute", b => b.Rooms[0].SafeRoute = Array.Empty<RouteStep>());
        Reject("Rooms[4].Objective.DropAnchorId", b => b.Rooms[3].Objective.DropAnchorId = 404);
        Reject("Rooms[8].Anchors", b => b.Rooms[7].Anchors.SingleIndex(30).Foot.Y = 100 * P);
        Reject("Rooms[4].Objective key pickup order", b => b.Rooms[3].Objective.DropAnchorId = 10);
        Reject("Rooms[9].Spawns", b => b.Rooms[8].Spawns = b.Rooms[8].Spawns.Take(1).ToArray());
        Reject("Rooms[4].Spawns", b => b.Rooms[3].Spawns[1].AnchorId = 2);
        Reject("Rooms[1].Anchors", b =>
        {
            var r = b.Rooms[0];
            var roof = r.Surfaces[0];
            roof.Id = 83;
            roof.TopY = 50 * P;
            r.Surfaces = r.Surfaces.Append(roof).ToArray();
        });
        Reject("Rooms[6].Mechanisms[31].Actuator", b => b.Rooms[5].Mechanisms[0].Travel.Y = 0);
        Reject("Rooms[6].Mechanisms[31].Actuator", b => b.Rooms[5].Links = Array.Empty<MechanismLink>());
        Reject("Rooms[6].Mechanisms[31].Actuator", b => b.Rooms[5].Links[1].Action = MechanismAction.Hold);
        Reject("Rooms[6].Links", b => b.Rooms[5].Links[5].SensorId = 404);
        Reject("Rooms[1].Anchors", b => b.Rooms[0].Anchors[1].Foot = b.Rooms[0].Entry.Foot);
        Reject("Rooms[6].Links", b => b.Rooms[5].Links[0].DelayTicks = 0);
        Reject("Rooms[1].Mechanisms", b => b.Rooms[0].Mechanisms[0].WarningTicks = 1);
        Reject("Rooms[3].Objective.Zone", b => b.Rooms[2].Objective.Zone = default);
        Reject("Rooms[10].Objective", b => b.Rooms[9].Objective.DurationTicks = 26);
        Reject("Rooms[12].Director", b => b.Rooms[11].Director.Duel = false);
        Reject("Rooms[9].Director", b => b.Rooms[8].Director.SafeStartTicks = 0);
        Reject("Rooms[1].Director", b => b.Rooms[0].Director.MarkerTicks = 44);
        Reject("Rooms[6].Targets", b => b.Rooms[5].Targets[0].Durability = 0);
        Reject("Rooms[7].Targets", b => b.Rooms[6].Targets[1].Id = 10);
        Reject("Rooms[7].Targets", b => b.Rooms[6].Targets[2].AnchorId = 99);
        Reject("Enemies[5].Actor", b => b.Enemies[4].Actor = ActorKind.Boss);
        Reject("Enemies[2].Motion", b => b.Enemies[1].Motion.Gravity = 0);
        Reject("Attacks[100].OwnerEnemyId", b => b.Attacks[8].OwnerEnemyId = 4);
        Reject("Attacks[101].Shape", b => b.Attacks[9].Shape = ShapeKind.Bayonet);
        Reject("Attacks[1].Volume", b => b.Attacks[0].HalfDepth = 0);
        Reject("Attacks[5]", b => b.Attacks[9].AttackId = 5);
        rules.Round2 = null;
        MustFail(() => compiler.Compile(rules), "Round2");
        rules.Round2 = good;
        rules.Revision = 2;
        MustFail(() => compiler.Compile(rules), "Revision");
        rules.Revision = 3;
        rules.Enemies.Enemies[4].Attacks[0].Id = 5;
        MustFail(() => compiler.Compile(rules), "invalid for enemy");
        MustFail(() => new RoomPlanner(compiled), "Round2Planner");
        MustFail(() => new Round2Planner(compiled, 1, 3), "tier");
        MustFail(() => new Round2Planner(compiled, 1).Open(13), "roomId");
        // Standalone physical dead end: a 72 px drop can be entered but the
        // next/return jump to the sole exit cannot be made with the default kit.
        var a = new Anchor { Id = 1, SurfaceId = 1, Foot = new WorldPoint { X = 90 * P, Y = 72 * P } };
        var btm = new Anchor { Id = 2, SurfaceId = 2, Foot = new WorldPoint { X = 236 * P } };
        var pit = new RoomLayout {
            Entry = a, Door = btm, Anchors = new[] { a, btm },
            Surfaces = new[] {
                new SurfaceDef { Id = 1, TopY = 72*P, Thickness = 72*P,
                    Bounds = new XZRect { X0 = 20*P,X1 = 140*P,Z0 = -16*P,Z1 = 16*P } },
                new SurfaceDef { Id = 2, Thickness = 12*P,
                    Bounds = new XZRect { X0 = 140*P,X1 = 620*P,Z0 = -16*P,Z1 = 16*P } }
            }, Mechanisms = Array.Empty<MechanismDef>(), Targets = Array.Empty<ObjectiveTarget>()
        };
        MustFail(() => RouteProof.Build(pit), "2->1 no return");
        pit.Entry = btm;
        pit.Door = a;
        pit.Anchors = new[] { btm, a };
        pit.Targets = new[] { new ObjectiveTarget { AnchorId = btm.Id, Kind = EntityKind.Objective } };
        MustFail(() => RouteProof.Build(pit), "2->1 unreachable");
        Console.WriteLine($"PASS M2 {rejected} invalid book rows, version/owner/entry guards, one-way pit and stranded lamp");
    }

    static ref Anchor SingleIndex(this Anchor[] anchors, int id) =>
        ref anchors[Array.FindIndex(anchors, a => a.Id == id)];
}
