// PilotCardView.cs
// Remake (the user's request 2026-11-29: "player profiles"; docs/notes/multiplayer-progression.md "Pilot cards"): another
// pilot's card over the screen: their face, name and faction, rank and title, ship and its mastery, where they are, their
// motto and service record (NetPlayer's card, Data.Career.CardText), with Whisper / Join / Fly to. Opened from the
// multiplayer window's Pilots tab and from a name in the chat (ChatView). A click outside, Close or Esc closes it.

using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class PilotCardView
    {
        static VisualElement shown;

        static readonly Color Panel = new Color(0.02f, 0.04f, 0.07f, 0.96f), Accent = new Color(0.56f, 0.85f, 1f),
                              Dim = new Color(0.85f, 0.92f, 0.97f, 0.7f), Good = new Color(0.47f, 0.9f, 0.55f), Bad = new Color(1f, 0.55f, 0.47f);

        public static bool IsOpen => shown != null && shown.panel != null;

        public static void Close()
        {
            shown?.RemoveFromHierarchy();
            shown = null;
        }

        /// <summary>The card of the pilot named 'name' (a chat line's sender), when they are online.</summary>
        public static void ShowByName(VisualElement root, string name)
        {
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && (p.DisplayName == name || p.TaggedName == name)) { Show(root, p); return; }
        }

        public static void Show(VisualElement root, NetPlayer p)
        {
            Close();
            if (root == null || p == null) return;
            var top = root;   // (under the panel's root sheets: the portrait's look is Dialogue.uss's)
            var scrim = new VisualElement();
            scrim.style.position = Position.Absolute;
            scrim.style.left = 0; scrim.style.right = 0; scrim.style.top = 0; scrim.style.bottom = 0;
            scrim.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
            scrim.style.alignItems = Align.Center;
            scrim.style.justifyContent = Justify.Center;
            scrim.RegisterCallback<PointerDownEvent>(e => { if (e.target == scrim) Close(); });
            scrim.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { Close(); e.StopPropagation(); } });

            var panel = new VisualElement();
            panel.style.backgroundColor = Panel;
            panel.style.width = Length.Percent(60);
            panel.style.maxWidth = 900;
            panel.style.minWidth = 420;
            panel.style.paddingLeft = panel.style.paddingRight = 24;
            panel.style.paddingTop = panel.style.paddingBottom = 20;
            panel.style.borderTopWidth = 2;
            panel.style.borderTopColor = Accent;
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius = panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 6;
            scrim.Add(panel);

            var card = PilotCard.Parse(p.Card, (int)p.OwnerClientId);
            var me = NetPlayer.Local;
            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.Add(MultiplayerWindow.SmallFace(card.face, 0.8f));
            var col = new VisualElement();
            col.style.marginLeft = 18; col.style.flexGrow = 1; col.style.flexShrink = 1;
            col.Add(Text(p.DisplayName, 28, Color.white));
            if (p.FactionTag.Length > 0) col.Add(Text($"[{p.FactionTag}]", 18, Accent));
            col.Add(Text(Career.RankLine(card.rank), 22, Accent));
            string stars = new string('★', card.mastery) + new string('☆', Career.MaxMastery - Mathf.Clamp(card.mastery, 0, Career.MaxMastery));
            col.Add(Text($"{GameNames.Ship(p.ShipIndex)}  {stars}", 18, Color.white));
            string where = p.InSpace ? string.Format(Localization.Extra("pilotInSpace", "in space at {0}"), NetNews.Place(p.Station))
                         : p.InHangar ? string.Format(Localization.Extra("pilotDocked", "docked at {0}"), NetNews.Place(p.Station)) : Localization.Extra("pilotTravelling", "travelling");
            col.Add(Text(where, 18, Dim));
            if (NetSquad.Same(me, p) && me != p) col.Add(Text(Localization.Extra("pilotSquadmate", "squadmate"), 18, Good));
            if (!string.IsNullOrEmpty(card.motto)) col.Add(Text($"“{card.motto}”", 20, Color.white));
            string wanted = NetWorldClient.WantedText(p.DisplayName);
            if (wanted.Length > 0) col.Add(Text(wanted, 20, Bad));
            head.Add(col);
            panel.Add(head);

            var stats = Text(string.Format(Localization.Extra("cardStats", "Kills {0} · assists {1} · squad kills {2} · missions {3} · medals {4} · arena wins {5} · contracts {6} · renown this week {7}"),
                card.kills, card.assists, card.squadKills, card.missions, card.medals, card.arenaWins, card.contracts, card.weekRenown.ToString("N0")), 18, Dim);
            stats.style.marginTop = 14;
            panel.Add(stats);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.marginTop = 16;
            if (p != me)
            {
                buttons.Add(Btn(Localization.Extra("pilotWhisper", "Whisper"), () => { Close(); MultiplayerWindow.WhisperAny(p.DisplayName); }, null));
                // Voice chat (NetVoice): their voice off for oneself, the rest of the session.
                if (NetVoice.Ready)
                {
                    ulong client = p.OwnerClientId;
                    Button mute = null;
                    mute = Btn(VoiceMuteText(client), () => { NetVoice.SetMuted(client, !NetVoice.IsMuted(client)); mute.text = VoiceMuteText(client).UiCaps(); }, null);
                    buttons.Add(mute);
                }
                if (p.LookingForWing && !NetSquad.Same(me, p))
                    buttons.Add(Btn(Localization.Extra("pilotJoin", "Join"), () => { Close(); NetState.Instance?.JoinOpenSquadRpc(p.OwnerClientId); }, "squad-button--accept"));
                if (p.InSpace && !(me != null && me.InSpace && me.Station == p.Station))
                    buttons.Add(Btn(Localization.Extra("pilotFlyTo", "Fly to"), () => { Close(); string m = NetDistress.Help(p); if (!string.IsNullOrEmpty(m)) NetChat.Notice(m); }, null));
            }
            var close = Btn(Localization.Extra("cardClose", "Close"), Close, null);
            buttons.Add(close);
            panel.Add(buttons);

            var sheet = Resources.Load<StyleSheet>("GoF2Net/Squad");
            if (sheet != null) scrim.styleSheets.Add(sheet);
            top.Add(scrim);
            scrim.BringToFront();
            shown = scrim;
            if (InputMode.Current != InputKind.Touch && !InputMode.MousePointing) close.schedule.Execute(() => { if (close.panel != null) close.Focus(); }).ExecuteLater(1);
        }

        static string VoiceMuteText(ulong client) => NetVoice.IsMuted(client)
            ? Localization.Extra("pilotUnmuteVoice", "Unmute voice") : Localization.Extra("pilotMuteVoice", "Mute voice");

        static Label Text(string text, int size, Color colour)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = Mathf.Round(UiLayout.Type(size));
            l.style.color = colour;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        static Button Btn(string text, System.Action onClick, string cls)
        {
            var b = new Button(onClick) { text = text.UiCaps() };
            b.AddToClassList("squad-button");
            if (cls != null) b.AddToClassList(cls);
            b.style.marginRight = 8;
            return b;
        }
    }
}
