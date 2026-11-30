// MainMenuMultiplayerPilot.cs
// MainMenu: opening the Multiplayer panel, the first-time pilot name prompt and the face picker (part of the partial MainMenu; its fields are in MainMenuMultiplayer.cs).

using System;
using System.Collections;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace GoF2Remake.UI
{
    public partial class MainMenu
    {
        // ---- Opening the panel, pilot name and face ----
        void OpenMultiplayer()
        {
            SetPanelMode(false);
            OpenMultiplayerPanel();
        }
        void OpenMultiplayerPanel()
        {
            SetMpStatus(GoF2Remake.Multiplayer.NetGame.Status);   // why the last session ended
            OpenPanel("multiplayerPanel");
            // The first visit: the name first; Back there leaves the panel (#20: with a controller it came back to the
            // prompt on every move).
            if (NeedsName(null)) dialogNo = () => { if (openPanel == panels["multiplayerPanel"]) Back(); };
        }
        /// <summary>Multiplayer needs a pilot name and face (the others see them on the lock plate, in the chat, the radio
        /// and the pilot lists): without both (NetGame.PlayerName empty, no Career.ChosenFace) the pilot prompt asks for
        /// them, then runs 'then'. False = both are set already. A -mpname test instance needs no face.</summary>
        bool NeedsName(Action then)
        {
            if (dialogField == null) return false;
            if (GoF2Remake.Multiplayer.NetGame.Clean(GoF2Remake.Multiplayer.NetGame.PlayerName).Length > 0
                && (GoF2Remake.Multiplayer.NetGame.NameOverride != null || Career.ChosenFace(out _) != null)) return false;
            AskPilot(then);
            return true;
        }
        /// <summary>The pilot prompt: the name field and the face picker (also the Multiplayer panel's face button). The
        /// face is kept only on OK.</summary>
        void AskPilot(Action then)
        {
            ShowDialog(Localization.Extra("mpPilotTitle", "Your pilot"),
                       Localization.Extra("mpPilotText", "The name and face other pilots see. Change them later at the top of the Multiplayer panel."), then);
            dialogField.value = GoF2Remake.Multiplayer.NetGame.Clean(GoF2Remake.Multiplayer.NetGame.PlayerName);
            dialogField.textEdition.placeholder = Localization.Extra("mpNamePlaceholder", "Your pilot name");
            dialogField.style.display = DisplayStyle.Flex;
            int race;
            int[] face = Career.ChosenFace(out race) ?? Career.MakeFace(new System.Random(), race = 0, true);
            var faceBox = root.Q("dialogFace");
            if (faceBox != null)
            {
                BuildFacePicker(faceBox, face, race, (f, r) => { face = f; race = r; });
                faceBox.style.display = DisplayStyle.Flex;
            }
            InputGlyph.SetText(root.Q<Button>("dialogYes"), "OK");
            InputGlyph.SetText(root.Q<Button>("dialogNo"), Localization.Get(170).UiCaps());   // Back
            dialogCheck = () =>
            {
                string name = GoF2Remake.Multiplayer.NetGame.Clean(dialogField.value);
                if (name.Length == 0) { dialogField.Focus(); return false; }
                GoF2Remake.Multiplayer.NetGame.PlayerName = name;
                if (mpName != null) mpName.SetValueWithoutNotify(GoF2Remake.Multiplayer.NetGame.PlayerName);
                Career.SetChosenFace(face, race);
                ShowMpFace();
                ApplyHostMode();   // the default game name is the pilot's
                return true;
            };
            // With a controller the prompt opens on OK (A on it with no name, or Up, goes to the field): a field focused
            // at once brought the Xbox's keyboard up before the prompt had settled, and what it typed got lost (#20).
            if (InputMode.Current == InputKind.Gamepad) Select(root.Q<Button>("dialogYes"));
            else dialogField.Focus();
        }
        /// <summary>The pilot prompt's face picker into 'host': the face, the four races, Another face and Male / Female
        /// (Career.MakeFace, like the career window's Mastery &amp; card). Updated in place, so a controller keeps its focus;
        /// 'changed' gets each new face and its race.</summary>
        static void BuildFacePicker(VisualElement host, int[] face, int race, Action<int[], int> changed)
        {
            host.Clear();
            host.Add(new VisualElement());   // the face, replaced by Refresh
            var col = new VisualElement();
            col.AddToClassList("dialog-face-buttons");
            var races = new VisualElement();
            races.AddToClassList("choice-segments");
            var raceButtons = new Button[4];
            var another = new Button { text = Localization.Extra("cardNewFace", "Another face") };
            var sex = new Button();
            another.clicked += () => Pick(race, Career.IsMaleFace(face));
            sex.clicked += () => Pick(0, !Career.IsMaleFace(face));
            for (int r = 0; r < raceButtons.Length; r++)
            {
                int pick = r;
                var b = new Button(() => Pick(pick, true)) { text = Localization.Get(406 + r) };
                b.AddToClassList("choice-segment");
                b.AddToClassList("gof-semibold");
                if (r == raceButtons.Length - 1) b.AddToClassList("choice-segment--last");
                races.Add(raceButtons[r] = b);
            }
            col.Add(races);
            var more = new VisualElement();
            more.AddToClassList("choice-segments");
            foreach (var b in new[] { another, sex }) { b.AddToClassList("choice-segment"); b.AddToClassList("gof-semibold"); more.Add(b); }
            sex.AddToClassList("choice-segment--last");
            col.Add(more);
            host.Add(col);
            Refresh();

            void Pick(int r, bool male)
            {
                race = r;
                face = Career.MakeFace(new System.Random(), r, male);
                changed(face, race);
                Refresh();
            }

            void Refresh()
            {
                host.RemoveAt(0);
                host.Insert(0, MultiplayerWindow.SmallFace(face, 0.6f));
                for (int i = 0; i < raceButtons.Length; i++) raceButtons[i].EnableInClassList("choice-segment--active", i == race);
                sex.text = Career.IsMaleFace(face) ? Localization.Extra("cardFemale", "Female") : Localization.Extra("cardMale", "Male");
                sex.style.display = race == 0 ? DisplayStyle.Flex : DisplayStyle.None;   // only Terrans have a female set
                another.EnableInClassList("choice-segment--last", race != 0);
            }
        }
        /// <summary>The Multiplayer panel's face beside the pilot name (empty until one is picked).</summary>
        void ShowMpFace()
        {
            var b = root.Q<Button>("mpFace");
            if (b == null) return;
            b.Clear();
            var face = Career.ChosenFace(out _);
            if (face != null) b.Add(MultiplayerWindow.SmallFace(face, 0.3f));
        }
        /// <summary>Hosting and joining: 'action' once there is a pilot name and face (asked first when there are none).</summary>
        void WithName(Action action)
        {
            if (!NeedsName(action)) action();
        }
    }
}
