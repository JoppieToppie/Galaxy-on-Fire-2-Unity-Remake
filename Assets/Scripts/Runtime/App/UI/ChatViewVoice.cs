// ChatViewVoice.cs
// ChatView's voice chat part (NetVoice, the user's request 2026-11-30): above the chat, the names of whoever is talking
// (NetVoice.Talkers: a dot in the channel's colour, cyan nearby, pink the squad; "You" while one's own mic is open), each
// fading out a second after they fall silent (Settings.VoiceTalkingLabel); on a touch screen, hold-to-talk buttons for
// the pilots nearby and the squad (NetVoice.TouchHeld; in the toggle mode a tap starts and the next ends).

using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed partial class ChatView
    {
        const float VoiceHoldSeconds = 1f, VoiceFadeSeconds = 0.5f;
        const string NearbyColour = "#8fd8ff", SquadColour = "#ff9ecb";

        void BuildVoice()
        {
            voiceRows.Clear();
            voiceList = new VisualElement { pickingMode = PickingMode.Ignore };
            voiceList.AddToClassList("chat-voice");
            box.Add(voiceList);
            voiceButtons = new VisualElement();
            voiceButtons.AddToClassList("chat-voice-buttons");
            talkButton = MicButton(NetVoice.Talk.Nearby);
            squadButton = MicButton(NetVoice.Talk.Squad);
            voiceButtons.Add(talkButton);
            voiceButtons.Add(squadButton);
            voiceButtons.style.display = DisplayStyle.None;
            box.Add(voiceButtons);
        }

        Button MicButton(NetVoice.Talk talk)
        {
            var b = new Button { focusable = false };
            b.AddToClassList("chat-tab");
            b.AddToClassList("chat-mic");
            if (talk == NetVoice.Talk.Squad) b.AddToClassList("chat-mic--squad");
            // Held: the press takes the pointer, so the release arrives here wherever the finger ends up.
            int heldPointer = -1;
            b.RegisterCallback<PointerDownEvent>(e =>
            {
                if (heldPointer >= 0) return;
                heldPointer = e.pointerId;
                NetVoice.TouchHeld = talk;
                b.CapturePointer(e.pointerId);
                b.AddToClassList("chat-mic--on");
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            void Release(int id)
            {
                if (heldPointer != id) return;
                heldPointer = -1;
                ReleaseMic(b, talk);
                if (b.HasPointerCapture(id)) b.ReleasePointer(id);
            }
            b.RegisterCallback<PointerUpEvent>(e => Release(e.pointerId), TrickleDown.TrickleDown);
            b.RegisterCallback<PointerCancelEvent>(e => Release(e.pointerId));
            b.RegisterCallback<PointerCaptureOutEvent>(e => Release(e.pointerId));
            return b;
        }

        static void ReleaseMic(Button b, NetVoice.Talk talk)
        {
            if (NetVoice.TouchHeld == talk) NetVoice.TouchHeld = NetVoice.Talk.None;
            b.RemoveFromClassList("chat-mic--on");
        }

        void UpdateVoice(bool shown)
        {
            if (voiceList == null) return;
            bool ready = shown && NetVoice.Ready;
            // The touch buttons: push to talk on a touch screen (an open mic still has the squad's).
            bool touch = ready && InputMode.Current == InputKind.Touch;
            bool openMic = Settings.VoiceMode == Settings.VoiceOpenMic;
            talkButton.style.display = touch && !openMic ? DisplayStyle.Flex : DisplayStyle.None;
            squadButton.style.display = touch && NetVoice.SquadReady ? DisplayStyle.Flex : DisplayStyle.None;
            voiceButtons.style.display = touch && (!openMic || NetVoice.SquadReady) ? DisplayStyle.Flex : DisplayStyle.None;
            bool toggle = Settings.VoiceMode == Settings.VoiceToggle;
            talkButton.text = MicText(NetVoice.Talk.Nearby, toggle);
            squadButton.text = MicText(NetVoice.Talk.Squad, toggle);
            talkButton.EnableInClassList("chat-mic--on", NetVoice.Transmitting == NetVoice.Talk.Nearby && !openMic);
            squadButton.EnableInClassList("chat-mic--on", NetVoice.Transmitting == NetVoice.Talk.Squad);
            if (!touch && NetVoice.TouchHeld != NetVoice.Talk.None) NetVoice.TouchHeld = NetVoice.Talk.None;

            // Who is talking.
            var talkers = NetVoice.Talkers;
            int count = ready && Settings.VoiceTalkingLabel ? talkers.Count : 0;
            while (voiceRows.Count < count) voiceRows.Add(VoiceRow());
            float now = Time.unscaledTime;
            for (int i = 0; i < voiceRows.Count; i++)
            {
                var row = voiceRows[i];
                if (i >= count) { row.style.display = DisplayStyle.None; continue; }
                var t = talkers[i];
                float silent = now - t.lastHeard;
                float a = Mathf.Clamp01(1f - (silent - VoiceHoldSeconds) / VoiceFadeSeconds);
                row.style.display = a > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                row.style.opacity = a;
                ColorUtility.TryParseHtmlString(t.squad ? SquadColour : NearbyColour, out var c);
                row[0].style.backgroundColor = c;
                var label = (Label)row[1];
                string name = t.self ? Localization.Extra("voiceYou", "You") : t.name;
                label.text = t.squad ? $"{name}  <color={SquadColour}>{Localization.Extra("voiceSquadTag", "squad").UiCaps()}</color>" : name;
            }
        }

        VisualElement VoiceRow()
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("chat-voice-row");
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("chat-voice-dot");
            row.Add(dot);
            var label = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            label.AddToClassList("chat-voice-name");
            row.Add(label);
            voiceList.Add(row);
            return row;
        }

        static string MicText(NetVoice.Talk talk, bool toggle)
        {
            string text = talk == NetVoice.Talk.Squad ? Localization.Extra("voiceSquadButton", "Squad radio") : Localization.Extra("voiceTalkButton", "Talk");
            return (toggle ? text : string.Format(Localization.Extra("voiceHoldButton", "Hold: {0}"), text)).UiCaps();
        }
    }
}
