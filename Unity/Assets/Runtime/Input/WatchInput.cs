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
        int sampled = -1;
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
            Read(menu, pickAt, false);

        public void PresentV2(HudModel model)
        {
            if (Hosted) host.Present(model);
        }

        InputFrame Read(bool menu, Func<Rect, Vector2, byte> pickAt, bool legacy)
        {
            if (sampled == Time.frameCount) return frame;
            sampled = Time.frameCount;
            viewport.Fit();
            bool wasHosted = Hosted;
            Hosted = legacy ? host.TryReadLegacy(out frame) : host.TryRead(out frame);
            if (wasHosted && !Hosted) native.Suspend();
            if (!Hosted) frame = native.Read(viewport, menu, pickAt);
            return frame;
        }

        // M0 cutover: remove Sample and the legacy branch in Read with WatchPlayer.useLegacy.
        public Controls Sample(bool menu)
        {
            var c = Read(menu, null, true);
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

        public void Suspend()
        {
            owner.Suspend();
            previousKeys = previousPad = 0;
        }

        public void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            if (device is Gamepad pad && (change == InputDeviceChange.Reconnected ||
                change == InputDeviceChange.Enabled || change == InputDeviceChange.Disconnected ||
                change == InputDeviceChange.Disabled || change == InputDeviceChange.Removed))
            {
                if (pad == current || pad == Gamepad.current)
                {
                    owner.ResetPad();
                    previousPad = 0;
                }
            }
        }

        static void Movement(ref InputFrame frame, Vector2 move, int tap, ref int previous)
        {
            int direction = Mathf.Abs(move.x) >= .5f ? Math.Sign(move.x) : 0;
            if (direction != previous || direction == 0)
                frame.NavEdge = (sbyte)(direction != 0 ? direction : Math.Sign(tap));
            previous = direction;
            move = Vector2.ClampMagnitude(move, 1);
            frame.X = move.x;
            frame.Y = -move.y;
        }

        InputFrame ReadPad(out bool pressed, out bool held)
        {
            pressed = held = false;
            var pad = Gamepad.current;
            if (current != pad)
            {
                owner.ResetPad();
                previousPad = 0;
                current = pad;
            }
            if (pad == null || !pad.enabled) return default;

            var stick = pad.leftStick.ReadValue();
            var dpad = pad.dpad.ReadValue();
            held = stick != Vector2.zero || dpad != Vector2.zero ||
                pad.buttonSouth.isPressed || pad.startButton.isPressed;
            bool fire = pad.buttonWest.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame;
            pressed = fire || pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame;
            var result = new InputFrame {
                AimX = pad.rightStick.ReadValue().x,
                Fire = fire || pad.buttonWest.isPressed || pad.rightTrigger.isPressed,
                Use = pad.buttonNorth.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame,
                UseHeld = pad.buttonNorth.isPressed || pad.rightShoulder.isPressed,
                Roll = pad.buttonSouth.wasPressedThisFrame,
                Pause = pad.startButton.wasPressedThisFrame
            };
            int tap = (pad.dpad.right.wasPressedThisFrame ? 1 : 0) -
                (pad.dpad.left.wasPressedThisFrame ? 1 : 0);
            Movement(ref result, stick + dpad, tap, ref previousPad);
            return result;
        }

        public InputFrame Read(WatchViewport viewport, bool menu, Func<Rect, Vector2, byte> pickAt)
        {
            InputFrame c = default;
            var move = Vector2.zero;
            int tap = 0;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) move.x--;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) move.x++;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) move.y++;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) move.y--;
                if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) tap--;
                if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) tap++;
                c.Use = k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame ||
                    k.numpadEnterKey.wasPressedThisFrame;
                c.UseHeld = k.eKey.isPressed || k.enterKey.isPressed || k.numpadEnterKey.isPressed;
                c.Fire = k.fKey.isPressed || k.fKey.wasPressedThisFrame;
                c.Roll = k.spaceKey.wasPressedThisFrame;
                c.Pause = k.escapeKey.wasPressedThisFrame;
            }

            bool keyPress = k != null && (k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame ||
                k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame ||
                k.fKey.wasPressedThisFrame || tap != 0);
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame))
            {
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
            var controller = ReadPad(out bool padPress, out bool padHeld);
            return owner.Select(c, controller, keyPress, padPress, padHeld);
        }
    }
}
