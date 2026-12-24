using System;
using Westward.Contracts;

namespace Westward.Sim
{
    internal sealed class NavigationState
    {
        public RouteStep[] Route;
        public int Segment, Age, Topology, NextSearch, Goal, StopUntil;
        public int Dash, Distance, RideUntil, RideAgain;
        public bool Returning;
    }

    public sealed partial class CombatSim
    {
        struct Leg
        {
            public int From, To, Cost;
            public RouteStep[] Route;
        }

        Leg[][] routes;
        int[] costs, first;
        bool[] visited;
        int liftIndex;

        void BeginNavigation()
        {
            routes = new Leg[rules.Round2.Enemies.Length][];
            costs = new int[map.Anchors.Count];
            first = new int[costs.Length];
            visited = new bool[costs.Length];
            liftIndex = -1;
            for (int i = 0; i < map.Mechanisms.Count; i++)
            {
                var d = map.Mechanisms[i];
                if (d.Kind == MechanismKind.Bridge && d.Origin.Y == 0 && d.Travel.Y > 0) liftIndex = i;
            }
        }

        bool Connected(int id, int enemyId)
        {
            int node = NodeIndex(id);
            foreach (var edge in Legs(Ability(enemyId)))
                if (edge.Route != null && edge.From == node && Supported(map.Anchors[edge.To])) return true;
            return false;
        }

        int NodeIndex(int id)
        {
            for (int i = 0; i < map.Anchors.Count; i++) if (map.Anchors[i].Id == id) return i;
            throw new ArgumentException(nameof(id));
        }

        // Cached per (blueprint, ability), never per actor or per search.
        // Only M2 certificates made with this actor's actual speed are usable.
        Leg[] Legs(EnemyMotion ability)
        {
            int index = 0;
            while (rules.Round2.Enemies[index].EnemyId != ability.EnemyId) index++;
            if (routes[index] != null) return routes[index];
            var result = new Leg[map.Edges.Count];
            for (int i = 0; i < result.Length; i++)
            {
                var edge = map.Edges[i];
                if (edge.Clearance < ability.Motion.StandingHeight ||
                    edge.Travel == TravelKind.Jump && !ability.CanJump ||
                    edge.Travel == TravelKind.Ride && !ability.CanRide ||
                    !round2.Traverse(map, edge, ability, out var steps) || steps.Length == 0) continue;
                int cost = 0;
                foreach (var step in steps) cost += step.Ticks;
                result[i] = new Leg { From = NodeIndex(edge.FromAnchor), To = NodeIndex(edge.ToAnchor),
                    Cost = cost, Route = steps };
            }
            return routes[index] = result;
        }

        static int Distance(WorldPoint a, WorldPoint b) =>
            Math.Abs(a.X - b.X) + 2 * Math.Abs(a.Z - b.Z) + 4 * Math.Abs(a.Y - b.Y);

        static float Axis(int delta, int speed) => Math.Max(-1f, Math.Min(1f, delta * 60f / (speed * P)));

        static TickInput Toward(Actor e, WorldPoint p) => new TickInput {
            X = Axis(p.X - e.Foot.X, e.Spec.WalkPixelsPerSecond),
            Y = Axis(p.Z - e.Foot.Z, e.Spec.DepthPixelsPerSecond)
        };

        // Prefer a reachable interception point when the target's platform
        // is beyond this actor's jump or would require a missing bridge.
        void Search(Actor e, WorldPoint destination)
        {
            var nav = e.Navigation;
            nav.NextSearch = tick + 12 + e.Id % 3;
            nav.Topology = World.TopologyVersion;
            nav.Goal = 0;
            int start = -1, nearest = int.MaxValue;
            for (int i = 0; i < costs.Length; i++)
            {
                var a = map.Anchors[i];
                costs[i] = int.MaxValue;
                first[i] = -1;
                visited[i] = false;
                if (a.SurfaceId != e.Body.SupportId || !Supported(a)) continue;
                int d = Distance(a.Foot, e.Foot);
                if (d < nearest) { start = i; nearest = d; }
            }
            if (start < 0) return;
            if (nearest > P / 4) { nav.Goal = map.Anchors[start].Id; return; }
            costs[start] = 0;
            var legs = Legs(e.Ability);
            int best = start, bestScore = int.MaxValue;
            for (int n = 0; n < Math.Min(32, costs.Length); n++)
            {
                int at = -1;
                for (int i = 0; i < costs.Length; i++)
                    if (!visited[i] && costs[i] != int.MaxValue && (at < 0 || costs[i] < costs[at])) at = i;
                if (at < 0) break;
                visited[at] = true;
                var p = map.Anchors[at].Foot;
                int score = Distance(p, destination) + costs[at] * 16;
                if (score < bestScore) { bestScore = score; best = at; }
                for (int i = 0; i < legs.Length; i++)
                {
                    ref readonly var edge = ref legs[i];
                    if (edge.Route == null || edge.From != at || visited[edge.To]) continue;
                    var to = map.Anchors[edge.To];
                    if (!Supported(to)) continue;
                    int totalCost = costs[at] + edge.Cost + (DangerAt(to.Foot, edge.Cost) ? 120 : 0);
                    if (totalCost >= costs[edge.To]) continue;
                    costs[edge.To] = totalCost;
                    first[edge.To] = at == start ? i : first[at];
                }
            }
            if (first[best] < 0)
            {
                if (e.Critical) { nav.Returning = !nav.Returning; nav.StopUntil = tick + 60; }
                return;
            }
            nav.Route = legs[first[best]].Route;
            nav.Segment = nav.Age = 0;
        }

        // Coplanar ground wins the M1 tie by surface ID. Boarding selects the
        // overlapping deck without changing the foot or imparting velocity.
        bool Board(Actor e)
        {
            if (liftIndex < 0 || e.Body.SupportId == 0 || e != player && !e.Ability.CanRide) return false;
            var lift = map.Mechanisms[liftIndex];
            foreach (ref readonly var s in World.Surfaces)
            {
                if (!s.Enabled || s.Definition.Id != lift.SurfaceId || s.Definition.TopY + s.Offset.Y != e.Foot.Y ||
                    s.Offset.Y != 0 || !Within(lift.Area, e.Foot)) continue;
                e.Body.SupportId = lift.SurfaceId;
                return true;
            }
            return false;
        }

        bool Riding(Actor e, out TickInput intent)
        {
            intent = default;
            if (liftIndex < 0 || !e.Ability.CanRide || !e.Critical) return false;
            var nav = e.Navigation;
            var lift = map.Mechanisms[liftIndex];
            if (tick < nav.RideUntil && e.Body.SupportId == lift.SurfaceId) return true;
            if (tick < nav.RideAgain || e.Foot.Y != 0 || e.Body.SupportId == 0 ||
                e == boss && player.Foot.Y < 20 * P && moveIndex != 1) return false;
            foreach (ref readonly var surface in World.Surfaces)
                if (surface.Definition.Id == lift.SurfaceId && surface.Offset.Y != 0) return false;
            if (e.Foot.X < lift.Area.X0) return false;
            nav.Route = null;
            if (Distance(e.Foot, lift.Origin) > 3 * P)
            {
                intent = Toward(e, lift.Origin);
                return true;
            }
            if (!Board(e)) return false;
            devices.Signal(lift.Id, SensorKind.Interact, e.Entity);
            nav.RideUntil = tick + 100;
            nav.RideAgain = tick + 540;
            return true;
        }

        TickInput Navigate(Actor e)
        {
            var nav = e.Navigation;
            if (e.Booking != 0 || tick < e.Ready || e == boss && tick < restUntil) return default;
            if (Riding(e, out var ride)) return ride;
            if (nav.Route != null && nav.Topology != World.TopologyVersion && e.Body.SupportId != 0)
            {
                nav.Route = null;
                nav.NextSearch = 0;
            }
            bool patrol = e.Critical && e != boss;
            var dest = player.Foot;
            if (patrol)
            {
                if (tick < nav.StopUntil) return default;
                dest = nav.Returning ? AnchorAt(90).Foot : goals[0].At.Foot;
                if (Distance(dest, e.Foot) < 3 * P)
                {
                    nav.Returning = !nav.Returning;
                    nav.StopUntil = tick + 60;
                    nav.Route = null;
                    return default;
                }
            }
            int dx = Math.Abs(e.Foot.X - dest.X);
            bool ranged = e.Def.Kind == EnemyKind.Gunner || e.Def.Kind == EnemyKind.Thrower || e == boss;
            bool low = e == boss && DuelMove().Shape == ShapeKind.Bayonet;
            int preferred = low ? 100 : e.Def.PreferRange;
            bool visible = !Blocked(Lift(e.Foot, 26 * P), Lift(dest, 20 * P), out _);
            bool reachable = ranged && !low || Math.Abs(e.Foot.Y - dest.Y) < 14 * P;
            if (!patrol && visible && reachable && dx <= preferred * P && e.Body.SupportId != 0)
            {
                nav.Route = null;
                return new TickInput { Y = Axis(dest.Z - e.Foot.Z, e.Spec.DepthPixelsPerSecond) };
            }
            if (nav.Route == null)
            {
                if (e.Body.SupportId == 0) return new TickInput { JumpHeld = true };
                if (!patrol && e.Body.SupportId == player.Body.SupportId && visible ||
                    e.Body.SupportId == (liftIndex >= 0 ? map.Mechanisms[liftIndex].SurfaceId : -1))
                    return Toward(e, dest);
                if (tick >= nav.NextSearch || nav.Topology != World.TopologyVersion) Search(e, dest);
                if (nav.Route == null)
                    return nav.Goal != 0 ? Toward(e, AnchorAt(nav.Goal).Foot) :
                        new TickInput { Y = Axis(dest.Z - e.Foot.Z, e.Spec.DepthPixelsPerSecond) };
            }
            var step = nav.Route[nav.Segment];
            if (++nav.Age >= step.Ticks)
            {
                nav.Age = 0;
                if (++nav.Segment == nav.Route.Length) { nav.Route = null; nav.NextSearch = 0; }
            }
            return step.Input;
        }

        void MoveEnemy(Actor e)
        {
            e.Before = e.Foot;
            var nav = e.Navigation;
            var spec = e.Spec;
            TickInput intent;
            if (nav.Dash > 0)
            {
                intent = new TickInput { X = e.Facing };
                spec.WalkPixelsPerSecond = nav.Distance * SimTime.Hz / DashTicks;
                nav.Dash--;
            }
            else intent = Navigate(e);
            var result = locomotion.Step(spec, e.Body, intent, World, ref e.Memory, out _, devices.InMud(e.Body));
            devices.Bounce(ref result);
            e.Body = result.Body;
            if ((result.Contacts & Contacts.OutOfBounds) != 0)
            {
                Strike(e, e.Hp, default, Activation());
                return;
            }
            Board(e);
            Landed(e, result);
            if (e.Booking != 0 || e.Def.Kind == EnemyKind.Shield && tick < e.TurnAt)
                e.Body.Facing = e.Facing;
            else if (e.Foot.X != player.Foot.X && nav.Dash == 0)
            {
                e.Body.Facing = Math.Sign(player.Foot.X - e.Foot.X);
                if (e.Def.Kind == EnemyKind.Shield) e.TurnAt = tick + 30;
            }
            Project(e);
            if (e.Booking == 0 && nav.Dash == 0)
                e.SetPose(tick < e.Recovery ? ActorPose.Recover :
                    intent.X != 0 || intent.Y != 0 ? ActorPose.Walk : ActorPose.Idle, tick);
        }
    }
}
