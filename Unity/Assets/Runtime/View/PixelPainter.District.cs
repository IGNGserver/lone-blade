using System;
using Westward.Contracts;

namespace Westward
{
    public sealed partial class PixelPainter
    {
        void District(Frame f)
        {
            int tick = f.Tick;
            draw(room <= 4 ? "tower" : room <= 8 ? "street" : "gate", 320, 180, 640, 360);
            if (room <= 4)
            {
                // Cold moon above the crenellations.
                draw("-", 183, 117, 41, 41, false, 0x99c3cb12, 45);
                for (int i = -3; i <= 3; i++)
                    draw("-", 183, 117 + 4 * i, 28 - 2 * i * i, 4, false, 0xb5cdd7ff);
                draw("-", 172, 124, 52, 2, false, 0x667990ff);
                draw("-", 202, 120, 27, 1, false, 0x8298a7ff);
                for (int x = 26; x < 640; x += 74)
                {
                    Box(x - 21, 264, x + 21, 292, 0x1d2b3aff);
                    Box(x - 21, 276, x + 21, 277, Ink);
                    Box(x - 5, 265, x - 4, 276, Ink);
                    Box(x + 8, 277, x + 9, 290, Ink);
                    Box(x - 22, 262, x + 22, 265, 0x556881ff);
                }
            }
            else if (room <= 8)
            {
                for (int x = 120; x < 600; x += 200)
                {
                    draw("-", x, 175, 58, 4, false, 0x743c26ff);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float at = x + side * 22;
                        draw("-", at, 187, 1, 21, false, 0xc07b53ff);
                        draw("-", at, 199, 22, 27, false, 0xffaa4218);
                        draw("-", at, 199, 9, 16, false, 0xa53520ff);
                        draw("-", at, 199, 13, 10, false, 0xf8792dff);
                        draw("-", at, 199, 5, 10, false, 0xffdb8bff);
                        draw("-", at, 210, 2, 6, false, 0xd96645ff);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    float x = 49 + 531 * i;
                    draw("-", x, 150, 6, 112, false, Ink);
                    for (float y = 100; y < 203; y += 14)
                        draw("-", x, y, 8, 4, false, 0x796c59ff);
                    draw(Flags[tick / 6 % 4], x - 18, 123, 39, 23);
                }
                if (f.Phase != RunPhase.Combat) return;
                for (int i = 0; i < f.ActorCount; i++)
                {
                    var a = f.Actors[i];
                    if (a.Kind != ActorKind.Boss || (a.Flags & 8) == 0) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = 512 + side * 62;
                        draw("dp_brazier", x, 206, 22, 26);
                        draw(Flames[tick / 6 % 4], x, 181, 24, 38);
                    }
                }
            }
        }

        // Fill only the missing seams. A shallow rear crossing stays visible
        // above the cut edge and a raised bridge can cover it as it moves.
        void Gaps()
        {
            if (floors.Count == 0) return;
            int lo = int.MaxValue, hi = int.MinValue;
            foreach (var s in floors)
            {
                if (Top(s) != 0 || s.Definition.Kind != SurfaceKind.Solid) continue;
                var r = Area(s);
                lo = Math.Min(lo, r.X0);
                hi = Math.Max(hi, r.X1);
            }
            for (int x = lo; x < hi;)
            {
                int next = hi, front = -16 * Unit;
                foreach (var s in floors)
                {
                    if (Top(s) != 0 || s.Definition.Kind != SurfaceKind.Solid) continue;
                    var r = Area(s);
                    if (r.X0 > x) next = Math.Min(next, r.X0);
                    if (r.X1 > x) next = Math.Min(next, r.X1);
                    if (r.X0 <= x && r.X1 > x) front = Math.Max(front, r.Z1);
                }
                if (front < WorldUnits.MaxZ)
                {
                    var a = Screen(Point(x, front));
                    var b = Screen(Point(next, front));
                    Box(a.X, a.FootY, b.X, 360, 0x090914ff);
                    Box(a.X, a.FootY, a.X + 3, 340, 0x2d2330ff);
                    Box(b.X - 3, a.FootY, b.X, 340, 0x2d2330ff);
                    float cx = (a.X + b.X) / 2;
                    if (b.X - a.X >= 14)
                        for (int sign = -1; sign <= 1; sign += 2)
                            Line(cx + sign * 5, 326, cx, 331, 0xce795bff, 2);
                }
                x = next;
            }
        }

        static MechanismView Mechanism(WorldFrame w, int id)
        {
            for (int i = 0; i < w.MechanismCount; i++)
            {
                var m = w.Mechanisms[i];
                if (m.Entity.Id == id && m.Entity.RoomInstance == w.RoomInstance) return m;
            }
            return default;
        }

        void Terrain(WorldFrame w)
        {
            Gaps();
            foreach (var s in floors)
            {
                var r = Area(s);
                int y = Top(s);
                var a = Screen(Point(r.X0, r.Z0, y));
                var b = Screen(Point(r.X1, r.Z1, y));
                var d = s.Definition;
                float l = a.X, t = a.FootY, right = b.X, front = b.FootY;
                bool baseLayer = y == 0 && d.Kind == SurfaceKind.Solid && d.MechanismId == 0;
                if (baseLayer)
                {
                    Box(l, t, right, front, room <= 4 ? 0x455973b8u : room <= 8 ? 0x614032aau : 0x37415088u);
                    Box(l, front - 2, right, front, 0x82715eff);
                    Box(l, t, right, t + 1, 0x91a7af77);
                    for (int x = (int)l + 23; x < right; x += 48)
                        draw("-", x, (front + t) / 2, 1, front - t, false, 0x150f1a4c);
                }
                else
                {
                    var m = d.MechanismId != 0 ? Mechanism(w, d.MechanismId) : default;
                    bool bridge = m.Kind == MechanismKind.Bridge;
                    bool brick = m.Kind == MechanismKind.Brick;
                    bool wood = room is >= 5 and <= 8 && !bridge;
                    uint face = wood ? 0x613622ffu : 0x253043ffu;
                    uint trim = wood ? 0xd6945bff : 0x95afbfff;
                    float thickness = Math.Min(32, Math.Max(3, d.Thickness / (float)Unit));
                    if (y >= 60 * Unit && right - l >= 28)
                    {
                        // Recessed timbers, with the bright lip marking the playable edge.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float post = side < 0 ? l + 8 : right - 8;
                            float baseY = Screen(Point(r.X0, r.Z1)).FootY;
                            Box(post - 3, front, post + 3, baseY, 0x351f1cb0);
                            Box(post - 2, front, post, baseY, 0xaf6942a0);
                            Line(post, front + 19, post - side * 12, front + 4, 0xae754aff, 3);
                            Line(post + side * 6, t + 2, post + side * 12, t - 3, Gold, 2);
                        }
                        trim = Gold;
                    }
                    Box(l, t, right, front + thickness, Ink);
                    Box(l + 1, t + 1, right - 1, front, wood ? 0x865337ff : 0x4d637aff);
                    if (wood && right - l > 4 && front - t > 5)
                        draw("cover_wood", (l + right) / 2, (front + t) / 2,
                            right - l - 2, front - t - 2, false, 0xffffff9e);
                    else if (!bridge && !brick && front - t > 13)
                        Box(l + 1, t + 8, right - 1, t + 9, 0x1a283780);
                    Box(l + 1, front + 1, right - 1, front + thickness - 1, face);
                    Box(l, t, right, t + 2, trim);
                    Box(l, front - 1, right, front + 1, trim);
                    if (wood && d.Kind == SurfaceKind.OneWay)
                        Box(l, t + 2, right, t + 5, 0x99351fff);
                    for (float x = l + 11; x < right; x += bridge ? 8 : 19)
                        Box(x, t + 2, x + 1, front - 1, face);
                    if (!bridge && !brick && d.Kind == SurfaceKind.OneWay)
                        for (float x = l + 3; x < right - 5; x += 9)
                            Box(x, front + 1, x + 5, front + 3, trim);
                    if (d.BlocksShots)
                    {
                        Box(l, front + thickness / 2, right, front + thickness / 2 + 1, Ink);
                        for (float x = l + 14; x < right; x += 23)
                            Box(x, front + 1, x + 1, front + thickness / 2, Ink);
                    }
                    if (bridge)
                    {
                        bool fixedUp = m.Phase == MechanismPhase.Held;
                        for (int side = 0; side < 2; side++)
                        {
                            float x = side == 0 ? l + 2 : right - 2;
                            Box(x - 1, 227, x + 1, front, 0x887869ff);
                            draw("-", x, front, 5, 5, false, fixedUp ? Jade : Ivory, 45);
                        }
                        if (fixedUp) Box(l, front - 2, right, front, Jade);
                        else if (m.Phase == MechanismPhase.Returning || m.Phase == MechanismPhase.Active)
                        {
                            float mid = (l + right) / 2;
                            float dir = m.Phase == MechanismPhase.Returning ? 1 : -1;
                            for (int side = -1; side <= 1; side += 2)
                                Line(mid + side * 6, t - 7, mid, t - 7 + dir * 5, Ivory, 2);
                        }
                    }
                    if (brick && (m.Phase == MechanismPhase.Warning || m.Phase == MechanismPhase.Active))
                    {
                        float mid = (l + right) / 2;
                        Line(mid, t, mid - 5, t + 6, Ink, 3);
                        Line(mid - 5, t + 6, mid + 3, front, Ink, 3);
                        Box(l, front, right, front + 2, Red);
                        draw("-", mid, t - 4, m.Phase == MechanismPhase.Active ? 5 : 3, 5, false, Red, 45);
                    }
                }
                if (w.Objective.Kind != ObjectiveKind.Hold || Map == null ||
                    w.Objective.Phase != ObjectivePhase.Active) continue;
                var zone = Map.Objective.Zone;
                int x0 = Math.Max(r.X0, zone.X0), x1 = Math.Min(r.X1, zone.X1);
                int z0 = Math.Max(r.Z0, zone.Z0), z1 = Math.Min(r.Z1, zone.Z1);
                if (x1 <= x0 || z1 <= z0) continue;
                var start = Screen(Point(x0, z0, y));
                var end = Screen(Point(x1, z1, y));
                bool inside = (w.Objective.Flags & ObjectiveFlags.InZone) != 0;
                Box(start.X, start.FootY, end.X, end.FootY, inside ? 0x5de9c23bu : 0x5de9c219u);
                Box(start.X, end.FootY - 2, end.X, end.FootY, Jade);
                Box(start.X, start.FootY, start.X + 2, end.FootY, Jade);
                Box(end.X - 2, start.FootY, end.X, end.FootY, Jade);
            }
        }

        void Gate(ExitView exit, int tick)
        {
            if (exit.Id == 0) return;
            float x = Snap(exit.X), y = Snap(exit.Y);
            bool locked = exit.State == ExitState.Locked;
            uint lintel = locked ? 0x958074ff : Jade;
            float height = room >= 9 ? 98 : 77;
            Box(x - 21, y - height, x + 21, y, locked ? Ink : 0x90d6dd77);
            for (int side = -1; side <= 1; side += 2)
            {
                draw("-", x + side * 22, y - height / 2, 6, height, false, Ink);
                draw("-", x + side * 21, y - height / 2, 2, height, false, lintel);
                draw("-", x + side * 22, y - height + 6, 8, 3, false, lintel);
            }
            draw("-", x, y - height, 57, 8, false, Ink);
            draw("-", x, y - height - 2, 57, 2, false, lintel);
            if (locked)
            {
                for (int i = -2; i <= 2; i++)
                    draw("-", x + i * 7, y - height / 2, 3, height - 8, false, 0x60423aff);
                draw("-", x, y - 31, 45, 5, false, 0xb38158ff);
                draw("-", x, y - height + 12, 39, 3, false, 0x55322dff);
                draw("-", x, y - 10, 39, 3, false, 0x55322dff);
                Lock(x, y - 27);
                return;
            }
            draw(Flags[tick / 6 % 4], x - 10, y - height - 12, 35, 20);
            draw("-", x, y, 44, exit.CanUse ? 4 : 2, false, lintel);
            if (exit.State == ExitState.Ready)
                for (int side = -1; side <= 1; side += 2)
                    Line(x - 5, y - 32 + 8 * side, x + 4, y - 32, exit.CanUse ? Ivory : Jade, 3);
        }

        void Lock(float x, float y)
        {
            draw("-", x, y - 9, 10, 10, false, Ivory);
            draw("-", x, y - 9, 6, 6, false, Ink);
            draw("-", x, y - 3, 15, 11, false, 0xd99951ff);
            draw("-", x, y - 3, 3, 6, false, Ink);
        }

        void Key(float x, float y)
        {
            draw("-", x - 5, y, 8, 8, false, Jade, 45);
            draw("-", x - 5, y, 4, 4, false, Ink, 45);
            draw("-", x + 5, y, 13, 3, false, Jade);
            draw("-", x + 10, y + 3, 3, 5, false, Jade);
        }

        void Objective(Figure item, Frame f, ScreenPoint p)
        {
            var b = f.World.Bodies[item.Index];
            float x = p.X, y = p.FootY, h = 36;
            PropView prop = default;
            for (int i = 0; i < f.PropCount; i++)
                if (f.Props[i].Id == b.Entity.Id) { prop = f.Props[i]; break; }
            switch (b.Entity.Kind)
            {
                case EntityKind.Pickup:
                    if (prop.Kind == PropKind.Ammo || prop.Kind == PropKind.Medicine)
                    {
                        prop.X = x; prop.Y = y;
                        Prop(prop, f.Tick);
                        return;
                    }
                    if (Same(b.Entity, f.World.Objective.Critical)) Key(x, y - 12);
                    else
                    {
                        draw("-", x, y - 13, 15, 15, false, 0x915e33ff, 45);
                        draw("-", x, y - 13, 11, 11, false, Ivory, 45);
                        draw("-", x, y - 13, 5, 5, false, Ink);
                    }
                    h = 27;
                    break;
                case EntityKind.Objective:
                    draw("-", x, y - 13, 5, 26, false, Ink);
                    draw("-", x, y - 12, 2, 24, false, 0x957664ff);
                    draw("-", x, y - 27, 15, 16, false, Ink);
                    bool lit = b.Height == 0;
                    draw("-", x, y - 27, 11, 12, false, lit ? 0xff8738ff : 0x55516aff);
                    if (lit)
                    {
                        draw(Flames[f.Tick / 6 % 4], x, y - 32, 13, 20);
                        return;
                    }
                    h = 41;
                    break;
                case EntityKind.Prop:
                    if (room == 9)
                    {
                        Box(x - 10, y - 28, x + 10, y, 0x575361ff);
                        for (int j = 0; j < 3; j++) draw("-", x, y - j * 10, 22, 2, false, Ink);
                        draw("dp_brazier", x, y - 31, 24, 28);
                        draw(Flames[f.Tick / 6 % 4], x, y - 48, 21, 29);
                        h = 65;
                    }
                    else if (room == 6)
                    {
                        draw("cover_wood", x, y - 17, 39, 20);
                        for (int j = -1; j <= 1; j += 2)
                        {
                            draw("-", x + j * 12, y - 5, 9, 9, false, Ink, 45);
                            draw("-", x + j * 12, y - 5, 4, 4, false, Ivory, 45);
                        }
                        h = 33;
                    }
                    else
                    {
                        draw("cover_wood", x, y - 11, 26, 22);
                        Lock(x, y - 15);
                    }
                    int total = 0;
                    if (Map != null)
                        for (int i = 0; i < Map.Targets.Count; i++)
                            if (Map.Targets[i].Id == b.Entity.Id) total = Map.Targets[i].Durability;
                    if (prop.Durability > 0 && total > 0)
                    {
                        draw("-", x, y - h, 22, 4, false, Ink);
                        Box(x - 10, y - h - 1, x - 10 + Snap(20 * Fraction(prop.Durability / (float)total)),
                            y - h + 1, Ivory);
                        h += 6;
                    }
                    break;
                default: return;
            }
            draw("-", x, y - h - 4, 8, 8, false, Ink, 45);
            draw("-", x, y - h - 4, 5, 5, false, Jade, 45);
        }

        void Device(MechanismView m, ScreenPoint p, int tick)
        {
            float x = p.X, y = p.FootY;
            float width = 24;
            int period = 0;
            if (Map != null)
                for (int i = 0; i < Map.Mechanisms.Count; i++)
                {
                    var def = Map.Mechanisms[i];
                    if (def.Id != m.Entity.Id) continue;
                    width = Math.Max(1, (def.Area.X1 - def.Area.X0) / (float)Unit);
                    period = def.PeriodTicks;
                    break;
                }
            bool held = m.Phase == MechanismPhase.Held;
            bool warning = m.Phase == MechanismPhase.Warning;
            bool active = m.Phase == MechanismPhase.Active;
            switch (m.Kind)
            {
                case MechanismKind.Winch:
                    draw("winch", x, y - 11, 27, 23);
                    draw("-", x, y - 13, 5, 5, false, Jade, 45);
                    break;
                case MechanismKind.Lever:
                    draw("-", x, y - 3, 18, 6, false, Ink);
                    Line(x, y - 5, x + 7, y - 20, Ivory, 3);
                    draw("-", x + 7, y - 20, 7, 7, false, Jade, 45);
                    break;
                case MechanismKind.Plate:
                    draw("-", x, y, width, 6, false, Ink);
                    draw("-", x, y - (held ? 0 : 3), width, 3, false, held ? Jade : Ivory);
                    break;
                case MechanismKind.Spring:
                    draw("-", x, y, width, 5, false, Ink);
                    draw("-", x, y - 3, width, 4, false, 0xcd502eff);
                    for (int j = -1; j <= 1; j += 2) Line(x, y - 13, x + j * 5, y - 8, Ivory, 2);
                    break;
                case MechanismKind.Barrel:
                    if (!active) Prop(new PropView { X = x, Y = y, Kind = PropKind.Barrel,
                        State = warning ? PropState.Fuse : PropState.Idle, TicksRemaining = m.RemainingTicks }, tick);
                    break;
                case MechanismKind.Brazier:
                    draw("dp_brazier", x, y - 12, 20, 24);
                    if (warning || active) draw(Flames[tick / 6 % 4], x, y - 22, 16, 20);
                    break;
                case MechanismKind.Mud:
                    if (m.Phase == MechanismPhase.Idle && m.ActivationId == 0 || held || active)
                    {
                        draw("-", x, y, width, 9, false, 0x4b2f28d0);
                        for (int k = -1; k <= 1; k++) draw("-", x + k * 22, y + k * 2, 9, 1, false, 0xc59475ef);
                    }
                    break;
                case MechanismKind.Smoke:
                    if (active || held || period == 0 && m.ActivationId == 0)
                        for (int k = -2; k <= 2; k++)
                            draw("-", x + k * width / 6, y - 16 - ((k + 2) % 2) * 11, 24, 24, false, 0x9ca7be72, 45);
                    break;
                case MechanismKind.ArrowWall:
                    draw("-", x, y, 10, 15, false, Ink);
                    draw("-", x, y, 5, 8, false, warning ? Red : 0x796960ff);
                    break;
                case MechanismKind.Log:
                    draw("-", x, y - 6, 17, 12, false, 0x613726ff);
                    draw("-", x, y - 6, 7, 8, false, 0xb97946ff);
                    break;
                case MechanismKind.FallingFire:
                case MechanismKind.FallingBrick:
                    draw("-", x, y, 22, 9, false, warning ? Red : 0x5d5962ff);
                    break;
            }
        }
    }
}
