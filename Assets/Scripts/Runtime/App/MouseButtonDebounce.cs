// MouseButtonDebounce.cs
// Modified: a Windows build with a high polling rate mouse (2000 Hz) saw every press and release of a mouse button
// come in as a burst within one input update: 0 1 0 (a press, a release, a press again) or 1 0 1 0 (Player.log with
// -logpointer, InputDeviceLog: 153 of 253 presses / releases changed the button three times). The menus took each as
// a press or a release (InputSystemProvider dispatches every change of UI/Click), so one click was two, drags ended
// and began again, and a press left a button holding the pointer: the next click anywhere went to it. At 125 Hz it
// happened far less, in the Editor and on Linux / Android not at all (their mouse input is coalesced; the Windows
// player reads the raw reports). A mouse button's state change is taken once, and a change back within DebounceSeconds
// is written back to the state taken (a switch debounce: a real double click's changes are 60 ms or more apart).
// The button's last reported state is kept: when it still differs from the state taken once DebounceSeconds have
// passed (a touchpad tap, a quick click: the release came within the window and no mouse event followed), it is queued
// as an event of its own (Settle), else the button stayed down until the mouse moved.

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace GoF2Remake
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class MouseButtonDebounce
    {
        const double DebounceSeconds = 0.03;
        const int Buttons = 5;

        static bool installed;
        static readonly System.Collections.Generic.Dictionary<int, State> states = new System.Collections.Generic.Dictionary<int, State>();

        class State
        {
            public Mouse mouse;
            public readonly Switch[] buttons = new Switch[Buttons];
            public bool unsettled;
            public double queuedAt = double.NaN;
        }

        internal struct Switch
        {
            bool taken, reported;
            double changedAt;
            // Each accepted edge reverses the state, so a count suffices for the FIFO.
            int pending;

            public Switch(bool initial)
            {
                taken = reported = initial;
                changedAt = double.NegativeInfinity;
                pending = 0;
            }

            public bool Waiting => pending != 0 || reported != taken;
            public bool Due(double time) => pending != 0 || reported != taken && time - changedAt >= DebounceSeconds;

            void Advance(double time, bool deferred)
            {
                if (reported == taken || time - changedAt < DebounceSeconds) return;
                taken = reported;
                changedAt = deferred ? changedAt + DebounceSeconds : time;
                pending++;
            }

            public bool Next(double time, bool? report)
            {
                Advance(time, true);
                if (report.HasValue)
                {
                    reported = report.Value;
                    Advance(time, false);
                }
                if (pending > 0) pending--;
                return (pending & 1) == 0 ? taken : !taken;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            states.Clear();   // Play mode without a domain reload: last session's devices
            if (installed) return;
            installed = true;
            InputSystem.onEvent += OnEvent;
            InputSystem.onAfterUpdate += Settle;
        }

        static ButtonControl Button(Mouse m, int i)
        {
            switch (i)
            {
                case 0: return m.leftButton;
                case 1: return m.rightButton;
                case 2: return m.middleButton;
                case 3: return m.backButton;
                default: return m.forwardButton;
            }
        }

        static void OnEvent(InputEventPtr ptr, InputDevice device)
        {
            if (!(device is Mouse mouse) || !(ptr.IsA<StateEvent>() || ptr.IsA<DeltaStateEvent>())) return;
            if (!states.TryGetValue(device.deviceId, out var s))
            {
                states[device.deviceId] = s = new State { mouse = mouse };
                for (int i = 0; i < Buttons; i++) s.buttons[i] = new Switch(Button(mouse, i)?.isPressed ?? false);
            }
            double t = ptr.time;
            bool flush = t == s.queuedAt;
            if (flush) s.queuedAt = double.NaN;
            for (int i = 0; i < Buttons; i++)
            {
                var button = Button(mouse, i);
                if (button == null || !button.ReadValueFromEvent(ptr, out float v)) continue;
                bool p = v >= button.pressPointOrDefault;
                bool value = s.buttons[i].Next(t, flush ? (bool?)null : p);
                if (p != value) button.WriteValueIntoEvent(value ? 1f : 0f, ptr);
                s.unsettled |= s.buttons[i].Waiting;
            }
        }

        /// <summary>After each input update: a button whose last report still differs from the state taken, once the
        /// debounce time has passed, gets that report as a queued state event (taken by OnEvent in the next update).</summary>
        static void Settle()
        {
            if (states.Count == 0) return;
            double now = InputState.currentTime;
            foreach (var s in states.Values)
            {
                if (!s.unsettled || s.mouse == null || !s.mouse.added) continue;
                bool due = false, waiting = false;
                for (int i = 0; i < Buttons; i++)
                {
                    due |= s.buttons[i].Due(now);
                    waiting |= s.buttons[i].Waiting;
                }
                s.unsettled = waiting || due;
                if (!due) continue;
                using (StateEvent.From(s.mouse, out var ev))
                {
                    ev.time = now;
                    // OnEvent drains one edge per button without treating this snapshot as another raw report.
                    s.queuedAt = ev.time;
                    s.mouse.delta.WriteValueIntoEvent(Vector2.zero, ev);
                    s.mouse.scroll.WriteValueIntoEvent(Vector2.zero, ev);
                    InputSystem.QueueEvent(ev);
                }
            }
        }
    }
}
