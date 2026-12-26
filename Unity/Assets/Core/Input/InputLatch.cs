using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    // Sample both devices even when only one owns the frame. A stale hold or
    // stick jitter must not reclaim control after the new owner lets go.
    internal sealed class InputOwner
    {
        bool padOwner, blockPad, blockKeys;
        InputFrame lastKeys, lastPad;

        public bool PadUsing => padOwner && lastPad.UseHeld;

        public void ResetPad()
        {
            blockPad = true;
            lastPad = default;
        }

        public void Suspend()
        {
            ResetPad();
            blockKeys = true;
            lastKeys = default;
        }

        internal static bool Active(in InputFrame f) => f.X != 0 || f.Y != 0 || f.AimX != 0 ||
            f.TargetNavX != 0 || f.TargetNavY != 0 || f.JumpPressed || f.JumpHeld || f.SlidePressed ||
            f.Point || f.Fire || f.UseHeld || f.Roll || f.Pause || f.Use || f.NavEdge != 0 || f.Pick != 0;

        static bool Fresh(in InputFrame now, in InputFrame last) =>
            now.Pause || now.Use || now.Roll || now.JumpPressed || now.SlidePressed ||
            now.TargetNavX != 0 || now.TargetNavY != 0 || now.NavEdge != 0 || now.Pick != 0 ||
            (now.Fire && !last.Fire) ||
            (now.Point && !last.Point) || (now.UseHeld && !last.UseHeld) ||
            (now.AimX != 0 && !now.Point && (last.AimX == 0 || now.AimX * last.AimX < 0)) ||
            ((now.X != 0 || now.Y != 0) && last.X == 0 && last.Y == 0);

        public InputFrame Select(InputFrame keys, InputFrame pad, bool keyPress = false,
            bool padPress = false, bool padHeld = false, bool keysHeld = false)
        {
            if (blockKeys)
            {
                blockKeys = keysHeld || Active(keys);
                keys = default;
                keyPress = false;
            }
            if (blockPad)
            {
                // Slide, roll and pause are edge-only on the wire. Check their physical
                // holds too, including a D-pad opposing the left stick.
                blockPad = padHeld || Active(pad);
                pad = default;
                padPress = false;
            }
            if (keys.Pause || (!pad.Pause && (keyPress || Fresh(keys, lastKeys)))) padOwner = false;
            else if (padPress || Fresh(pad, lastPad)) padOwner = true;
            lastKeys = keys;
            lastPad = pad;
            return padOwner ? pad : keys;
        }
    }

    // Push opens a display-frame budget. The caller owns the 60 Hz clock and may
    // request zero ticks. Preserve short taps in order without queuing idle frames.
    public sealed class InputLatch : IInputLatch
    {
        readonly Queue<(InputFrame Frame, bool Released)> pending = new(SimTime.MaxCatchUpTicks);
        readonly bool round2, round3;
        InputFrame held;
        int budget, rollRemaining;
        bool blocked, enteringMenu, lost, interrupt, pause, buffered;

        public InputLatch(int version = WatchReadV2.Version)
        {
            if (version != WatchReadV2.Version && version != WatchReadV3.Version && version != WatchReadV4.Version)
                throw new System.ArgumentOutOfRangeException(nameof(version));
            round2 = version >= WatchReadV3.Version;
            round3 = version == WatchReadV4.Version;
        }

        // Set from Frame.Exit.CanUse before each tick. The wire has no world state.
        public bool CanExit { get; set; }

        public void SetRollRemaining(int ticks) => rollRemaining = ticks > 0 ? ticks : 0;
        public void EnterOverlay() => Reset(menu:true);
        public void LeaveOverlay() => Reset();

        sbyte MenuEdge(in InputFrame frame) =>
            !round3 || frame.NavEdge != 0 ? frame.NavEdge :
            frame.TargetNavY != 0 ? frame.TargetNavY : frame.TargetNavX;

        void Reset(bool menu = false)
        {
            enteringMenu = menu;
            held = default;
            pending.Clear();
            budget = rollRemaining = 0;
            blocked = true;
            buffered = pause = CanExit = false;
        }

        public void Push(in InputFrame raw, bool focusLost)
        {
            bool loss = focusLost || raw.Interrupt;
            if (loss || raw.Pause)
            {
                Reset();
                interrupt |= loss && !lost;
                pause = !loss && !interrupt;
            }
            if (loss) lost = true;
            budget = SimTime.MaxCatchUpTicks;
            if (loss || interrupt || pause) return;

            bool target = round3 && (raw.TargetNavX != 0 || raw.TargetNavY != 0);
            if (blocked)
            {
                // A new navigation edge or card tap may still operate a menu.
                // Neither can re-arm held gameplay actions.
                bool menu = enteringMenu && !lost;
                blocked = (target && !menu) || raw.X != 0 || raw.Y != 0 || raw.AimX != 0 || raw.Point ||
                    raw.Fire || raw.UseHeld || raw.Roll || raw.JumpPressed || raw.JumpHeld || raw.SlidePressed;
                if (!blocked) lost = false;
                sbyte nav = menu ? MenuEdge(raw) : raw.NavEdge;
                if (nav != 0 || raw.Pick != 0)
                    pending.Enqueue((new InputFrame { NavEdge = nav, Pick = raw.Pick }, false));
                return;
            }

            // Derive release at sampling time. A quick tap can have both edges,
            // even if no sim tick ran while the button was down.
            bool released = round2 && !raw.UseHeld && (held.UseHeld || raw.Use);
            if (target || raw.Use || released || raw.Roll || raw.JumpPressed || raw.SlidePressed ||
                raw.NavEdge != 0 || raw.Pick != 0 || (raw.Fire && !held.Fire))
                pending.Enqueue((raw, released));
            held = raw;
            held.Use = held.Roll = held.JumpPressed = held.SlidePressed = false;
            held.TargetNavX = held.TargetNavY = held.NavEdge = 0;
            held.Pick = 0;
        }

        public bool TryTick(int simTick, bool overlay, out TickInput input)
        {
            input = default;
            if (budget == 0) return false;
            budget--;

            if (interrupt || pause)
            {
                input.Interrupt = interrupt;
                input.PausePressed = !interrupt && pause;
                interrupt = pause = false;
                return true;
            }

            var (sample, released) = pending.Count > 0 ? pending.Dequeue() : (held, false);
            if (overlay)
            {
                input.Pick = sample.Pick;
                if (input.Pick == 0)
                {
                    input.NavEdge = MenuEdge(sample);
                    input.UsePressed = input.NavEdge == 0 && sample.Use;
                }
                return true;
            }

            input.X = sample.X;
            input.Y = sample.Y;
            if (CanExit && sample.Use)
            {
                input.UsePressed = true;
                return true;
            }

            if (round3)
            {
                input.TargetNavX = sample.TargetNavX;
                input.TargetNavY = sample.TargetNavY;
            }
            if (round2)
            {
                // Sim owns jump/slide arbitration, grace periods and use + fire.
                input.JumpPressed = sample.JumpPressed;
                input.JumpHeld = sample.JumpHeld;
                input.SlidePressed = sample.SlidePressed;
                input.UseReleased = released;
            }
            else if (rollRemaining == 0 && (buffered || sample.Roll))
            {
                input.RollExitBuffered = buffered;
                input.RollPressed = !buffered;
                buffered = false;
                return true;
            }
            else if (sample.Roll && rollRemaining <= SimTime.RollExitBufferTicks) buffered = true;

            input.AimX = sample.AimX;
            input.AimY = sample.AimY;
            input.Point = sample.Point;
            input.FireHeld = sample.Fire;
            // Only V2 consumes a reload press here.
            input.UseHeld = sample.UseHeld;
            input.UsePressed = sample.Use && (round2 || !sample.Fire);
            return true;
        }
    }
}
