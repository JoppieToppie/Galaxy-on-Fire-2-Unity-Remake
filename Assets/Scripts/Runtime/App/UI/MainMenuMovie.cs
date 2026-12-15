// MainMenuMovie.cs
// Part of MainMenu: the Movie mode entry (asked for 2026-12-02: "instead of having to activate it in space ... an option
// in the main menu where you can select the orbit / ship"; then "a grid select, not arrows, like the mod builder" and "a
// button to show and manage recordings"; "you might not even need a player ship ... someone just wants to film a large
// battle of npcs": the ship was optional, "No ship" the default; then "remove the ship select at the start, users can
// select a ship in the movie editor already": no ship grid, a movie from here is always the camera's, its ships the
// object tracks'). A wide panel: the systems and the picked system's stations as grids
// of tiles (the Mod Builder's picker look: an image and a name, the picked one framed), then Start, Recorded clips
// (ScreenRecorder's clips manager) and Back. Start leaves for that orbit in a throwaway free-play game
// (Session.MissionSelectGame: it never saves over the player's own), without the launch fly-in, and FlightHud opens Movie
// mode on the level's first frame (MovieMode.EnterOnLoad). The pause menu's entry stays: a movie in the player's own game, with their ship as it is.

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class MainMenu
    {
        // What was picked last, for the run (-1: nothing yet, the panel opens with no system and no stations).
        static int movieStation = -1;

        /// <summary>Built as it opens: its texts are the language's of now.</summary>
        void OpenMoviePanel()
        {
            if (!(root.Q("panelHost") is VisualElement host)) return;
            if (panels.TryGetValue("moviePanel", out var old)) old.RemoveFromHierarchy();
            var db = Database.Shared;
            // Every system and ship there is, the active mods' with them; not the placeholders of mods that are off.
            var systems = db.Systems.Where(s => !Modding.ModWorld.IsMissingSystem(s.index) && db.StationsIn(s.index).Any()).ToList();
            if (systems.Count == 0) return;
            // Nothing picked until the player picks (it opened on the loaded game's station, whose system's tile could be
            // out of sight: stations without a system; the user 2026-12-02: "no stations should be shown when no system
            // is selected"). What was picked earlier in this run stays picked.
            var station = movieStation >= 0 ? db.Stations.Find(s => s.index == movieStation) : null;
            if (station != null && !systems.Any(s => s.index == station.system)) station = null;

            var p = new VisualElement { name = "moviePanel" };
            p.AddToClassList("panel");
            p.AddToClassList("movie-menu");
            p.usageHints = UsageHints.DynamicTransform;
            E Add<E>(VisualElement parent, E e, params string[] classes) where E : VisualElement
            {
                foreach (string c in classes) e.AddToClassList(c);
                parent.Add(e);
                return e;
            }
            Add(p, new Label(Localization.Extra("movieMenu", "Movie mode").UiCaps()), "panel-title", "gof-semibold");
            Add(p, new VisualElement(), "panel-accent");
            Add(p, new Label(Localization.Extra("movieMenuDesc", "Make a film of the game: pick an orbit, then set up shots, ships and cues on a timeline and record the takes. The game it starts is the movie's own: it never saves over yours.")), "choice-desc", "movie-menu-desc");

            // A grid of tiles under its heading; the picked tile is framed (Mark).
            var marks = new List<Action>();
            var stationMarks = new List<Action>();
            VisualElement Grid(VisualElement column, string heading, bool grows, out ScrollView scroll)
            {
                Add(column, new Label(heading.UiCaps()), "movie-pick-heading", "gof-semibold");
                scroll = Add(column, new ScrollView(ScrollViewMode.Vertical), "movie-pick-scroll");
                if (grows) scroll.AddToClassList("movie-pick-scroll--grows");
                new DragScroll(scroll);
                return Add(scroll, new VisualElement(), "movie-pick-grid");
            }
            Button Tile(List<Action> group, VisualElement grid, ScrollView scroll, Func<bool> picked, Action pick, Texture2D image, string imageClass, string name, string sub)
            {
                var tile = new Button();
                tile.clicked += () => { Play(buttonRelease); pick(); foreach (var m in marks) m(); foreach (var m in stationMarks) m(); };
                tile.AddToClassList("movie-pick-tile");
                if (imageClass != null)
                {
                    var img = Add(tile, new VisualElement { pickingMode = PickingMode.Ignore }, imageClass);
                    if (image != null) img.style.backgroundImage = new StyleBackground(image);
                }
                Add(tile, new Label(name) { pickingMode = PickingMode.Ignore }, "movie-pick-name", "gof-semibold");
                if (!string.IsNullOrEmpty(sub)) Add(tile, new Label(sub) { pickingMode = PickingMode.Ignore }, "movie-pick-sub");
                tile.RegisterCallback<FocusInEvent>(_ => scroll.ScrollTo(tile));   // (a controller walks the grid: it stays in view)
                HookFocusSound(tile);
                group.Add(() => { if (tile.panel != null) tile.EnableInClassList("movie-pick-tile--picked", picked()); });
                grid.Add(tile);
                return tile;
            }

            var body = Add(p, new VisualElement(), "movie-menu-body");
            var systemGrid = Grid(Add(body, new VisualElement(), "movie-menu-column", "movie-menu-column--orbit"),
                                  Localization.Extra("movieMenuSystem", "System"), true, out var systemScroll);
            var stationGrid = Grid(Add(body, new VisualElement(), "movie-menu-column"),
                                   Localization.Extra("movieMenuStation", "Station"), true, out var stationScroll);

            void FillStations()
            {
                stationMarks.Clear();
                stationGrid.Clear();
                if (station == null) return;
                foreach (var st in db.StationsIn(station.system))
                {
                    var mine = st;
                    Tile(stationMarks, stationGrid, stationScroll, () => station == mine, () => station = mine, null, null, st.name, Localization.Get(133) + " " + st.techLevel);
                }
            }
            Button pickedSystem = null;
            foreach (var sys in systems)
            {
                var mine = sys;
                // The owner's emblem, as on the star map (a mod race: its own).
                bool modRace = Modding.ModRaces.Is(sys.raceId);
                bool owned = GalaxyMap.HasOwner(sys.index) && (sys.raceId >= 0 && sys.raceId <= 3 || modRace);
                var logo = !owned ? null : modRace ? Modding.ModRaces.Icon(sys.raceId) : OriginalTextures.Image($"GoF2Hud/logo_{sys.raceId}");
                var tile = Tile(marks, systemGrid, systemScroll, () => station != null && station.system == mine.index, () =>
                {
                    if (station != null && station.system == mine.index) return;
                    station = db.StationsIn(mine.index).First();
                    FillStations();
                }, logo, "movie-pick-logo", sys.name, owned ? GameNames.Race(sys.raceId) : "");
                tile.AddToClassList("movie-pick-tile--system");
                if (station != null && station.system == sys.index) pickedSystem = tile;
            }
            FillStations();

            // The clips' settings (asked for 2026-12-02: "before setting up a track also allow user to set fps, resolution
            // etc, but can still be changed later": the recorder's own, the editor shows them too): each a list.
            if (ScreenRecorder.Supported)
            {
                var clip = Add(p, new VisualElement(), "movie-menu-actions");
                void Setting(string name, string label, Func<string[]> values, Func<int> get, Action<int> set)
                {
                    var b = Add(clip, new Button { name = name }, "choice-button", "gof-semibold", "movie-menu-setting");
                    void Show() => b.text = label + ":  " + values()[get()] + "  ▼";
                    b.clicked += () =>
                    {
                        Play(buttonRelease);
                        if (ChoicePopup.IsOpenFor(b)) ChoicePopup.Close(); else ChoicePopup.Open(b, values(), get(), i => { set(i); Show(); });
                    };
                    HookFocusSound(b);
                    Show();
                }
                string screenShape = Localization.Extra("recordScreen", "Screen");
                Setting("movieFrameRate", Localization.Extra("recordFrameRate", "Recording frame rate"), () => Array.ConvertAll(Settings.RecordFrameRates, f => f + " fps"),
                        () => Settings.RecordFrameRate, i => Settings.RecordFrameRate = i);
                Setting("movieResolution", Localization.Extra("recordResolution", "Recording resolution"), () => Array.ConvertAll(Settings.RecordHeights, h => h == 0 ? screenShape : h + "p"),
                        () => Settings.RecordResolution, i => Settings.RecordResolution = i);
                Setting("movieAspect", Localization.Extra("recordAspect", "Recording aspect ratio"), () => Array.ConvertAll(Settings.RecordAspectNames, n => n.Length == 0 ? screenShape : n),
                        () => Settings.RecordAspect, i => Settings.RecordAspect = i);
            }

            // What Start starts with, then the actions.
            var summary = Add(p, new Label { pickingMode = PickingMode.Ignore }, "movie-menu-summary", "gof-semibold");
            marks.Add(() => summary.text = station == null ? "" : $"{station.systemName}  ›  {station.name}");
            var actions = Add(p, new VisualElement(), "movie-menu-actions");
            Button Act(string text, Action click, params string[] classes)
            {
                var b = Add(actions, new Button { text = text }, "choice-button", "gof-semibold", "movie-menu-action");
                foreach (string c in classes) b.AddToClassList(c);
                b.clicked += () => { Play(buttonRelease); click(); };
                HookFocusSound(b);
                return b;
            }
            var start = Act(Localization.Extra("movieMenuStart", "Start").UiCaps(), () =>
            {
                if (screen != MenuState.Menu || station == null) return;
                movieStation = station.index;
                Session.ResetNewGame();
                Session.FreePlay = true;
                Session.MissionSelectGame = true;   // a throwaway game: no saves
                Session.MovieStudio = true;   // an empty orbit: the movie's own ships only
                Session.StationIndex = movieStation;
                Session.LaunchedFromStation = false;   // no launch fly-in ("just jump straight into space with the movie ui")
                MovieMode.EnterOnLoad = true;
                MovieMode.WithoutShip = true;   // no ship of the player's: the movie's ships are its object tracks' and cues'
                StartCoroutine(Leave("Space"));
            }, "movie-menu-action--start");
            marks.Add(() => start.SetEnabled(station != null));   // (an orbit first)
            // The clips the takes and the recorder made: play, rename, delete, the recording settings.
            if (ScreenRecorder.Supported) Act(Localization.Extra("recordedClips", "Recorded clips").UiCaps(), ScreenRecorder.ShowClips);
            var back = Add(actions, new Button(Back) { text = "‹  " + Localization.Get(170).UiCaps() }, "menu-button", "back-button", "gof-semibold", "movie-menu-back");
            HookFocusSound(back);

            host.Add(p);
            foreach (var m in marks) m(); foreach (var m in stationMarks) m();
            panels["moviePanel"] = p;
            OpenPanel("moviePanel");
            p.schedule.Execute(() =>
            {
                // (laid out by now: what is picked scrolled into view, Start under the hand)
                if (pickedSystem != null) systemScroll.ScrollTo(pickedSystem);
                if (station != null) start.Focus(); else systemGrid.Q<Button>()?.Focus();
            }).ExecuteLater(80);
        }
    }
}
