// ModBuilderSpaceView.cs
// Remake-only: the Mod Builder's screen over the Space scene (Modding.ModBuilder.InSpace), where its space kinds are edited:
// Stations (in their own orbit: the station at the centre, its planet and sun behind it) and Weapon fx (a firing range in the
// builder's orbit: ModBuilderSpaceViewFx). The flight HUD hides and hands its Update over (FlightHud), the flight level holds
// the player's ship still (SpaceLevel.HoldForBuilder) and the chase camera is off: this screen's camera orbits the station or
// the range (drag turns, the middle button pans, the wheel zooms; on touch two fingers pinch and pan, TwoFingerTouch). The other kinds load the Station scene (ModBuilder.GoTo).
// Stations: the project's stations.json (ProjectStation, Modding/README.md "Stations"): left the new stations and the changes
// to others, right the name, its system (the game's, the project's or another mod's: a dependency), tech level, planet, the
// look (a game station's, a .glb of its own or one of the game's models, its size and turn), what ships bump into, its
// hangar and bar (the race's or a room of the project), its planet image and music. A change to its looks builds the orbit
// again (the game reads the project, the scene loads); Play from here starts a play test docked at it.

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.World;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using GoF2Remake.Flight;

namespace GoF2Remake.UI
{
    public partial class ModBuilderSpaceView : ModBuilderScreen
    {
        const float M = 0.05f;
        readonly SpaceLevel level;
        VisualElement viewport;
        // the orbit camera: the point it turns about, yaw / pitch (rad), distance (m)
        Vector3 pivot;
        float yaw = 0.7f, pitch = 0.25f, distance = 3000f, radius = 1000f;
        bool dragging, panning, twoFingers;
        readonly TwoFingerTouch touch2 = new TwoFingerTouch();
        Vector2 last;
        Vector2 pendingTurn;

        VisualElement stationList, stationPage;
        ProjectStation currentStation;

        static readonly string[] InteriorRaces = { "terran", "vossk", "nivelian", "midorian" };

        protected override void BuildViewport(VisualElement root)
        {
            viewport = Add(root, new VisualElement { name = "mbsViewport" }, "mbv-viewport");
            viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            viewport.RegisterCallback<PointerCaptureOutEvent>(_ => EndPointerDrag());
            viewport.RegisterCallback<PointerCancelEvent>(e =>
            {
                if (viewport.HasPointerCapture(e.pointerId)) viewport.ReleasePointer(e.pointerId);
                EndPointerDrag();
            });
            viewport.RegisterCallback<WheelEvent>(e => { if (!ModalOpen) distance = Mathf.Clamp(distance * Mathf.Pow(0.85f, -Mathf.Sign(e.delta.y)), radius * 0.3f, radius * 12f); e.StopPropagation(); });
        }

        protected override void AddTopButtons(VisualElement top) => TopButton(top, T("mbPlay", "Play"), ShowPlayMenu, "mbv-play-button");

        public ModBuilderSpaceView(SpaceLevel level, VisualElement hudRoot, Action<bool> sound) : base(hudRoot, sound)
        {
            this.level = level;
            var left = leftGroups[(int)ModBuilder.Kind.Stations];
            stationList = ListPanel(left, T("mbStations", "Stations"));
            Act(left, T("mbNewStation", "+ New station"), NewStation, "mbv-add");
            Act(left, T("mbChangeStation", "Change a station"), () => PickRef(RefKind.Station, T("mbChangeStationTitle", "Change a station"), e => ChangeStation(e.value),
                                                                                e => !e.own && !Project.Stations.Any(s => s.IsOverride && s.OverrideRef == e.value)), "mbv-add", "mbv-change");
            Act(left, T("mbRemoveStation", "Remove"), AskRemoveStation, "mbv-danger", "mbv-remove");
            stationPage = PagePanel(rightGroups[(int)ModBuilder.Kind.Stations]);
            BuildFxPanels(leftGroups[(int)ModBuilder.Kind.WeaponFx], rightGroups[(int)ModBuilder.Kind.WeaponFx]);
            BuildNpcPanels(leftGroups[(int)ModBuilder.Kind.NpcShips], rightGroups[(int)ModBuilder.Kind.NpcShips]);
            FinishLayout();
            currentStation = Project?.Stations.FirstOrDefault(s => s.Ref == ModBuilder.SpaceStationRef) ?? Project?.Stations.FirstOrDefault(s => StationNumberOf(s) == Session.StationIndex)
                             ?? Project?.Stations.FirstOrDefault();
            SelectKind(ModBuilder.OpenKind);
            ShowProblems();
        }

        protected override bool EditsHere(ModBuilder.Kind k) => ModBuilder.PlaceOf(k) == ModBuilder.Place.Space;

        protected override void ShowKind(ModBuilder.Kind k, ModBuilder.Kind was)
        {
            if (k == ModBuilder.Kind.AiTools) { StopRange(); return; }   // the AI tools' tab: the orbit stays as it is
            bool fx = k == ModBuilder.Kind.WeaponFx;
            if (level.Player != null) foreach (var r in level.Player.GetComponentsInChildren<Renderer>(true)) r.enabled = fx;   // the shooter only in the range
            if (k == ModBuilder.Kind.NpcShips) { StopRange(); ShowNpcKind(); return; }
            HideNpcKind();
            if (fx) { RebuildFx(); BuildFxPage(); StartRange(); }
            else { StopRange(); RebuildStations(); BuildStationPage(); FrameStation(); }
        }

        protected override void OnReloaded()
        {
            if (kind == ModBuilder.Kind.WeaponFx) { RebuildFx(); BuildFxPage(); RestartRange(); }
            else if (kind == ModBuilder.Kind.NpcShips) { RebuildNpcList(); BuildNpcPage(); ShowNpcPreview(false); }
            else { RebuildStations(); BuildStationPage(); }
        }

        protected override Action BeforeUndo()
        {
            string st = currentStation?.Ref, it = currentFx?.Ref, effect = currentEffect?.Id, npc = currentNpc?.Ref;
            return () =>
            {
                currentStation = Project.Stations.FirstOrDefault(s => s.Ref == st) ?? Project.Stations.FirstOrDefault();
                currentNpc = Project.NpcShips.FirstOrDefault(s => s.Ref == npc) ?? Project.NpcShips.FirstOrDefault();
                currentFx = Project.Items.FirstOrDefault(i => i.Ref == it);
                currentEffect = effect != null ? Project.FindWeaponEffect(effect) : null;
                OnReloaded();
            };
        }

        protected override bool Dragging => dragging || panning || npcDragging || orbitDragging;

        // ---- the camera -------------------------------------------------------------------------------------------

        void FrameStation()
        {
            var st = level.Station;
            var b = new Bounds(Vector3.zero, Vector3.one * 200f);
            bool any = false;
            if (st != null)
                foreach (var r in st.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r is ParticleSystemRenderer) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
            pivot = b.center;
            radius = Mathf.Clamp(b.extents.magnitude, 100f, 20000f);
            distance = radius * 2.4f;
            ApplyAiView();
        }

        void ApplyCamera(float dt)
        {
            var cam = level.mainCamera;
            if (cam == null) return;
            if (pendingTurn != Vector2.zero)
            {
                var step = pendingTurn * (1f - Mathf.Exp(-dt / 25f));
                if (pendingTurn.sqrMagnitude < 0.01f) step = pendingTurn;
                pendingTurn -= step;
                var turn = Settings.OrbitTurn(step);   // #121: the camera views' own inversion
                yaw += turn.x * 0.005f;
                pitch = Mathf.Clamp(pitch - turn.y * 0.005f, -1.45f, 1.45f);
            }
            var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            var pos = pivot + dir * distance;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pivot - pos, Vector3.up));
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, (distance + radius * 2f) * 1.5f);
            cam.nearClipPlane = Mathf.Clamp(distance * 0.002f, 0.3f, 20f);
        }

        static Vector2 ScreenPos() => Pointer.current != null ? Pointer.current.position.ReadValue() : Vector2.zero;

        void OnPointerDown(PointerDownEvent e)
        {
            if (ModalOpen) return;
            last = ScreenPos();
            if (kind == ModBuilder.Kind.NpcShips && NpcPointerDown(e.button)) { viewport.CapturePointer(e.pointerId); return; }   // a hardpoint or pad
            if (kind == ModBuilder.Kind.Stations && OrbitPointerDown(e.button)) { viewport.CapturePointer(e.pointerId); return; }   // a place of its orbit
            dragging = e.button == 0 || e.button == 1;
            panning = e.button == 2;
            viewport.CapturePointer(e.pointerId);
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (!viewport.HasPointerCapture(e.pointerId)) return;
            if (!UiPointerButtons.AnyHeld(e)) { viewport.ReleasePointer(e.pointerId); EndPointerDrag(); return; }
            if (npcDragging) { NpcPointerMove(); return; }
            if (orbitDragging) { OrbitPointerMove(); return; }
            var p = ScreenPos();
            var d = (p - last) * (1080f / Mathf.Max(1, Screen.height));
            last = p;
            if (panning)
            {
                var cam = level.mainCamera.transform;
                float k = distance * 0.0012f;
                pivot -= cam.right * d.x * k + cam.up * d.y * k;
            }
            else if (dragging && !twoFingers) pendingTurn += new Vector2(d.x, d.y);
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (!viewport.HasPointerCapture(e.pointerId)) return;
            viewport.ReleasePointer(e.pointerId);
            EndPointerDrag();
        }

        void EndPointerDrag()
        {
            if (!Dragging) return;
            dragging = panning = false;
            NpcPointerUp();
            OrbitPointerUp();
        }

        // ---- per frame ----------------------------------------------------------------------------------------

        public void Update()
        {
            float dt = Time.unscaledDeltaTime * 1000f;
            UpdateRemoveButtons();
            if (!UpdateCommon(dt)) return;
            if (!ReadCommonKeys())
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    float f = dt / OriginalFrame.Ms;
                    float l = kb.leftArrowKey.isPressed || kb.aKey.isPressed ? 1f : 0f, r = kb.rightArrowKey.isPressed || kb.dKey.isPressed ? 1f : 0f;
                    float u = kb.upArrowKey.isPressed || kb.wKey.isPressed ? 1f : 0f, dn = kb.downArrowKey.isPressed || kb.sKey.isPressed ? 1f : 0f;
                    yaw += (r - l) * 0.03f * f;
                    pitch = Mathf.Clamp(pitch + (u - dn) * 0.03f * f, -1.45f, 1.45f);
                    float z = (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed ? 1f : 0f) - (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed ? 1f : 0f);
                    if (z != 0f) distance = Mathf.Clamp(distance * Mathf.Pow(1.03f, z * f), radius * 0.3f, radius * 12f);
                }
            }
            if (kind == ModBuilder.Kind.WeaponFx) UpdateRange(dt);
            if (kind == ModBuilder.Kind.NpcShips) UpdateNpc(dt);
            UpdateOrbitGizmo();   // the Stations kind's handles (gone in the other kinds)
            // Touch: two fingers on the view pinch to zoom and move it (the first one went down on the view: not a panel).
            twoFingers = touch2.Read(out float zoom, out var pan) && (dragging || panning);
            if (twoFingers)
            {
                pendingTurn = Vector2.zero;
                distance = Mathf.Clamp(distance * zoom, radius * 0.3f, radius * 12f);
                var cam = level.mainCamera != null ? level.mainCamera.transform : null;
                float k = distance * 0.0012f;
                if (cam != null) pivot -= cam.right * pan.x * k + cam.up * pan.y * k;
            }
            ApplyCamera(dt);
        }

        public void Dispose()
        {
            DisposeAi();
            StopRange();
            DisposeNpc();
            HideOrbitGizmo();
            SaveNow();
        }

        // ---- the play menu ------------------------------------------------------------------------------------

        void ShowPlayMenu()
        {
            var choices = new List<(string, Texture2D, Action)>
            {
                (T("mbPlayHere", "Play from this orbit's station"), null, () => { if (!TrySaveNow()) return; ModBuilder.Reload(); ModBuilderPlay.Start(); }),
            };
            int station = currentStation != null ? StationNumberOf(currentStation) : -1;
            var orbit = currentStation != null ? Obj(currentStation, "orbit") : null;
            if (station >= 0 && orbit?["externalDocks"] is JArray docks && docks.Count > 0)
            {
                foreach (var ship in Project.Ships.Where(s => s.Mounts != null && s.Mounts.Any(m => m.slotType == 8)))
                {
                    var selectedShip = ship;
                    for (int i = 0; i < docks.Count; i++)
                    {
                        int point = i;
                        string label = string.Format(T("mbPlayExternalDock", "Test {0} externally docked · point {1}"), selectedShip.Name ?? selectedShip.LocalId, point + 1);
                        choices.Add((label, null, () =>
                        {
                            Project.LastShip = selectedShip.Ref;
                            if (!TrySaveNow()) return;
                            ModBuilder.Ship = selectedShip;
                            ModBuilder.Reload();
                            ModBuilderPlay.StartExternalDockTest(station, point);
                        }));
                    }
                }
            }
            ShowPicker(T("mbPlay", "Play"), choices);
        }

        // ---- stations -----------------------------------------------------------------------------------------

        int StationNumberOf(ProjectStation st) => st.IsOverride ? ModBuilder.StationNumber(st.OverrideRef) : ModWorld.StationIndexOf(Project.Key(st.LocalId));

        string StationTitle(ProjectStation s) => !string.IsNullOrEmpty(s.Name) ? s.Name : s.IsOverride ? RefLabel(RefKind.Station, s.OverrideRef, s.OverrideRef) : s.LocalId;

        void RebuildStations()
        {
            stationList.Clear();
            if (Project == null) return;
            if (currentStation != null && !Project.Stations.Contains(currentStation)) currentStation = null;
            currentStation ??= Project.Stations.FirstOrDefault();
            foreach (var station in Project.Stations)
            {
                var s = station;
                int n = StationNumberOf(s);
                string sub = (s.IsOverride ? string.Format(T("mbChanges", "Changes {0}"), RefLabel(RefKind.Station, s.OverrideRef, s.OverrideRef)) : RefLabel(RefKind.System, s.System, "?"))
                           + (n == Session.StationIndex ? "  ·  " + T("mbShownHere", "this orbit") : "");
                ListRow(stationList, StationTitle(s), sub, s == currentStation, () => PickStation(s), null, null);
            }
            if (Project.Stations.Count == 0)
                Note(stationList, T("mbNoStations", "No stations yet. A new station goes into a system; its orbit shows here."));
        }

        /// <summary>A station picked: its orbit shows (the scene loads when it is another).</summary>
        bool PickStation(ProjectStation s)
        {
            currentStation = s;
            ModBuilder.SpaceStationRef = s.Ref;
            RebuildStations();
            BuildStationPage();
            int n = StationNumberOf(s);
            if (n >= 0 && n != Session.StationIndex) { if (!TrySaveNow()) return false; ModBuilder.ReloadSpace(n); }
            else if (n < 0) Status(T("mbStationNotRead", "The game hasn't read this station yet: fix the messages above."), true);
            return true;
        }

        void NewStation() => PickRef(RefKind.System, T("mbNewStationSystem", "In which system?"), e => AskText(T("mbNewStation", "+ New station"), T("mbName", "Name"), "", name =>
        {
            var st = Project.AddStation(name, e.value, 5, 6);
            st.LooksLike = 70;
            currentStation = st;
            ModBuilder.SpaceStationRef = st.Ref;
            MarkDirty();
            RebuildStations();
            BuildStationPage();
            OrbitAfterReload(st);
        }));

        void ChangeStation(string reference)
        {
            var st = Project.AddStationOverride(reference);
            currentStation = st;
            ModBuilder.SpaceStationRef = st.Ref;
            MarkDirty();
            RebuildStations();
            BuildStationPage();
            OrbitAfterReload(st);
        }

        /// <summary>The game reads the project, then the station's orbit loads (its looks built again).</summary>
        int orbitReloadGeneration;
        protected override void OnReloadStarted() => orbitReloadGeneration++;

        void OrbitAfterReload(ProjectStation st)
        {
            RequestReload(true);
            int queuedAt = orbitReloadGeneration;
            void ShowOrbit()
            {
                if (queuedAt == orbitReloadGeneration) { afterReload.Add(ShowOrbit); return; }
                if (kind != ModBuilder.Kind.Stations || st != currentStation) return;
                int n = StationNumberOf(st);
                if (n < 0) { Status(T("mbStationNotRead", "The game hasn't read this station yet: fix the messages above."), true); return; }
                ModBuilder.ReloadSpace(n);
            }
            afterReload.Add(ShowOrbit);
            Status(T("mbOrbitRebuilding", "Building the orbit again…"), false);
        }

        void AskRemoveStation()
        {
            var s = currentStation;
            if (s == null) return;
            Confirm(T("mbRemoveStation", "Remove"), string.Format(T("mbRemoveText", "Remove \"{0}\" from the project?"), StationTitle(s)), () =>
            {
                Project.Stations.Remove(s);
                if (!string.IsNullOrEmpty(s.Model) && !GameModels.Is(s.Model) && !Project.Stations.Any(o => o.Model == s.Model))
                    Project.DeleteFile(s.Model, false);
                currentStation = null;
                MarkDirty();
                RequestReload(false);
                RebuildStations();
                BuildStationPage();
            });
        }

        void Edited(bool looks)
        {
            MarkDirty();
            if (looks && currentStation != null) OrbitAfterReload(currentStation);
            else RequestReload(true);
            BuildStationPage();
        }

        void BuildStationPage()
        {
            stationPage.Clear();
            var s = currentStation;
            if (s == null) { Note(stationPage, T("mbPickStation", "Add a station on the left to start.")); return; }
            JsonButton(stationPage, s.Json, () => { SaveNow(); RequestReload(false); RebuildStations(); BuildStationPage(); },
                       T("mbJsonStationNote", "Also in stations.json: volumes, materials, hangar / bar, music, planetTexture, mapTexture, mapRing."));
            bool isNew = !s.IsOverride;
            Heading(stationPage, isNew ? T("mbNewStationSub", "New station") : string.Format(T("mbChanges", "Changes {0}"), RefLabel(RefKind.Station, s.OverrideRef, s.OverrideRef)));
            if (isNew) Note(stationPage, string.Format(T("mbStationKey", "Other content names it {0}."), Project.Key(s.LocalId)));
            int shown = StationNumberOf(s);
            if (shown >= 0 && shown != Session.StationIndex) Act(stationPage, T("mbShowOrbit", "Show its orbit"), () => { if (!TrySaveNow()) return; ModBuilder.ReloadSpace(shown); });
            Text(stationPage, T("mbName", "Name"), s.Name, 40, v => { s.Name = v.Trim(); Edited(false); RebuildStations(); });
            Text(stationPage, T("mbStationSubtitle", "What it is (under its name on the star map)"), s.Subtitle, 60, v => { s.Subtitle = v.Trim(); Edited(false); });
            Text(stationPage, T("mbStationLore", "Description (on the star map and in its system's news ticker)"), s.Description, 1000,
                 v => { s.Description = v.Trim(); Edited(false); }, multi: true);
            if (isNew)
            {
                RefField(stationPage, T("mbSystem", "System"), RefKind.System, s.System, v => { if (v != null) { s.System = v; Edited(true); } }, clear: false);
                Int(stationPage, T("mbTechLevel", "Tech level (0-10: what its shop sells)"), s.TechLevel, 0, 10, v => { s.TechLevel = v; Edited(false); });
                var prow = Row(stationPage);
                Add(prow, new Label(string.Format(T("mbPlanetN", "Its planet: the game's planet {0}"), s.Planet)), "mbv-inline-label");
                Act(prow, "−", () => { int p = s.Planet - 1; if (p == 23) p = 22; if (p < 0) p = 26; s.Planet = p; Edited(true); }, "mbv-step");
                Act(prow, "+", () => { int p = s.Planet + 1; if (p == 23) p = 24; if (p > 26) p = 0; s.Planet = p; Edited(true); }, "mbv-step");
            }
            else Int(stationPage, T("mbTechLevel", "Tech level (0-10: what its shop sells)"), s.TechLevel, 0, 10, v => { s.TechLevel = v; Edited(false); });

            // ---- the look ----
            Heading(stationPage, T("mbLook", "Look"));
            bool game = GameModels.Is(s.Model, out string gm);
            bool file = !string.IsNullOrEmpty(s.Model) && !game;
            Note(stationPage, game ? string.Format(T("mbStationGameModel", "The game's {0}."), gm) : file ? s.Model
                            : s.LooksLike != null ? string.Format(T("mbLooksLike", "Like {0} (its model and shape)."), RefLabel(RefKind.Station, s.LooksLike.ToString(), s.LooksLike.ToString()))
                            : T("mbOwnLook", "Its system's race's first station."));
            var mrow = Row(stationPage);
            Act(mrow, T("mbLikeStation", "Like a game station…"), () => PickRef(RefKind.Station, T("mbLikeStation", "Like a game station…"), e =>
            {
                if (!int.TryParse(e.value, out int n)) { Status(T("mbLikeGameOnly", "Only one of the game's stations."), true); return; }
                s.LooksLike = n;
                s.Model = null;
                Edited(true);
            }, e => e.group == ModRefs.GameGroup));
            if (ModImport.Available)
                Act(mrow, T("mbOwnGlb", "Your .glb…"), () => PickGlb(T("mbPickStationModel", "Choose the station's model"), path =>
                {
                    string old = file ? s.Model : null;
                    s.Model = Project.AddModel(path, s.LocalId ?? "station_" + s.OverrideRef);
                    if (old != null && old != s.Model) Project.DeleteFile(old, Project.Stations.Any(o => o != s && o.Model == old));
                    s.ModelSize ??= 40000f;
                    Edited(true);
                }));
            Act(mrow, T("mbGameModel", "Game model…"), () => PickGameStationModel(s));
            if (game || file)
            {
                Act(mrow, T("mbNoOwnModel", "No own model"), () => { s.Model = null; s.ModelSize = null; Edited(true); }, "mbv-step");
                Float(stationPage, T("mbStationSize", "Size (largest extent, units: 20 = 1 m)"), s.ModelSize ?? (game ? 0f : 40000f), 0f, 400000f, v => { s.ModelSize = v <= 0f ? (float?)null : v; Edited(true); });
                if (game) Note(stationPage, T("mbGameModelSize", "0 = the model's own size."));
                var yrow = Row(stationPage);
                Add(yrow, new Label(string.Format(T("mbTurnN", "Turn: {0}°"), Mathf.RoundToInt(s.ModelYaw))), "mbv-inline-label");
                Act(yrow, "−15°", () => { s.ModelYaw -= 15f; Edited(true); }, "mbv-step");
                Act(yrow, "+15°", () => { s.ModelYaw += 15f; Edited(true); }, "mbv-step");
                var crow = Row(stationPage);
                FlagButton(crow, T("mbModelCentre", "Centred on its middle"), s.ModelCentre, v => s.ModelCentre = v, () => Edited(true));
                Note(stationPage, T("mbStationFront", "A launch leaves along the model's front, toward the orbit's planet."));
            }
            Segments(stationPage, T("mbCollision", "What ships bump into"), new[] { T("mbBox", "Its box"), T("mbSphere", "A sphere"), T("mbNoCollision", "Nothing") },
                     s.Collision == "sphere" ? 1 : s.Collision == "none" ? 2 : 0, n => { s.Collision = n == 1 ? "sphere" : n == 2 ? "none" : "box"; Edited(true); });

            // ---- docked ----
            Heading(stationPage, T("mbDocked", "Docked there"));
            int ir = Array.IndexOf(InteriorRaces, (s.Interior ?? "").ToLowerInvariant());
            if (int.TryParse(s.Interior, out int irn)) ir = irn;
            Segments(stationPage, T("mbInteriorRace", "Hangar and bar of"), new[] { T("mbSystemRace", "its system's race") }.Concat(ModRefs.RaceNames.Select(r => T("race" + r, r))).ToArray(),
                     ir + 1, n => { s.Interior = n == 0 ? null : InteriorRaces[n - 1]; Edited(false); });
            RefField(stationPage, T("mbOwnHangar", "Its own hangar"), RefKind.Interior, s.Hangar, v => { s.Hangar = v; Edited(false); }, T("mbRaceRoom", "the race's"),
                     filter: e => e.sub == "hangar");
            RefField(stationPage, T("mbOwnBar", "Its own Space Lounge"), RefKind.Interior, s.Bar, v => { s.Bar = v; Edited(false); }, T("mbRaceRoom", "the race's"),
                     filter: e => e.sub == "bar");
            Note(stationPage, T("mbRoomsNote", "Rooms are made in the Hangars & bars kind."));
            RefField(stationPage, T("mbStationMusic", "Docked music"), RefKind.Music, s.Music, v => { s.Music = v; Edited(false); }, T("mbSystemsMusic", "its system's"),
                     filter: e => e.group != ModRefs.GameGroup);
            RefField(stationPage, T("mbOrbitMusic", "Music in its orbit"), RefKind.Music, s.SpaceMusic, v => { s.SpaceMusic = v; Edited(false); }, T("mbSystemsMusic", "its system's"),
                     filter: e => e.group != ModRefs.GameGroup);

            Heading(stationPage, T("mbPlanetImage", "Its planet"));
            var irow = Row(stationPage);
            Add(irow, new Label($"{T("mbImage", "Image")}: {(s.PlanetTexture != null ? System.IO.Path.GetFileName(s.PlanetTexture) : T("mbGamePlanet", "the game's planet"))}"), "mbv-inline-label");
            Act(irow, T("mbChoose", "Choose…"), () => PickImage(T("mbPickPlanet", "Choose the planet (a round planet on transparency)"), path =>
            {
                string old = s.PlanetTexture;
                s.PlanetTexture = Project.AddFile(path, "textures", (s.LocalId ?? "station") + "_planet", ".png");
                Project.DeleteFile(old, false);
                Edited(true);
            }), "mbv-step");
            if (s.PlanetTexture != null) Act(irow, "×", () => { Project.DeleteFile(s.PlanetTexture, false); s.PlanetTexture = null; Edited(true); }, "mbv-step");

            var maprow = Row(stationPage);
            Add(maprow, new Label($"{T("mbMapImage", "On the star map")}: {(s.MapTexture != null ? System.IO.Path.GetFileName(s.MapTexture) : s.PlanetTexture != null ? T("mbMapDisc", "the planet image, as a disc") : T("mbGamePlanet", "the game's planet"))}"), "mbv-inline-label");
            Act(maprow, T("mbChoose", "Choose…"), () => PickImage(T("mbPickMapPlanet", "Choose the map's planet (a 2:1 map of its surface, wrapped round the sphere)"), path =>
            {
                string old = s.MapTexture;
                s.MapTexture = Project.AddFile(path, "textures", (s.LocalId ?? "station") + "_map", ".png");
                Project.DeleteFile(old, false);
                Edited(true);
            }), "mbv-step");
            if (s.MapTexture != null) Act(maprow, "×", () => { Project.DeleteFile(s.MapTexture, false); s.MapTexture = null; Edited(true); }, "mbv-step");
            FlagButton(Row(stationPage), T("mbMapRing", "A ring round it on the star map"), s.MapRing, v => s.MapRing = v, () => Edited(true));
            BuildMapPlace(s);
            BuildOrbitLayout(s);

            Act(stationPage, T("mbPlayStation", "Play: dock here"), () =>
            {
                int n = StationNumberOf(s);
                if (n < 0) { Status(T("mbStationNotRead", "The game hasn't read this station yet: fix the messages above."), true); return; }
                if (!TrySaveNow()) return;
                ModBuilder.Reload();
                Session.StationIndex = n;
                ModBuilderPlay.Start();
            }, "mbv-play");
        }

        // ---- the orbit's layout (stations.json "orbit", "mapPlace") ----

        /// <summary>A JSON object field of the station, made on first change and dropped when emptied.</summary>
        JObject Obj(ProjectStation s, string key) => s.Get(key) as JObject ?? new JObject();
        void Put(ProjectStation s, string key, JObject o) => s.Set(key, o.HasValues ? o : null);

        /// <summary>[x, y, z] fields of 'o[key]' (game units).</summary>
        void XyzRow(VisualElement parent, string label, JObject o, string key, Action save)
        {
            if (!(o[key] is JArray a) || a.Count < 3) return;
            Add(parent, new Label(label), "mbv-inline-label");
            var row = Row(parent, "mbv-xyz");
            for (int k = 0; k < 3; k++)
            {
                int c = k;
                Float(row, "XYZ".Substring(c, 1), (float)a[c], -1000000f, 1000000f, v => { a[c] = Math.Round(v); save(); });
            }
        }

        void BuildMapPlace(ProjectStation s)
        {
            var place = s.Get("mapPlace") as JObject;
            FlagButton(Row(stationPage), T("mbMapPlace", "Its own place on the star map"), place != null,
                       on => s.Set("mapPlace", on ? new JObject { ["angle"] = 0, ["distance"] = 20000 } : null), () => Edited(true));
            if (place == null) return;
            Float(stationPage, T("mbMapAngle", "Angle round the sun (degrees)"), place["angle"]?.Value<float>() ?? 0f, 0f, 360f, v => { place["angle"] = Math.Round(v, 1); Edited(true); });
            Float(stationPage, T("mbMapDistance", "Distance from the sun (the game's planets: 8000 to 45000)"), place["distance"]?.Value<float>() ?? 20000f, 3000f, 120000f, v => { place["distance"] = Math.Round(v); Edited(true); });
        }

        void BuildOrbitLayout(ProjectStation s)
        {
            Heading(stationPage, T("mbOrbitLayout", "Its orbit"));
            Note(stationPage, T("mbOrbitLayoutNote", "The station is the orbit's centre. Places are game units from it (20 = 1 m): z ahead of a ship launching from it, y up, x across (+x to its left). Show its orbit to see the result."));
            var o = Obj(s, "orbit");
            void Save(bool rebuild = false) { Put(s, "orbit", o); Edited(true); if (rebuild) BuildStationPage(); }

            // The station itself.
            var st = o["station"];
            int stMode = st == null ? 0 : st.Type == JTokenType.Boolean ? ((bool)st ? 1 : 3) : 2;
            Segments(stationPage, T("mbOrbitStation", "In its orbit"), new[] { T("mbGameDefault", "As the game has it"), T("mbOrbitDock", "A station to dock at"),
                     T("mbOrbitNoDock", "Its model, no docking"), T("mbOrbitEmpty", "No station (an empty orbit)") }, stMode, n =>
            {
                if (n == 0) o.Remove("station"); else if (n == 1) o["station"] = true; else if (n == 2) o["station"] = "nodock"; else o["station"] = false;
                Save(true);
            });

            // The visible jumpgate.
            var jg = o["jumpgate"];
            int jgMode = jg == null ? 0 : (bool)jg ? 1 : 2;
            Segments(stationPage, T("mbOrbitGate", "Jumpgate"), new[] { T("mbOrbitGateSystem", "In the system's gate orbit"), T("mbOrbitGateHere", "Here"), T("mbOrbitGateNone", "None here") }, jgMode, n =>
            {
                if (n == 0) o.Remove("jumpgate"); else o["jumpgate"] = n == 1;
                Save(true);
            });
            FlagButton(Row(stationPage), T("mbOrbitGateAt", "The jumpgate at a place of my own"), o["jumpgatePosition"] != null,
                       on => { if (on) o["jumpgatePosition"] = new JArray(0, 0, 90000); else o.Remove("jumpgatePosition"); Put(s, "orbit", o); }, () => { Edited(true); BuildStationPage(); });
            XyzRow(stationPage, T("mbOrbitGatePos", "Jumpgate at"), o, "jumpgatePosition", () => Save());
            Note(stationPage, T("mbOrbitGateNote", "Ships arriving through the routes still come to the system's gate orbit (Systems: the jumpgate's orbit)."));
            Note(stationPage, T("mbOrbitDragNote", "In its orbit (Show its orbit) the jumpgate (cyan), the arrivals (amber) and the docking pads (red) are balls: drag one, or its arrows (Ctrl: 100-unit steps)."));

            // Arrivals.
            FlagButton(Row(stationPage), T("mbOrbitArrivalOwn", "Arrivals come in at a place of my own"), o["arrival"] != null,
                       on => { if (on) o["arrival"] = new JArray(0, 0, 100000); else o.Remove("arrival"); Put(s, "orbit", o); }, () => { Edited(true); BuildStationPage(); });
            XyzRow(stationPage, T("mbOrbitArrival", "Arrivals at (they face the station)"), o, "arrival", () => Save());

            // Held by pirates (remake, Data.PirateHold): as the system says, or this station's own answer.
            var heldToken = o["pirateHeld"];
            int heldMode = heldToken == null || heldToken.Type != JTokenType.Boolean ? 0 : (bool)heldToken ? 1 : 2;
            Segments(stationPage, T("mbOrbitPirateHeld", "Held by pirates"), new[] { T("mbOrbitHeldSystem", "As its system says"), T("mbOrbitHeldYes", "Yes"), T("mbOrbitHeldNo", "No") }, heldMode, n =>
            {
                if (n == 0) o.Remove("pirateHeld"); else o["pirateHeld"] = n == 1;
                Save(true);
            });

            // Docking pads outside (remake, a modder's suggestion: dockable arms like the Luur mission's; SpaceLevel.SpawnStationPads).
            Add(stationPage, new Label(T("mbOrbitPads", "Docking pads outside the station")), "mbv-inline-label");
            Note(stationPage, T("mbOrbitPadsNote", "Docked at from space like the Luur mission's arms (the nearest free pad). A mission's \"When something happens\": the player docks at a station's pad outside. With \"Its model, no docking\" above they are the only way to dock."));
            if (o["pads"] is JArray pads)
                for (int i = 0; i < pads.Count; i++)
                {
                    if (!(pads[i] is JObject pad)) continue;
                    var prow = Row(stationPage);
                    Add(prow, new Label(string.Format(T("mbOrbitPadN", "Pad {0}"), i + 1)), "mbv-inline-label");
                    Act(prow, "×", () => { pads.Remove(pad); if (pads.Count == 0) o.Remove("pads"); Save(true); }, "mbv-step");
                    XyzRow(stationPage, T("mbOrbitPadAt", "Where the ship rests"), pad, "position", () => Save());
                    FlagButton(Row(stationPage), T("mbOrbitPadApproachOwn", "Its own approach point (else 2000 units above the pad)"), pad["approach"] != null, on =>
                    {
                        if (on && pad["position"] is JArray at && at.Count >= 3) pad["approach"] = new JArray((double)at[0], (double)at[1] + 2000, (double)at[2]);
                        else pad.Remove("approach");
                        Put(s, "orbit", o);
                    }, () => { Edited(true); BuildStationPage(); });
                    XyzRow(stationPage, T("mbOrbitPadApproach", "Approach point"), pad, "approach", () => Save());
                    FlagButton(Row(stationPage), T("mbOrbitPadFacingOwn", "Its own facing (else along z)"), pad["facing"] != null,
                               on => { if (on) pad["facing"] = new JArray(0, 0, 1); else pad.Remove("facing"); Put(s, "orbit", o); }, () => { Edited(true); BuildStationPage(); });
                    XyzRow(stationPage, T("mbOrbitPadFacing", "The ship's nose points along"), pad, "facing", () => Save());
                }
            Act(stationPage, T("mbOrbitAddPad", "+ Docking pad"), () =>
            {
                var list = o["pads"] as JArray ?? new JArray();
                list.Add(new JObject { ["position"] = new JArray(0, 4000, 0) });
                o["pads"] = list;
                Save(true);
            }, "mbv-add");

            // Large-ship external docking: independent of NPC pads. Each point is a manually authored station-side
            // attachment transform; the ship must also have a slotType 8 docking hardpoint.
            Add(stationPage, new Label(T("mbOrbitExternalDocks", "External docking points (large ships)")), "mbv-inline-label");
            Note(stationPage, T("mbOrbitExternalDocksNote", "These are station attachment transforms for cruisers and other large ships. They are not NPC docking pads. Position and rotation are relative to the station; a compatible ship docking hardpoint must be authored separately."));
            if (o["externalDocks"] is JArray externalDocks)
                for (int i = 0; i < externalDocks.Count; i++)
                {
                    if (!(externalDocks[i] is JObject dock)) continue;
                    var drow = Row(stationPage);
                    Add(drow, new Label(string.Format(T("mbOrbitExternalDockN", "External dock {0}"), i + 1)), "mbv-inline-label");
                    Act(drow, "×", () => { externalDocks.Remove(dock); if (externalDocks.Count == 0) o.Remove("externalDocks"); Save(true); }, "mbv-step");
                    XyzRow(stationPage, T("mbOrbitExternalDockAt", "Attachment position (game units)"), dock, "position", () => Save());
                    var rot = dock["rotation"] as JArray;
                    if (rot == null || rot.Count != 3 || rot.Any(v => v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                    {
                        float Angle(int axis) => rot != null && axis < rot.Count && (rot[axis].Type == JTokenType.Integer || rot[axis].Type == JTokenType.Float)
                            ? (float)rot[axis] : 0f;
                        rot = new JArray(Angle(0), Angle(1), Angle(2));
                        dock["rotation"] = rot;
                    }
                    Float(stationPage, T("mbDockingRotX", "Rotation X (degrees)"), rot[0].Value<float>(), -360f, 360f, v => { rot[0] = Math.Round(v, 2); Save(); });
                    Float(stationPage, T("mbDockingRotY", "Rotation Y (degrees)"), rot[1].Value<float>(), -360f, 360f, v => { rot[1] = Math.Round(v, 2); Save(); });
                    Float(stationPage, T("mbDockingRotZ", "Rotation Z (degrees)"), rot[2].Value<float>(), -360f, 360f, v => { rot[2] = Math.Round(v, 2); Save(); });
                }
            Act(stationPage, T("mbOrbitAddExternalDock", "+ External docking point"), () =>
            {
                var list = o["externalDocks"] as JArray ?? new JArray();
                list.Add(new JObject { ["position"] = new JArray(0, 5000, 0), ["rotation"] = new JArray(0, 0, 0) });
                o["externalDocks"] = list;
                Save(true);
            }, "mbv-add");

            // The asteroid field.
            var ast = o["asteroids"];
            int astMode = ast == null ? 0 : ast.Type == JTokenType.Boolean ? ((bool)ast ? 0 : 1) : 2;
            Segments(stationPage, T("mbOrbitAsteroids", "Asteroids"), new[] { T("mbGameDefault", "As the game has it"), T("mbOrbitNoAsteroids", "None"), T("mbOrbitOwnField", "A field of my own") }, astMode, n =>
            {
                if (n == 0) o.Remove("asteroids");
                else if (n == 1) o["asteroids"] = false;
                else o["asteroids"] = new JObject { ["count"] = 60, ["centre"] = new JArray(0, 0, 60000), ["spread"] = 100000 };
                Save(true);
            });
            if (o["asteroids"] is JObject field)
            {
                Int(stationPage, T("mbOrbitCount", "How many"), field["count"]?.Value<int>() ?? 60, 1, 300, v => { field["count"] = v; Save(); });
                if (field["centre"] == null) field["centre"] = new JArray(0, 0, 60000);
                XyzRow(stationPage, T("mbOrbitFieldCentre", "Its centre"), field, "centre", () => Save());
                Float(stationPage, T("mbOrbitSpread", "Its size (game units across; the game's 100000)"), field["spread"]?.Value<float>() ?? 100000f, 5000f, 500000f, v => { field["spread"] = Math.Round(v); Save(); });
                string[] types = { "rock", "void", "ice", "magma" };
                int ti = Math.Max(0, Array.IndexOf(types, (string)field["type"] ?? "rock"));
                Segments(stationPage, T("mbOrbitRocks", "Rocks"), new[] { T("mbRockRock", "Rock"), T("mbRockVoid", "Void crystal"), T("mbRockIce", "Ice"), T("mbRockMagma", "Magma") }, ti, n =>
                {
                    if (n == 0) field.Remove("type"); else field["type"] = types[n];
                    Save();
                });
                var ores = field["ores"] as JArray;
                Add(stationPage, new Label(T("mbOrbitOres", "Ores (none: the system's, as the game picks them)")), "mbv-inline-label");
                if (ores != null)
                    foreach (var e in ores.ToList())
                    {
                        string item = e is JObject eo ? eo["item"]?.ToString() : e.ToString();
                        var row = Row(stationPage);
                        Add(row, new Label(RefLabel(RefKind.Item, item, item)), "mbv-inline-label");
                        Act(row, "×", () => { ores.Remove(e); if (ores.Count == 0) field.Remove("ores"); Save(true); }, "mbv-step");
                    }
                Act(stationPage, T("mbOrbitAddOre", "+ Ore"), () => PickRef(RefKind.Item, T("mbOrbitAddOre", "+ Ore"), e =>
                {
                    var list = field["ores"] as JArray ?? new JArray();
                    list.Add(ProjectEntry.RefToken(e.value));
                    field["ores"] = list;
                    Save(true);
                }), "mbv-add");
            }

            // Fog.
            var fog = o["fog"];
            int fogMode = fog == null ? 0 : fog.Type == JTokenType.Boolean ? ((bool)fog ? 2 : 1) : 2;
            Segments(stationPage, T("mbOrbitFog", "Fog"), new[] { T("mbGameDefault", "As the game has it"), T("mbOrbitNoFog", "None"), T("mbOrbitOwnFog", "My own") }, fogMode, n =>
            {
                if (n == 0) o.Remove("fog"); else if (n == 1) o["fog"] = false; else o["fog"] = new JObject { ["color"] = new JArray(0.45, 0.45, 0.5), ["end"] = 100000 };
                Save(true);
            });
            if (o["fog"] is JObject f)
            {
                if (!(f["color"] is JArray fc) || fc.Count < 3) f["color"] = fc = new JArray(0.45, 0.45, 0.5);
                var crow = Row(stationPage, "mbv-xyz");
                for (int k = 0; k < 3; k++)
                {
                    int c = k;
                    Float(crow, "RGB".Substring(c, 1), (float)fc[c], 0f, 1f, v => { fc[c] = Math.Round(v, 2); Save(); });
                }
                Float(stationPage, T("mbOrbitFogEnd", "Thick at (game units; the game's 50000-150000)"), f["end"]?.Value<float>() ?? 100000f, 5000f, 1000000f, v => { f["end"] = Math.Round(v); Save(); });
            }

            // The sun and the orbit's planet.
            var sun = o["sun"] as JArray;
            FlagButton(Row(stationPage), T("mbOrbitSunOwn", "The sun in a direction of my own"), sun != null,
                       on => { if (on) o["sun"] = new JArray(90, 15); else o.Remove("sun"); Put(s, "orbit", o); }, () => { Edited(true); BuildStationPage(); });
            if (sun != null && sun.Count >= 2)
            {
                Float(stationPage, T("mbOrbitYaw", "Round (degrees: 0 behind a launching ship, 90 to its right, 180 ahead)"), (float)sun[0], -360f, 360f, v => { sun[0] = Math.Round(v, 1); Save(); });
                Float(stationPage, T("mbOrbitPitch", "Up (degrees, -89 to 89)"), (float)sun[1], -89f, 89f, v => { sun[1] = Math.Round(v, 1); Save(); });
            }
            var planet = o["planet"] as JObject;
            FlagButton(Row(stationPage), T("mbOrbitPlanetOwn", "Its planet in a direction and size of my own"), planet != null,
                       on => { if (on) o["planet"] = new JObject { ["size"] = 1, ["yaw"] = 0, ["pitch"] = 0 }; else o.Remove("planet"); Put(s, "orbit", o); }, () => { Edited(true); BuildStationPage(); });
            if (planet != null)
            {
                Float(stationPage, T("mbOrbitPlanetSize", "Size (x the game's)"), planet["size"]?.Value<float>() ?? 1f, 0.05f, 5f, v => { planet["size"] = Math.Round(v, 2); Save(); });
                Float(stationPage, T("mbOrbitYaw", "Round (degrees: 0 behind a launching ship, 90 to its right, 180 ahead)"), planet["yaw"]?.Value<float>() ?? 0f, -360f, 360f, v => { planet["yaw"] = Math.Round(v, 1); Save(); });
                Float(stationPage, T("mbOrbitPitch", "Up (degrees, -89 to 89)"), planet["pitch"]?.Value<float>() ?? 0f, -89f, 89f, v => { planet["pitch"] = Math.Round(v, 1); Save(); });
            }
        }

        void PickGameStationModel(ProjectStation s)
        {
            var db = Database.Shared;
            var names = db.Assemblies.Where(a => a.pack != ModContent.Pack && a.name != null && a.name.StartsWith("station_")).Select(a => a.name).Distinct().OrderBy(n => n).ToList();
            var choices = names.Select(n => (n, (Texture2D)null, (Action)(() => { s.Model = GameModels.Ref(n); s.ModelSize = null; Edited(true); }))).ToList();
            ShowPicker(T("mbGameStationModel", "One of the game's station models"), choices, true);
        }
    }
}
