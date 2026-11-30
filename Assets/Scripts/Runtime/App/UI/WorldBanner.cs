// WorldBanner.cs
// Remake (docs/notes/multiplayer-progression.md "World events"): the multiplayer world's line at the top of the flight HUD
// and the station menu: the next or running battle ("⚔ Pirate Armada at Var Hastra in 6 min", its kills while it runs) and,
// in the station, the operation's goal with its progress and the server's victory bonus. Hidden outside a session and when
// there is nothing to tell.

using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed class WorldBanner
    {
        readonly Label label;
        readonly bool station;
        float timer;
        string shown;

        public WorldBanner(VisualElement parent, bool station)
        {
            this.station = station;
            label = new Label { name = "worldBanner", pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.top = Length.Percent(station ? 11 : 7);
            label.style.left = Length.Percent(25);
            label.style.right = Length.Percent(25);
            label.style.unityTextAlign = TextAnchor.UpperCenter;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.fontSize = Mathf.Round(UiLayout.Type(18));
            label.style.color = new Color(1f, 0.78f, 0.4f);
            label.style.backgroundColor = new Color(0.02f, 0.04f, 0.07f, 0.55f);
            label.style.paddingLeft = label.style.paddingRight = 10;
            label.style.paddingTop = label.style.paddingBottom = 3;
            label.style.borderTopLeftRadius = label.style.borderTopRightRadius = label.style.borderBottomLeftRadius = label.style.borderBottomRightRadius = 4;
            label.style.display = DisplayStyle.None;
            parent?.Add(label);
        }

        public void Remove() => label.RemoveFromHierarchy();

        /// <summary>Every frame: the text once a second.</summary>
        public void Tick()
        {
            bool hide = MultiplayerWindow.IsOpenAny;
            if ((timer -= Time.unscaledDeltaTime) > 0f && !(hide && shown != null)) return;
            timer = 1f;
            string text = NetGame.Active && !MultiplayerWindow.IsOpenAny ? Text() : null;   // the World tab says it all
            if (text == shown) return;
            shown = text;
            label.text = text ?? "";
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        string Text()
        {
            string battle = NetWorldClient.Banner();
            if (!station) return battle;
            var parts = new System.Collections.Generic.List<string>();
            if (battle != null) parts.Add(battle);
            if (NetWorldClient.GoalLine() is string goal) parts.Add("★ " + goal);
            float bonus = NetWorldClient.RenownBonus;
            if (bonus > 0f) parts.Add(string.Format(Localization.Extra("worldBannerBonus", "Victory bonus: +{0} % renown"), Mathf.RoundToInt(bonus * 100)));
            return parts.Count > 0 ? string.Join("\n", parts) : null;
        }
    }
}
