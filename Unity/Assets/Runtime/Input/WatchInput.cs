using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Westward.Contracts;

namespace Westward
{
    public sealed class WatchInput : MonoBehaviour
    {
        public WatchViewport viewport;
        public bool Hosted { get; private set; }

        readonly BrowserHost host = new BrowserHost();
        readonly NativeInput native = new NativeInput();
        int sampled = -1, sampledVersion, presented = -1;
        InputFrame frame;

        void OnEnable() => InputSystem.onDeviceChange += native.DeviceChanged;
        void OnDisable()
        {
            InputSystem.onDeviceChange -= native.DeviceChanged;
            native.Suspend();
        }

        // WatchPlayer supplies the interrupt. Only discard device state here.
        void OnApplicationFocus(bool focused) { if (!focused) native.Suspend(); }
        void OnApplicationPause(bool paused) { if (paused) native.Suspend(); }

        // Pass WatchHudV2.PickAt only on card screens. Its coordinates are screen pixels.
        public InputFrame SampleV2(bool menu, Func<Rect, Vector2, byte> pickAt = null) =>
            Read(menu, pickAt, WatchReadV2.Version);

        public InputFrame SampleV3(bool menu, Func<Rect, Vector2, byte> pickAt = null) =>
            Read(menu, pickAt, WatchReadV3.Version);

        public InputFrame SampleV4(bool menu, Func<Rect, Vector2, byte> pickAt = null) =>
            Read(menu, pickAt, WatchReadV4.Version);

        public void PresentV3(HudModel model) => Present(model, WatchReadV3.Version);
        public void PresentV4(HudModel model) => Present(model, WatchReadV4.Version);

        void Present(HudModel model, int version)
        {
            if (!Hosted || sampled != Time.frameCount || sampledVersion != version || presented == sampled) return;
            presented = sampled;
            if (version == WatchReadV4.Version) host.PresentV4(model);
            else host.PresentV3(model);
        }

        InputFrame Read(bool menu, Func<Rect, Vector2, byte> pickAt, int version)
        {
            if (sampled == Time.frameCount)
                return sampledVersion == version ? frame : new InputFrame { Interrupt = true };
            sampled = Time.frameCount;
            sampledVersion = version;
            viewport.Fit();
#if UNITY_WEBGL && !UNITY_EDITOR
            // An absent or incompatible browser host is a pause, never a native fallback.
            Hosted = host.TryRead(version, out frame);
#else
            frame = native.Read(viewport, menu, pickAt, version);
#endif
            return frame;
        }

        public Controls Sample(bool menu)
        {
            var c = Read(menu, null, WatchReadV1.Version);
            return new Controls {
                X = c.X, Y = c.Y, AimX = c.AimX, AimY = c.AimY, Point = c.Point,
                Fire = c.Fire, Use = c.Use, Roll = c.Roll, Pause = c.Pause, Interrupt = c.Interrupt
            };
        }
    }

    sealed class NativeInput
    {
        readonly InputOwner owner = new InputOwner();
        Gamepad current;
        int previousKeys, previousPad;
        bool cancelledUse;

        void ResetPad()
        {
            // Device loss cannot commit an interaction on a synthetic release.
            cancelledUse |= owner.PadUsing;
            owner.ResetPad();
            previousPad = 0;
        }

        public void Suspend()
        {
            owner.Suspend();
            cancelledUse = false;
            previousKeys = previousPad = 0;
        }

        public void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            if (device is Gamepad pad && (change == InputDeviceChange.Reconnected ||
                change == InputDeviceChange.Enabled || change == InputDeviceChange.Disconnected ||
                change == InputDeviceChange.Disabled || change == InputDeviceChange.Removed))
            {
                if (pad == current || pad == Gamepad.current) ResetPad();
            }
        }

        static void Movement(ref InputFrame frame, Vector2 move, int tap, ref int previous, bool vertical = false)
        {
            float axis = vertical && Mathf.Abs(move.y) > Mathf.Abs(move.x) ? -move.y : move.x;
            int direction = Mathf.Abs(axis) >= .5f ? Math.Sign(axis) : 0;
            if (direction != previous || direction == 0)
                frame.NavEdge = (sbyte)(direction != 0 ? direction : Math.Sign(tap));
            previous = direction;
            move = Vector2.ClampMagnitude(move, 1);
            frame.X = move.x;
            frame.Y = -move.y;
        }

        // Both the keyboard and D-pad report physical press edges, even for
        // taps shorter than one display frame. Screen Y increases downwards.
        static void Navigate(ref InputFrame frame, bool menu, int x, int y)
        {
            if (menu)
            {
                if (x != 0 || y != 0) frame.NavEdge = (sbyte)(y != 0 ? y : x);
                return;
            }
            frame.NavEdge = 0;
            frame.TargetNavX = (sbyte)x;
            frame.TargetNavY = (sbyte)y;
        }

        InputFrame ReadPad(bool round2, bool round3, bool menu, out bool pressed, out bool held)
        {
            pressed = held = false;
            var pad = Gamepad.current;
            if (current != pad)
            {
                ResetPad();
                current = pad;
            }
            if (pad == null || !pad.enabled) return default;

            var stick = pad.leftStick.ReadValue();
            var dpad = pad.dpad.ReadValue();
            held = stick != Vector2.zero || pad.dpad.up.isPressed || pad.dpad.down.isPressed ||
                pad.dpad.left.isPressed || pad.dpad.right.isPressed ||
                pad.buttonSouth.isPressed || pad.startButton.isPressed ||
                (round2 && pad.buttonEast.isPressed);
            bool fire = pad.buttonWest.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame;
            pressed = fire || pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame;
            var result = new InputFrame {
                AimX = AimAxis(pad.rightStick.ReadUnprocessedValue().x),
                Fire = fire || pad.buttonWest.isPressed || pad.rightTrigger.isPressed,
                Use = pad.buttonNorth.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame,
                UseHeld = pad.buttonNorth.isPressed || pad.rightShoulder.isPressed,
                Roll = !round2 && pad.buttonSouth.wasPressedThisFrame,
                JumpPressed = round2 && pad.buttonSouth.wasPressedThisFrame,
                JumpHeld = round2 && pad.buttonSouth.isPressed,
                SlidePressed = round2 && pad.buttonEast.wasPressedThisFrame,
                Pause = pad.startButton.wasPressedThisFrame
            };
            int tap = (pad.dpad.right.wasPressedThisFrame ? 1 : 0) -
                (pad.dpad.left.wasPressedThisFrame ? 1 : 0);
            if (round3)
            {
                Movement(ref result, stick, 0, ref previousPad, vertical:true);
                int vertical = (pad.dpad.down.wasPressedThisFrame ? 1 : 0) -
                    (pad.dpad.up.wasPressedThisFrame ? 1 : 0);
                Navigate(ref result, menu, tap, vertical);
                if (menu)
                {
                    result.Pause |= result.SlidePressed;
                    result.Use |= result.JumpPressed;
                    result.SlidePressed = result.JumpPressed = result.JumpHeld = false;
                }
            }
            else Movement(ref result, stick + dpad, tap, ref previousPad);
            return result;
        }

        static float AimAxis(float x) => Mathf.Abs(x) > .2f ? Mathf.Clamp(x, -1, 1) : 0;

        public InputFrame Read(WatchViewport viewport, bool menu, Func<Rect, Vector2, byte> pickAt, int version)
        {
            bool round2 = version >= WatchReadV3.Version, round3 = version == WatchReadV4.Version;
            InputFrame c = default;
            var move = Vector2.zero;
            int tap = 0;
            bool keysHeld = false;
            var k = Keyboard.current;
            if (k != null)
            {
                bool left = k.aKey.isPressed || (!round3 && k.leftArrowKey.isPressed);
                bool right = k.dKey.isPressed || (!round3 && k.rightArrowKey.isPressed);
                bool up = k.wKey.isPressed || (!round3 && k.upArrowKey.isPressed);
                bool down = k.sKey.isPressed || (!round3 && k.downArrowKey.isPressed);
                if (left) move.x--;
                if (right) move.x++;
                if (up) move.y++;
                if (down) move.y--;
                if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) tap--;
                if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) tap++;
                c.Use = k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame ||
                    k.numpadEnterKey.wasPressedThisFrame;
                c.UseHeld = k.eKey.isPressed || k.enterKey.isPressed || k.numpadEnterKey.isPressed;
                c.Fire = k.fKey.isPressed || k.fKey.wasPressedThisFrame;
                c.Roll = !round2 && k.spaceKey.wasPressedThisFrame;
                c.JumpPressed = round2 && k.spaceKey.wasPressedThisFrame;
                c.JumpHeld = round2 && k.spaceKey.isPressed;
                c.SlidePressed = round2 && (k.leftShiftKey.wasPressedThisFrame ||
                    k.rightShiftKey.wasPressedThisFrame || k.cKey.wasPressedThisFrame);
                keysHeld = k.spaceKey.isPressed || k.escapeKey.isPressed ||
                    (round2 && (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed || k.cKey.isPressed)) ||
                    left || right || up || down || k.leftArrowKey.isPressed || k.rightArrowKey.isPressed ||
                    k.upArrowKey.isPressed || k.downArrowKey.isPressed;
                c.Pause = k.escapeKey.wasPressedThisFrame;
            }

            bool keyPress = k != null && (k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame ||
                k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame ||
                k.fKey.wasPressedThisFrame || tap != 0);
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame))
            {
                keysHeld |= mouse.leftButton.isPressed;
                var screen = mouse.position.ReadValue();
                if (menu && pickAt != null && mouse.leftButton.wasPressedThisFrame)
                {
                    byte pick = pickAt(WatchViewport.Field(Screen.width, Screen.height), screen);
                    if (pick >= 1 && pick <= 3) c.Pick = pick;
                }
                else if (viewport.TryAim(screen, out var point))
                {
                    keyPress |= mouse.leftButton.wasPressedThisFrame;
                    if (menu) c.Use |= mouse.leftButton.wasPressedThisFrame;
                    else
                    {
                        c.Point = c.Fire = true;
                        c.AimX = point.x;
                        c.AimY = point.y;
                    }
                }
            }

            Movement(ref c, move, tap, ref previousKeys);
            if (round3 && k != null)
            {
                int x = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                int y = (k.downArrowKey.wasPressedThisFrame ? 1 : 0) - (k.upArrowKey.wasPressedThisFrame ? 1 : 0);
                if (menu)
                {
                    int vertical = (k.sKey.wasPressedThisFrame ? 1 : 0) - (k.wKey.wasPressedThisFrame ? 1 : 0);
                    c.NavEdge = (sbyte)(vertical != 0 ? vertical : tap);
                    c.Use |= c.JumpPressed;
                    c.JumpPressed = c.JumpHeld = false;
                }
                Navigate(ref c, menu, x, y);
            }
            var controller = ReadPad(round2, round3, menu, out bool padPress, out bool padHeld);
            if (round2 && cancelledUse)
            {
                Suspend();
                return new InputFrame { Interrupt = true };
            }
            return owner.Select(c, controller, keyPress, padPress, padHeld, keysHeld);
        }
    }
}
