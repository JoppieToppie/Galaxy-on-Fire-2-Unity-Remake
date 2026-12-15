// StarMapOverlay.cs
// StarMap: the overlay (part of the partial StarMap; its fields are in StarMap.cs).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class StarMap
    {
        /// <summary>A map marker image: the system's own (systems.json "mapMarkers") for "map_ring", "map_ring_selected" or
        /// "map_pulse", else the game's.</summary>
        Texture2D MarkerTex(int system, string name)
        {
            var m = system >= 0 ? ModWorld.MapMarkersOf(system) : null;
            string own = m == null ? null : name == "map_ring" ? m.ring : name == "map_ring_selected" ? m.selected ?? m.ring : name == "map_pulse" ? m.pulse : null;
            return (own != null ? ModRaces.Emblem(m.mod, own) : null) ?? Tex(name);
        }
        Item MakeItem(bool planet)
        {
            var it = new Item { root = new VisualElement { pickingMode = PickingMode.Ignore } };
            it.root.AddToClassList("map-item");
            // Modified: unseen until first placed (Place): for a frame every name box sat at the top left corner.
            it.root.style.visibility = Visibility.Hidden;
            it.pulse = Img(it.root, "map-pulse", Tex("map_pulse"));
            it.ring = Img(it.root, "map-ring", Tex("map_ring"));
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("map-name-row");
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList("map-name-wrap");
            it.name = new Label { pickingMode = PickingMode.Ignore };
            it.name.AddToClassList("map-name");
            it.name.AddToClassList("gof-semibold");
            wrap.Add(it.name);
            it.raceIcon = Img(wrap, "map-race-icon", null);   // (a planet's: its station's own race, stations.json "race")
            row.Add(wrap);
            it.root.Add(row);
            it.line1 = Line(it.root);
            it.line2 = Line(it.root);
            it.visited = Img(it.root, "map-icon", Tex("map_visited"));
            it.visited.style.left = 71.5f - 7f - 18f;
            it.visited.style.top = -71.5f + 10f - 35f + 143f;
            it.story = Img(it.root, "map-icon", Tex("map_story"));
            it.freelance = Img(it.root, "map-icon", Tex("map_freelance"));
            foreach (var icon in new[] { it.story, it.freelance })
            {
                icon.style.left = -71.5f - 7f + (icon == it.freelance ? -22f : 0f);
                icon.style.top = -71.5f + 10f;
                icon.style.display = DisplayStyle.None;
            }
            if (planet)
            {
                it.gate = Img(it.root, "map-icon", Tex("gate_icon"));
                it.gate.style.left = 71.5f - 7f;
                it.gate.style.top = -71.5f + 10f;
            }
            // Icon slot 4, 0x452 "Products finished" (StarMap::drawOnScreenInfo): a pending blueprint product waits there;
            // in the right column, below the gate icon when there is one (BuildPlanetItems).
            it.products = Img(it.root, "map-icon", Tex("map_products"));
            it.products.style.left = 71.5f - 7f;
            it.products.style.top = -71.5f + 10f;
            it.products.style.display = DisplayStyle.None;
            if (ModNpcFactionWar.Enabled)
            {
                it.warIcon = Img(it.root, "map-icon", WarMarkerTexture());
                it.warIcon.style.left = -16f;
                it.warIcon.style.top = -98f;
                it.warIcon.style.display = DisplayStyle.None;
                it.warCount = Line(it.root);
                it.warTime = Line(it.root);
                it.warCount.style.color = new Color(1f, 0.83f, 0.65f);
                it.warTime.style.color = new Color(1f, 0.83f, 0.65f);
                it.warCount.style.display = it.warTime.style.display = DisplayStyle.None;
            }
            labels.Add(it.root);
            return it;
        }

        // Small generated crossed swords, avoiding reliance on a font having the Unicode sword glyph.
        static Texture2D warMarkerTexture;

        static Texture2D WarMarkerTexture()
        {
            if (warMarkerTexture != null) return warMarkerTexture;
            const int size = 32;
            var pixels = new Color32[size * size];
            var blade = new Color32(255, 226, 186, 255);
            var edge = new Color32(205, 57, 44, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool core = false, outline = false;
                    for (int sword = 0; sword < 2; sword++)
                    {
                        int px = sword == 0 ? x : size - 1 - x;
                        int along = px + y, across = px - y;
                        // Blade, crossguard and grip, along the diagonal.
                        core |= (along >= 20 && along <= 54 && Mathf.Abs(across) <= 1) ||
                            (along >= 17 && along <= 20 && Mathf.Abs(across) <= 6) ||
                            (along >= 7 && along < 17 && Mathf.Abs(across) <= 1);
                        outline |= (along >= 18 && along <= 56 && Mathf.Abs(across) <= 3) ||
                            (along >= 15 && along <= 22 && Mathf.Abs(across) <= 8) ||
                            (along >= 5 && along < 19 && Mathf.Abs(across) <= 3);
                    }
                    pixels[y * size + x] = core ? blade : outline ? edge : new Color32(0, 0, 0, 0);
                }
            warMarkerTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "NPC warfare crossed swords", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            warMarkerTexture.SetPixels32(pixels);
            warMarkerTexture.Apply(false, true);
            return warMarkerTexture;
        }


        void ShowWarStatus(Item it, int system, int orbit, bool selected, float y, float pulse)
        {
            if (it.warIcon == null) return;
            bool active = NpcFactionWar.TryGetBattleStatus(system, orbit, out var battle);
            it.warIcon.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            it.warIcon.style.opacity = 0.35f + 0.65f * pulse;
            bool details = active && selected;
            it.warCount.style.display = it.warTime.style.display = details ? DisplayStyle.Flex : DisplayStyle.None;
            if (!details) return;
            it.warCount.style.top = y;
            it.warTime.style.top = y + 30f;
            string attacker = GoF2Remake.Flight.Standing.RaceName(battle.attacker);
            string defender = GoF2Remake.Flight.Standing.RaceName(battle.defender);
            it.warCount.text = $"{attacker} (ATK) {battle.AttackersAlive}/{battle.shipsPerSide}  ·  {defender} (DEF) {battle.DefendersAlive}/{battle.shipsPerSide}";
            long remaining = battle.Remaining(NpcFactionWar.StatusNow);
            string clock = $"{remaining / 60:00}:{remaining % 60:00}";
            it.warTime.text = battle.Paused ? $"AUTO RESOLUTION PAUSED  ·  {clock}" :
                $"AUTO RESOLUTION  ·  {clock}";
            if (Modding.ModNpcFactionWar.LogisticalAdvantage)
                it.warTime.text += $"  ·  SUPPLY ATK {battle.attackerSupply}% / DEF {battle.defenderSupply}%";
        }
        static VisualElement Img(VisualElement parent, string cls, Texture2D tex)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            if (tex != null)
            {
                e.style.backgroundImage = new StyleBackground(tex);
                if (cls == "map-icon") { e.style.width = tex.width; e.style.height = tex.height; }
            }
            parent.Add(e);
            return e;
        }
        static Label Line(VisualElement parent)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.AddToClassList("map-line");
            parent.Add(l);
            return l;
        }
        void BuildSystemItems()
        {
            ConflictZones.Tick(db);   // remake: the fleet battles going on now (single player)
            foreach (var s in db.Systems)
            {
                if (s.index >= suns.Length || suns[s.index] == null) continue;
                var it = MakeItem(false);
                it.name.text = ItemInfo.WithTag(s.name, GameNames.SystemTag(s.index));   // remake mods: the mod's tag, dim
                // Multiplayer: a faction holding a station here (NetFactions).
                string faction = GoF2Remake.Multiplayer.NetFactionsClient.SystemTag(db, s.index);
                if (faction != null) it.name.text += $" [{faction}]";
                it.name.text += SquadMark(s.index, -1) + WorldMark(s.index, -1);   // multiplayer: squadmates here, battles
                if (ConflictZones.At(s.index) != null || RandomEvents.InSystem(s.index) != null) it.name.text += " <color=#ffc766>⚔</color>";   // remake: a fleet battle, a random event here
                it.name.text += MobileMark(s.index, -1);  // remake mods: a mobile station in this system now
                it.name.text += FacilityMark(s.index, -1);   // remake: the player's facilities here
                it.baseName = it.name.text;
                it.name.text += FriendMark(s.index, -1);
                int owner = NpcFactionWar.SystemOwner(s);
                bool owned = ShowsWarOwner(s, owner);
                // Remake: the owner's emblem in the player's standing colours (allied / neutral / enemy), the old radar icon as fallback;
                // remake mods: a mod race's own emblem.
                if (owned) it.raceIcon.style.backgroundImage = new StyleBackground(Modding.ModRaces.Icon(owner) ?? StatusWindow.StandingIcon(owner) ?? Tex($"race_{owner}"));
                it.raceIcon.style.display = owned ? DisplayStyle.Flex : DisplayStyle.None;
                if ((s.index == KaamoClub.SystemIndex && KaamoClub.Owned) || (s.index == Valkyrie.SystemIndex && Valkyrie.Rebuilt))
                {
                    // 0x545, the orange house of the owned Kaamo Club (remake: and of the rebuilt Valkyrie's Herjaza), where an owner's race icon would be.
                    it.raceIcon.style.backgroundImage = new StyleBackground(Tex("map_home"));
                    it.raceIcon.AddToClassList("map-race-icon--home");
                    it.raceIcon.style.display = DisplayStyle.Flex;
                }
                else if (s.index == KaamoClub.SystemIndex)
                {
                    // Remake: the pirate skull (race_8) on the Kaamo Club's system until the club is bought.
                    it.raceIcon.style.backgroundImage = new StyleBackground(Tex("race_8"));
                    it.raceIcon.style.display = DisplayStyle.Flex;
                }
                bool fully = s.stations.Count > 0 && s.stations.TrueForAll(st => Session.VisitedStations.Contains(st));
                it.visited.style.display = fully ? DisplayStyle.Flex : DisplayStyle.None;
                it.pulse.style.display = s.index == currentSystem ? DisplayStyle.Flex : DisplayStyle.None;
                it.pulse.style.backgroundImage = new StyleBackground(MarkerTex(s.index, "map_pulse"));
                it.story.style.display = s.stations.Exists(StoryMarked) ? DisplayStyle.Flex : DisplayStyle.None;
                it.freelance.style.display = FreelanceSystem >= 0 && FreelanceSystem == s.index ? DisplayStyle.Flex : DisplayStyle.None;
                it.products.style.display = Session.PendingProducts.Exists(pp => s.stations.Contains(pp.station)) ? DisplayStyle.Flex : DisplayStyle.None;
                if (builder?.movable != null && builder.movable(s.index)) it.name.style.color = new Color(1f, 0.78f, 0.35f);   // the builder's own
                systemItems[s.index] = it;
            }
        }
        void BuildPlanetItems()
        {
            foreach (var p in planets)
            {
                var it = MakeItem(true);
                it.name.text = ItemInfo.WithTag(StationName(p.station, false), GameNames.StationTag(p.station));
                if (GoF2Remake.Multiplayer.NetFactionsClient.Owner(p.station, out string faction, out _)) it.name.text = $"[{faction}] {it.name.text}";
                else if (Modding.ModNpcFactionWar.Enabled)
                {
                    var system = db.Systems.Find(s => s.stations?.Contains(p.station) == true);
                    if (Modding.ModNpcFactionWar.CanContest(system))
                        it.name.text = $"[{GoF2Remake.Flight.Standing.RaceName(NpcFactionWar.OrbitOwner(system, p.station))}] {it.name.text}";
                }
                it.name.text += SquadMark(-1, p.station) + WorldMark(-1, p.station);   // multiplayer: squadmates at this station, battles
                it.name.text += MobileMark(-1, p.station);  // remake mods: a mobile station in this orbit now
                it.name.text += FacilityMark(-1, p.station);   // remake: the player's facilities here
                it.baseName = it.name.text;
                it.name.text += FriendMark(-1, p.station);
                // Remake mods (a Discord request, 2026-12-01: systems of several races): a station of its own race shows its emblem.
                int ownRace = Modding.ModWorld.StationRace(p.station);
                var raceTex = ownRace < 0 ? null : Modding.ModRaces.Icon(ownRace) ?? StatusWindow.StandingIcon(ownRace) ?? Tex($"race_{ownRace}");
                if (raceTex != null) it.raceIcon.style.backgroundImage = new StyleBackground(raceTex);
                it.raceIcon.style.display = raceTex != null ? DisplayStyle.Flex : DisplayStyle.None;
                it.visited.style.display = Session.VisitedStations.Contains(p.station) ? DisplayStyle.Flex : DisplayStyle.None;
                it.gate.style.display = p.gate ? DisplayStyle.Flex : DisplayStyle.None;
                it.pulse.style.display = p.station == currentStation ? DisplayStyle.Flex : DisplayStyle.None;
                it.pulse.style.backgroundImage = new StyleBackground(MarkerTex(zoomSystem, "map_pulse"));
                it.story.style.display = StoryMarked(p.station) ? DisplayStyle.Flex : DisplayStyle.None;
                it.freelance.style.display = p.station == FreelanceTarget ? DisplayStyle.Flex : DisplayStyle.None;
                it.products.style.display = Session.PendingProducts.Exists(pp => pp.station == p.station) ? DisplayStyle.Flex : DisplayStyle.None;
                if (p.gate) it.products.style.top = -71.5f + 10f + 26f;   // the slots stack downward in 26 px steps
                planetItems.Add(it);
            }
        }
        void BuildKey()
        {
            keyBox.Clear();
            // StarMap::drawKey rows (drawn bottom-up there): Story, Freelance, Jumpgate, Already visited, Products finished.
            foreach (var (img, text) in new[] { ("map_story", 555), ("map_freelance", 556), ("gate_icon", 547), ("map_visited", 401), ("map_products", 274) })
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("key-row");
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.AddToClassList("key-icon-cell");
                Img(cell, "map-icon", Tex(img)).style.position = Position.Relative;
                row.Add(cell);
                var l = new Label(T(text)) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("key-label");
                row.Add(l);
                keyBox.Add(row);
            }
            if (ModNpcFactionWar.Enabled)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("key-row");
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.AddToClassList("key-icon-cell");
                Img(cell, "map-icon", WarMarkerTexture()).style.position = Position.Relative;
                row.Add(cell);
                var label = new Label("Active NPC fleet battle") { pickingMode = PickingMode.Ignore };
                label.AddToClassList("key-label");
                row.Add(label);
                keyBox.Add(row);
            }
        }
        void ToggleKey()
        {
            keyShown = !keyShown;
            keyBox.EnableInClassList("key-box--shown", keyShown);
        }
        bool Project(Vector3 unityWorld, out Vector2 panel)
        {
            panel = Vector2.zero;
            if (cam == null || root?.panel == null) return false;
            var v = cam.WorldToViewportPoint(unityWorld);
            if (v.z <= 0f) return false;
            var size = PanelSize;   // the map camera always fills the screen
            panel = new Vector2(v.x * size.x, (1f - v.y) * size.y);
            return true;
        }
        Vector2 PanelSize => root != null ? root.layout.size : new Vector2(1920f, 1080f);
        static void Place(VisualElement e, Vector2 p)
        {
            e.style.left = p.x;
            e.style.top = p.y;
            e.style.visibility = StyleKeyword.Null;   // Modified: shown once placed (MakeItem)
        }

        float nextMapFriendsRefresh;

        int mapFriendRevision = -1;

        void RefreshMapFriends()
        {
            if (builder != null || !GoF2Remake.Multiplayer.NetGame.Active) return;
            var state = GoF2Remake.Multiplayer.NetState.Instance;
            if (state == null || !state.IsSpawned) return;
            if (Time.unscaledTime >= nextMapFriendsRefresh)
            {
                nextMapFriendsRefresh = Time.unscaledTime + 4f;
                state.FriendListRequestRpc();
            }
            if (mapFriendRevision == state.FriendRevision) return;
            mapFriendRevision = state.FriendRevision;
            foreach (var kv in systemItems)
                kv.Value.name.text = kv.Value.baseName + FriendMark(kv.Key, -1);
            for (int k = 0; k < planetItems.Count && k < planets.Count; k++)
                planetItems[k].name.text = planetItems[k].baseName + FriendMark(-1, planets[k].station);
        }


        string FriendMark(int system, int station)
        {
            if (builder != null || !GoF2Remake.Multiplayer.NetGame.Active) return "";
            var state = GoF2Remake.Multiplayer.NetState.Instance;
            if (state == null || !state.FriendsAvailable) return "";
            int count = 0;
            var names = new System.Text.StringBuilder();
            foreach (var friend in state.FriendList)
            {
                if (friend.request || !friend.online || friend.orbit < 0) continue;
                if (station >= 0 ? friend.orbit != station : SystemOf(friend.orbit) != system) continue;
                count++;
                if (station < 0) continue;
                if (names.Length > 0) names.Append(", ");
                names.Append((friend.name ?? "Pilot").Replace("<", "").Replace(">", ""));
            }
            if (count == 0) return "";
            return station >= 0 ? $"\n<color=#66dfff>◆ {names}</color>" : $" <color=#66dfff>◆{count}</color>";
        }
        void UpdateOverlay()
        {
            RefreshMapFriends();
            var size = PanelSize;
            float pulse = (Mathf.Sin(timeMs * 0.005f) + 1f) * 0.5f;
            float galaxyAlpha = fade / 255f, systemAlpha = 1f - galaxyAlpha;

            foreach (var kv in systemItems)
            {
                int i = kv.Key;
                var it = kv.Value;
                bool front = Project(suns[i].position, out var p);
                bool show = front && galaxyAlpha > 0.01f && p.x > -50f && p.y > -50f && p.x < size.x + 50f && p.y < size.y + 50f
                            && !(revealing && i == revealSystem);
                it.root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                Place(it.root, p);
                bool sel = i == selected, other = selected >= 0 && !sel;
                it.root.style.opacity = galaxyAlpha;
                float labelScale = Mathf.Lerp(1f, 0.75f, OverviewEase);
                it.root.style.scale = new Scale(new Vector3(labelScale, labelScale, 1f));
                it.ring.EnableInClassList("map-ring--selected", sel);
                it.ring.style.backgroundImage = new StyleBackground(MarkerTex(i, sel ? "map_ring_selected" : "map_ring"));
                it.ring.style.opacity = other ? 64f / 255f : 1f;
                it.name.EnableInClassList("map-name--selected", sel);
                it.name.style.opacity = other ? 64f / 255f : 1f;
                if (it.raceIcon != null) it.raceIcon.style.opacity = other ? 64f / 255f : 1f;
                it.pulse.style.opacity = pulse;
                var sys = SystemAt(db, i);
                int owner = NpcFactionWar.SystemOwner(sys);
                string controller = sel ? WarControlLabel(sys, owner) : null;
                if (sel && NpcFactionWar.IsFrontline(db, sys))
                    controller = controller == null ? "Frontline" : controller + " · Frontline";
                float y = 68.5f + 30f;
                if (sel && controller != null) { it.line1.text = controller; it.line1.style.top = y; y += 30f; }
                it.line1.style.display = sel && controller != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (Modding.ModNpcFactionWar.Enabled && sys.index != KaamoClub.SystemIndex && !(sys.index == Valkyrie.SystemIndex && Valkyrie.Rebuilt) && it.raceIcon != null)
                {
                    bool owned = ShowsWarOwner(sys, owner);
                    it.raceIcon.style.display = owned ? DisplayStyle.Flex : DisplayStyle.None;
                    if (owned) it.raceIcon.style.backgroundImage = new StyleBackground(Modding.ModRaces.Icon(owner) ??
                        StatusWindow.StandingIcon(owner) ?? Tex($"race_{owner}"));
                }
                it.line2.style.display = sel ? DisplayStyle.Flex : DisplayStyle.None;
                if (sel) SetSecurity(it.line2, GalaxyMap.SecurityOf(sys), y, i);
                ShowWarStatus(it, i, -1, sel, y + 30f, pulse);
                if (sel) it.root.BringToFront();
            }

            for (int k = 0; k < planetItems.Count; k++)
            {
                var it = planetItems[k];
                bool front = planetObjects[k] != null && Project(planetObjects[k].position, out var p) && systemAlpha > 0.01f;
                it.root.style.display = front ? DisplayStyle.Flex : DisplayStyle.None;
                if (!front) continue;
                Project(planetObjects[k].position, out p);
                Place(it.root, p);
                bool sel = k == selectedPlanet, other = selectedPlanet >= 0 && !sel;
                it.root.style.opacity = systemAlpha;
                it.ring.EnableInClassList("map-ring--selected", sel);
                it.ring.style.backgroundImage = new StyleBackground(MarkerTex(zoomSystem, sel ? "map_ring_selected" : "map_ring"));
                it.ring.style.opacity = other ? 64f / 255f : 1f;
                it.name.EnableInClassList("map-name--selected", sel);
                it.name.style.opacity = other ? 64f / 255f : 1f;
                it.pulse.style.opacity = pulse;
                if (constructionOrbitAllowed != null)
                {
                    bool vacant = constructionOrbitAllowed(planets[k].station);
                    it.name.style.color = vacant ? new Color(0.53f, 0.94f, 0.72f) : new Color(0.65f, 0.65f, 0.65f);
                    it.ring.style.opacity = vacant ? 1f : 0.25f;
                    it.line1.text = vacant ? (plannerPurpose == "jumpgate" ? "GATE SITE AVAILABLE" : "VACANT SITE") : "UNAVAILABLE";
                    it.line1.style.display = DisplayStyle.Flex;
                    it.line1.style.top = 68.5f + 30f;
                    it.line2.style.display = DisplayStyle.None;
                    ShowWarStatus(it, zoomSystem, planets[k].station, false, 0f, pulse);
                    continue;
                }
                int tech = StationAt(db, planets[k].station)?.techLevel ?? 0;
                it.line1.style.display = sel && tech > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (sel && tech > 0) { it.line1.text = $"{T(133)}: {tech}"; it.line1.style.top = 68.5f + 30f; }
                // Remake mods: what the place is (stations.json "subtitle") under the tech level.
                string sub = sel ? Modding.ModWorld.Subtitle(planets[k].station) : null;
                it.line2.style.display = sub != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (sub != null) { it.line2.text = sub; it.line2.style.color = Color.white; it.line2.style.top = 68.5f + (tech > 0 ? 60f : 30f); }
                ShowWarStatus(it, zoomSystem, planets[k].station, sel, 98.5f + (tech > 0 ? 30f : 0f) + (sub != null ? 30f : 0f), pulse);
                if (sel) it.root.BringToFront();
            }

            // System block (system view) and the energy line (with a drive, another system selected).
            bool inSystem = systemView || zoomDir != 0;
            UpdatePlanetLore(inSystem, systemAlpha);
            systemHeader.style.display = inSystem && zoomSystem >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            systemHeader.style.opacity = systemAlpha;
            int energySystem = inSystem ? zoomSystem : selected;
            bool energy = jumpDrive && energySystem >= 0 && energySystem != currentSystem && cells > 0;
            // Remake (jumpgate route planning): without a drive the line counts the gate jumps of the planned route.
            bool route = !energy && PlansRoute && routePath != null && energySystem == selected;
            energyLine.style.display = energy || route ? DisplayStyle.Flex : DisplayStyle.None;
            if (energy)
            {
                string risk = DriveFailureRisk(energySystem);
                energyLine.text = $"{T(578)} {cells} / {cellsInCargo}" + (risk != null ? "  ·  " + risk : "");
                energyLine.EnableInClassList("energy-line--short", cellsInCargo < cells);
            }
            else if (route)
            {
                energyLine.text = safeRoutePath == null ? RouteJumpsText(routePath.Count - 1)
                    : $"{RouteJumpsText(routePath.Count - 1)}  ·  {RouteSafestText}: {JumpCountText(safeRoutePath.Count - 1)}";
                energyLine.EnableInClassList("energy-line--short", false);
            }
            touch.MarkDirtyRepaint();
        }
        /// <summary>The selected planet's lore panel (stations.json "description"), in the system view only.</summary>
        void UpdatePlanetLore(bool inSystem, float alpha)
        {
            if (planetLore == null) return;
            int st = inSystem && selectedPlanet >= 0 && selectedPlanet < planets.Count ? planets[selectedPlanet].station : -1;
            string lore = st >= 0 ? Modding.ModWorld.Description(st) : null;
            planetLore.style.display = lore != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (lore == null) { loreStation = int.MinValue; return; }
            planetLore.style.opacity = alpha;
            if (st == loreStation) return;
            loreStation = st;
            string name = ItemInfo.WithTag(db.Stations.Find(x => x.index == st)?.name ?? "", GameNames.StationTag(st));
            string sub = Modding.ModWorld.Subtitle(st);
            planetLore.Q<Label>(className: "planet-lore-title").text = string.IsNullOrEmpty(sub) ? name : $"{name} · {sub}";
            planetLore.Q<Label>(className: "planet-lore-text").text = lore;
        }
        /// <summary>db.Systems.Find(s => s.index == i) without the lambda (every label, every frame): the list is in index order.</summary>
        static SystemData SystemAt(Database db, int i)
        {
            var l = db.Systems;
            if (i >= 0 && i < l.Count && l[i].index == i) return l[i];
            for (int k = 0; k < l.Count; k++) if (l[k].index == i) return l[k];
            return null;
        }

        /// <summary>db.Stations.Find(s => s.index == i) without the lambda.</summary>
        static StationData StationAt(Database db, int i)
        {
            var l = db.Stations;
            if (i >= 0 && i < l.Count && l[i].index == i) return l[i];
            for (int k = 0; k < l.Count; k++) if (l[k].index == i) return l[k];
            return null;
        }

        static void SetSecurity(Label l, int level, float top, int system)
        {
            level = Mathf.Clamp(level, 0, 3);
            string text = T(402 + level);
            // Remake option (Settings.SystemScaling, players' request 2026-10-20): the enemies' level here beside it.
            if (Settings.SystemScaling)
                text = string.Format(Localization.Extra("securityEnemyLevel", "{0} · enemies level ~{1}"), text, GalaxyMap.SystemLevel(level));
            l.text = text + ConflictZones.InfoLine(system) + RandomEvents.InfoLine(system);   // remake: a fleet battle, a random event (Data.RandomEvents) here
            l.style.color = (Color)GalaxyMap.SecurityColours[level];
            l.style.top = top;
        }

        static bool ShowsWarOwner(SystemData system, int owner) => system != null &&
            (GalaxyMap.HasOwner(system.index) || owner != system.raceId) &&
            (owner >= 0 && owner <= 3 || Modding.ModRaces.Is(owner));


        static string WarControlLabel(SystemData system, int owner) =>
            ShowsWarOwner(system, owner) ? GoF2Remake.Flight.Standing.RaceName(owner) :
            Modding.ModNpcFactionWar.Enabled && owner < 0 && Modding.ModNpcFactionWar.CanContest(system) ? "Contested" : null;
        void FillSystemHeader(int system)
        {
            var sys = db.Systems.Find(s => s.index == system);
            if (sys == null) return;
            int owner = NpcFactionWar.SystemOwner(sys);
            bool owned = ShowsWarOwner(sys, owner);
            var logo = root.Q("systemLogo");
            var tex = !owned ? null : Modding.ModRaces.Is(owner) ? Modding.ModRaces.Icon(owner) : Tex($"logo_{owner}");   // (a mod race: its emblem)
            logo.style.display = tex != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (tex != null)
            {
                bool modRace = Modding.ModRaces.Is(owner);   // (a mod race's emblem at a logo's size, whatever its PNG's)
                logo.style.backgroundImage = new StyleBackground(tex);
                logo.style.width = modRace ? 120f : tex.width; logo.style.height = modRace ? 120f : tex.height;
            }
            root.Q<Label>("systemName").text = ItemInfo.WithTag(sys.name, GameNames.SystemTag(sys.index));
            var race = root.Q<Label>("systemRace");
            string controller = WarControlLabel(sys, owner);
            race.text = controller ?? "";
            race.style.display = controller != null ? DisplayStyle.Flex : DisplayStyle.None;
            SetSecurity(root.Q<Label>("systemSecurity"), GalaxyMap.SecurityOf(sys), 0f, system);
            root.Q<Label>("systemSecurity").style.top = StyleKeyword.Auto;
        }
        /// <summary>StarMap::draw lines: the route network (white, alpha 34) and the pulse toward the gate neighbours.</summary>
        void DrawLines(MeshGenerationContext ctx)
        {
            if (cam == null || fade <= 0f) return;
            var p2d = ctx.painter2D;
            p2d.lineWidth = 2f;
            p2d.lineCap = LineCap.Round;
            float a = Mathf.Min(fade, 34f) / 255f;
            p2d.strokeColor = new Color(1f, 1f, 1f, a);
            foreach (var s in db.Systems)
            {
                if (s.index >= suns.Length || suns[s.index] == null) continue;
                foreach (int to in s.jumpRoutesTo)
                {
                    if (to < 0 || to >= suns.Length || suns[to] == null) continue;
                    if (revealing && (to == revealSystem || s.index == revealSystem)) continue;
                    DrawSegment(p2d, suns[s.index].position, suns[to].position);
                }
            }
            float t = (101f - (timeMs / 10f) % 99f) / 100f;
            DrawMissionRoute(p2d, t);
            if (jumpDrive || current == null || suns[currentSystem] == null) return;
            p2d.strokeColor = new Color(1f, 1f, 1f, Mathf.Min(255f * t, fade) / 255f);
            foreach (int to in current.jumpRoutesTo)
            {
                if (to < 0 || to >= suns.Length || suns[to] == null) continue;
                if (revealing && to == revealSystem) continue;
                var target = suns[to].position;
                DrawSegment(p2d, suns[currentSystem].position, target + t * (suns[currentSystem].position - target));
            }
        }
        /// <summary>StarMap::draw, mission mode: the route segment by segment on the pulse's cycle (+0xe8 advances when t wraps).
        /// Remake: also the planned gate route to the selection on the station's and the gate's maps (PlanRoute).</summary>
        void DrawMissionRoute(Painter2D p2d, float t)
        {
            if (routePath == null || routePath.Count < 2) return;
            if (t > lastRouteT) routeSegment = (routeSegment + 1) % (routePath.Count - 1);   // t wrapped: the next segment
            lastRouteT = t;
            float a = fade / 255f;
            p2d.lineWidth = 3f;
            // Remake: the safest route, where it differs, steady in the Secure colour under the fastest one.
            if (safeRoutePath != null)
            {
                p2d.strokeColor = new Color(0f, 237f / 255f, 0f, a * 0.8f);
                for (int i = 0; i + 1 < safeRoutePath.Count; i++)
                {
                    var from = suns[safeRoutePath[i]]; var to = suns[safeRoutePath[i + 1]];
                    if (from != null && to != null) DrawSegment(p2d, from.position, to.position);
                }
            }
            p2d.strokeColor = new Color(1f, 1f, 0f, a);
            for (int i = 0; i < routeSegment; i++)
            {
                var from = suns[routePath[i]]; var to = suns[routePath[i + 1]];
                if (from != null && to != null) DrawSegment(p2d, from.position, to.position);
            }
            var s0 = suns[routePath[routeSegment]]; var s1 = suns[routePath[routeSegment + 1]];
            if (s0 != null && s1 != null)
            {
                p2d.strokeColor = new Color(1f, 1f, 0f, Mathf.Min(t, a));
                DrawSegment(p2d, s0.position, s1.position + t * (s0.position - s1.position));
            }
            p2d.lineWidth = 2f;
        }
        void DrawSegment(Painter2D p2d, Vector3 a, Vector3 b)
        {
            bool fa = Project(a, out var pa), fb = Project(b, out var pb);
            if (!fa && !fb) return;
            if (!fa || !fb)
            {
                // Clip the end behind the camera to just in front of the near plane.
                var near = cam.transform.position + cam.transform.forward * (cam.nearClipPlane * 1.01f);
                var n = cam.transform.forward;
                Vector3 front = fa ? a : b, back = fa ? b : a;
                float da = Vector3.Dot(front - near, n), db2 = Vector3.Dot(back - near, n);
                var clipped = Vector3.Lerp(front, back, da / (da - db2));
                if (!Project(clipped, out var pc)) return;
                if (fa) pb = pc; else pa = pc;
            }
            p2d.BeginPath();
            p2d.MoveTo(pa);
            p2d.LineTo(pb);
            p2d.Stroke();
        }
        /// <summary>Multiplayer: the squadmates in 'system' (a count) or at 'station' (their names), green; red with "⚠" when
        /// one of them calls for help (NetDistress). "" = none (or no session). Read when the map opens.</summary>
        /// <summary>Multiplayer (the world director, NetWorldClient): a battle announced or running in 'system' / at 'station'
        /// (orange "⚔"), the operation's station (blue "★"). "" = none.</summary>
        string WorldMark(int system, int station)
        {
            var w = GoF2Remake.Multiplayer.NetWorldClient.State;
            if (w == null) return "";
            var sb = new System.Text.StringBuilder();
            bool Here(int st) => station >= 0 ? st == station : db.Stations.Find(x => x.index == st)?.system == system;
            foreach (var e in w.events)
                if (!e.Over && Here(e.station)) sb.Append(station >= 0 ? $"\n<color=#ffc766>⚔ {e.title}</color>" : " <color=#ffc766>⚔</color>");
            if (w.hasOp && w.op.state <= 1 && Here(w.op.station)) sb.Append(station >= 0 ? $"\n<color=#8fd9ff>★ {w.op.title}</color>" : " <color=#8fd9ff>★</color>");
            return sb.ToString();
        }

        string SquadMark(int system, int station)
        {
            if (!GoF2Remake.Multiplayer.NetGame.Active) return "";
            var me = GoF2Remake.Multiplayer.NetPlayer.Local;
            int count = 0;
            bool distress = false;
            var names = new System.Text.StringBuilder();
            foreach (var m in GoF2Remake.Multiplayer.NetSquad.Members())
            {
                if (m == null || m == me || GoF2Remake.Multiplayer.NetArena.IsArenaOrbit(m.Station)) continue;
                var st = db.Stations.Find(x => x.index == m.Station);
                if (st == null || (station >= 0 ? st.index != station : st.system != system)) continue;
                count++;
                distress |= m.Distress;
                if (names.Length > 0) names.Append(", ");
                names.Append(m.Distress ? "⚠ " : "").Append(m.DisplayName);
            }
            if (count == 0) return "";
            string colour = distress ? "#ff6655" : "#78e68c";
            return station >= 0 ? $"\n<color={colour}>● {names}</color>" : $" <color={colour}>{(distress ? "⚠" : "●")}{count}</color>";
        }
        /// <summary>Remake mods: the mobile stations (Modding.MobileStations) in 'system' (their names) or in the orbit of
        /// 'station' (their names and how long until they leave its system), amber. "" = none. Read when the map opens.</summary>
        /// <summary>Remake (Data.Facilities, the user: "show on the map", for the wear and breakdowns): the player's
        /// facilities at a station, one line each (red broken, amber full, else green), or a system's one mark (red when
        /// one there needs a visit).</summary>
        string FacilityMark(int system, int station)
        {
            if (!Facilities.Enabled || Session.Facilities.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            bool any = false, needed = false;
            foreach (var f in Session.Facilities)
            {
                if (station >= 0 ? f.station != station : SystemOf(f.station) != system) continue;
                bool broken = Facilities.Broken(f);
                bool full = !broken && Facilities.Stored(db, f) >= Facilities.Capacity(db, f.station, f.item, f.tier);
                any = true;
                needed |= broken || full;
                if (station < 0) continue;
                string state = broken ? $"  ·  {Localization.Extra("facilityRowBroken", "Broken")}" : full ? $"  ·  {Localization.Extra("facilityRowFull", "Full")}" : "";
                sb.Append($"\n<color={(broken ? "#ff6b5b" : full ? "#ffc766" : "#9fd8a8")}>{Facilities.Title(f.item)}{state}</color>");
            }
            if (station < 0 && any) sb.Append($" <color={(needed ? "#ff6b5b" : "#9fd8a8")}>◆</color>");
            return sb.ToString();
        }

        string MobileMark(int system, int station)
        {
            var mobiles = ModWorld.Mobiles();
            if (mobiles.Count == 0) return "";
            double now = MobileStations.Clock;
            var sb = new System.Text.StringBuilder();
            foreach (int mobile in mobiles)
            {
                int host = MobileStations.HostAt(mobile, now);
                if (host < 0 || (station >= 0 ? host != station : SystemOf(host) != system)) continue;
                string name = db.Stations.Find(x => x.index == mobile)?.name ?? "?";
                if (station < 0) { sb.Append($" <color=#ffb347>● {name}</color>"); continue; }
                double remaining = MobileStations.LeavesSystemIn(mobile, now);
                if (double.IsInfinity(remaining)) { sb.Append($"\n<color=#ffb347>● {name}</color>"); continue; }
                int minutes = Mathf.Max(1, Mathf.CeilToInt((float)remaining / 60f));
                sb.Append($"\n<color=#ffb347>● {name} · {Localization.Extra("mapMobileLeaves", "leaves in {0} min").Replace("{0}", minutes.ToString())}</color>");
            }
            return sb.ToString();
        }
    }
}
