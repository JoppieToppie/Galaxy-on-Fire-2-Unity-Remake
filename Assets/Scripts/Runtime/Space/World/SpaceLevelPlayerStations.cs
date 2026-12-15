using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class SpaceLevel
    {
        NpcShip constructionPort;
        Material constructionPortMaterial;

        void RemoveConstructionPort()
        {
            if (constructionPort != null)
            {
                if (Docking != null && Docking.Target == constructionPort)
                {
                    Docking.Abort();
                    // The full station can be much larger than the temporary cube. Release outside its hull.
                    if (Player != null && Layout != null && GameHooks.StationSceneryPresent?.Invoke(Layout.stationIndex) == true)
                    {
                        var completed = OrbitLayout.Build(db, Layout.stationIndex);
                        if (completed != null)
                        {
                            var centre = SpaceHooks.StationPosition(Layout.stationIndex);
                            var delta = Player.transform.position - centre;
                            float safeRadius = completed.stationReach * OrbitLayout.MetersPerUnit * completed.StationScale + 250f;
                            if (delta.sqrMagnitude < safeRadius * safeRadius)
                                Player.transform.position = centre + (delta.sqrMagnitude > 0.01f ? delta.normalized : Vector3.forward) * safeRadius;
                            Player.ExternalSpeedMetersPerSecond = 0f;
                        }
                    }
                }
                Traffic?.Ships.Remove(constructionPort);
                Navigation?.RemoveDockingTarget(constructionPort);
                constructionPort.gameObject.SetActive(false);
                Destroy(constructionPort.gameObject);
                constructionPort = null;
            }
            if (constructionPortMaterial != null) Destroy(constructionPortMaterial);
            constructionPortMaterial = null;
        }

        void UpdateConstructionPort(int orbit)
        {
            if (GameHooks.StationConstructionPlaceholder?.Invoke(orbit) != true)
            {
                RemoveConstructionPort();
                return;
            }
            if (Traffic == null || Docking == null) return;
            if (constructionPort != null)
            {
                constructionPort.transform.position = SpaceHooks.StationPosition(orbit);
                return;
            }
            var anchor = db.Stations.Find(entry => entry != null && entry.index == orbit);
            string siteName = (GameHooks.PlayerStationName?.Invoke(orbit) ?? anchor?.name ?? "Station") + " construction site";
            constructionPort = Traffic.SpawnShip(new SpawnSpec
            {
                group = NpcGroup.Special, race = Layout.raceId, ship = 15,
                fixedObject = "station_pads", stationPort = true, stationary = true,
                alwaysFriend = true, noLoot = true, hitpoints = 9999999, hitRadius = 1f,
                collisionId = -1, dockingType = ObjectDocking.ConstructionSite,
                position = Vector3.zero, rotation = new Vector3(0f, Mathf.PI, 0f),
                name = siteName
            });
            if (constructionPort == null) return;
            constructionPort.LocalOnly = true;
            constructionPort.ShipMarker = false;
            constructionPort.Target.untargetable = true;
            constructionPort.DockingName = siteName;
            constructionPort.transform.position = SpaceHooks.StationPosition(orbit);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Temporary construction dock";
            cube.transform.SetParent(constructionPort.transform, false);
            cube.transform.localScale = Vector3.one * (ObjectDocking.ConstructionCubeHalf * 2f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                constructionPortMaterial = new Material(shader);
                var tint = new Color(0.2f, 0.75f, 1f, 0.35f);
                constructionPortMaterial.color = tint;
                if (constructionPortMaterial.HasProperty("_BaseColor")) constructionPortMaterial.SetColor("_BaseColor", tint);
                if (constructionPortMaterial.HasProperty("_Surface")) constructionPortMaterial.SetFloat("_Surface", 1f);
                if (constructionPortMaterial.HasProperty("_SrcBlend")) constructionPortMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (constructionPortMaterial.HasProperty("_DstBlend")) constructionPortMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (constructionPortMaterial.HasProperty("_ZWrite")) constructionPortMaterial.SetFloat("_ZWrite", 0f);
                constructionPortMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                constructionPortMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                cube.GetComponent<Renderer>().sharedMaterial = constructionPortMaterial;
            }
            // The docking animation owns contact; avoid blocking it with a solid physics collider.
            cube.GetComponent<Collider>().isTrigger = true;
        }

        bool playerStationDockPointsSpawned;
        int visiblePlayerStationState = -1;
        string visiblePlayerStationName;
        int visiblePlayerStationModel = -1;
        Crate stationSalvageCrate;
        IReadOnlyList<(int item, int amount)> renderedStationSalvage;
        Crate jumpgateSalvageCrate;
        IReadOnlyList<(int item, int amount)> renderedJumpgateSalvage;

        void AttachStationHull()
        {
            int orbit = Layout.stationIndex;
            bool combatStation = GameHooks.IsPlayerStation?.Invoke(orbit) == true;
            var hull = HullCollision.Attach(Station, null, Station.GetComponent<Obstacle>(), forceExact: combatStation);
            if (hull != null && combatStation) hull.playerStationOrbit = orbit;
        }

        void SpawnPlayerStationDockPoints(int orbit)
        {
            SpawnStationPads(orbit);
            SpawnExternalDockPoints(orbit);
            playerStationDockPointsSpawned = true;
        }

        void UpdateWreckSalvage(int orbit)
        {
            UpdateSalvageCrate(orbit, false, SpaceHooks.PlayerWreckSalvage?.Invoke(orbit, false),
                ref stationSalvageCrate, ref renderedStationSalvage);
            UpdateSalvageCrate(orbit, true, SpaceHooks.PlayerWreckSalvage?.Invoke(orbit, true),
                ref jumpgateSalvageCrate, ref renderedJumpgateSalvage);
        }

        void UpdateSalvageCrate(int orbit, bool jumpgate, IReadOnlyList<(int item, int amount)> manifest,
            ref Crate crate, ref IReadOnlyList<(int item, int amount)> rendered)
        {
            if (ReferenceEquals(manifest, rendered) &&
                (crate != null || manifest == null)) return;
            if (manifest == null || manifest.Count == 0)
            {
                if (crate != null) Destroy(crate.gameObject);
                crate = null;
                rendered = manifest;
                return;
            }

            bool same = crate != null && crate.loot.Count == manifest.Count;
            if (same)
            {
                for (int i = 0; i < manifest.Count; i++)
                {
                    var part = manifest[i];
                    var item = crate.loot[i];
                    if (item.item == part.item && item.amount == part.amount) continue;
                    same = false;
                    break;
                }
            }
            rendered = manifest;
            if (same) return;

            var loot = new List<ItemStack>();
            foreach (var material in manifest)
                if (material.amount > 0) loot.Add(new ItemStack(material.item, material.amount));
            if (loot.Count == 0) return;
            if (crate == null)
            {
                var anchor = SpaceHooks.PlayerWreckSalvagePosition?.Invoke(orbit, jumpgate) ?? Vector3.zero;
                crate = Crate.Spawn(anchor, loot, Layout.raceId, Crate.LookContainer);
                crate.keep = true;
                crate.remote = true;
                crate.CollectStationSalvage = room => SpaceHooks.CollectPlayerWreckSalvage?.Invoke(orbit, jumpgate, room);
            }
            else
            {
                crate.loot.Clear();
                crate.loot.AddRange(loot);
            }
        }

        readonly Dictionary<int, GameObject> orbitalStructureModels = new Dictionary<int, GameObject>();
        readonly Dictionary<int, (string assembly, Vector3 position, float scale, float radius, Quaternion rotation)> orbitalModelDescriptors = new Dictionary<int, (string, Vector3, float, float, Quaternion)>();
        string renderedOrbitalSnapshot;
        float retryOrbitalModelsAt;
        bool orbitalModelsInitialized;

        void UpdateOrbitalStructures(int orbit)
        {
            string snapshot = SpaceHooks.PlayerInfrastructureSnapshot?.Invoke();
            if (orbitalModelsInitialized && ReferenceEquals(renderedOrbitalSnapshot, snapshot) &&
                (retryOrbitalModelsAt == 0f || Time.unscaledTime < retryOrbitalModelsAt)) return;
            retryOrbitalModelsAt = 0f;
            orbitalModelsInitialized = true;
            var structures = SpaceHooks.PlayerOrbitalModels?.Invoke(db, orbit);
            var activeIds = new HashSet<int>();
            if (structures != null)
                foreach (var structure in structures)
                {
                    var descriptor = (structure.assembly, structure.position, structure.scale, structure.radius, SpaceHooks.PlayerPlacedModelRotation?.Invoke(orbit, structure.id) ?? Quaternion.identity);
                    if (orbitalStructureModels.TryGetValue(structure.id, out var existing) &&
                        (!orbitalModelDescriptors.TryGetValue(structure.id, out var old) || !old.Equals(descriptor)))
                    {
                        if (existing != null) { existing.SetActive(false); Destroy(existing); }
                        orbitalStructureModels.Remove(structure.id);
                        orbitalModelDescriptors.Remove(structure.id);
                    }
                    activeIds.Add(structure.id);
                }
            renderedOrbitalSnapshot = snapshot;
            var removed = new List<int>();
            foreach (var pair in orbitalStructureModels)
                if (!activeIds.Contains(pair.Key))
                {
                    if (pair.Value != null)
                    {
                        if (pair.Key > 0 || SpaceHooks.PlayerModuleDestroyed?.Invoke(orbit, pair.Key) == true) Explosion.Spawn(pair.Value.transform.position, 3f);
                        pair.Value.SetActive(false);
                        Destroy(pair.Value);
                    }
                    removed.Add(pair.Key);
                }
            foreach (int id in removed) { orbitalStructureModels.Remove(id); orbitalModelDescriptors.Remove(id); }
            if (structures == null) return;
            foreach (var structure in structures)
            {
                if (orbitalStructureModels.ContainsKey(structure.id)) continue;
                if (structure.assembly == null)
                {
                    retryOrbitalModelsAt = Time.unscaledTime + 2f;
                    continue;
                }
                var model = OrbitBuilder.Spawn(db, structure.assembly, Vector3.zero, Quaternion.identity, structure.name, transform);
                if (model == null)
                {
                    retryOrbitalModelsAt = Time.unscaledTime + 2f;
                    continue;
                }
                var rotation = SpaceHooks.PlayerPlacedModelRotation?.Invoke(orbit, structure.id) ?? Quaternion.identity;
                model.transform.SetPositionAndRotation(structure.position, rotation);
                model.transform.localScale *= structure.scale;
                var obstacle = model.AddComponent<Obstacle>();
                obstacle.landmark = obstacle.cubeIsContact = true;
                obstacle.cubeHalf = structure.radius;
                obstacle.volumes.Add(CollisionVolume.Sphere(Vector3.zero, structure.radius));
                var hull = HullCollision.Attach(model, null, obstacle, forceExact: true);
                if (hull != null) hull.orbitalStructureId = structure.id;
                orbitalStructureModels.Add(structure.id, model);
                orbitalModelDescriptors[structure.id] = (structure.assembly, structure.position, structure.scale, structure.radius, rotation);
            }
        }

        void UpdatePlayerStationLifecycle()
        {
            if (Layout == null || Navigation == null) return;
            int orbit = Layout.stationIndex;
            UpdateConstructionPort(orbit);
            UpdateOrbitalStructures(orbit);
            UpdatePlannedDockPoints(orbit);
            UpdateWreckSalvage(orbit);
            string ownerName = GameHooks.PlayerStationName?.Invoke(orbit);
            if (ownerName == null && GameHooks.IsPlayerStation?.Invoke(orbit) != true) return;
            if (ownerName != visiblePlayerStationName)
            {
                visiblePlayerStationName = ownerName;
                if (ownerName != null) Navigation.RefreshPlayerStationName(orbit, ownerName);
            }
            bool modelPresent = GameHooks.StationSceneryPresent?.Invoke(orbit) == true;
            bool operational = modelPresent && GameHooks.StationClosedByCombat?.Invoke(orbit) != true;
            int state = operational ? 2 : modelPresent ? 1 : 0;
            bool moved = modelPresent && Station != null &&
                Station.transform.position != SpaceHooks.StationPosition(orbit);
            int model = GameHooks.PlayerStationModel?.Invoke(orbit) ?? -1;
            bool modelChanged = visiblePlayerStationState >= 0 && visiblePlayerStationModel != model;
            if (modelChanged && DockedInOrbit && visiblePlayerStationState == state && !moved) return;
            if (visiblePlayerStationState == state && !moved && !modelChanged) return;
            visiblePlayerStationState = state;
            visiblePlayerStationModel = model;
            Layout.stationObject = modelPresent;
            Layout.hasStation = operational;
            if (!operational || moved || modelChanged)
            {
                RemoveStationPads();
                Traffic?.SetStation(null);
            }

            if ((!modelPresent || moved || modelChanged) && Station != null)
            {
                if (Es2 != null && Es2 != ActiveEs2)
                {
                    Destroy(Es2);
                    Es2 = null;
                }
                Station.SetActive(false);
                Destroy(Station);
                Station = null;
                playerStationDockPointsSpawned = false;
            }
            if (modelPresent && Station == null)
            {
                var refreshed = OrbitLayout.Build(db, orbit);
                if (refreshed == null) return;
                Layout.stationReach = refreshed.stationReach;
                Layout.stationScale = refreshed.stationScale;
                Station = OrbitBuilder.SpawnStation(db, Layout);
                if (Station != null)
                {
                    OrbitBuilder.AddObstacles(Layout, Station, null);
                    AttachStationHull();
                }
            }

            if (operational && Station != null)
            {
                if (Es2 == null) Es2 = Es2Dock.Attach(Station, orbit, Player, chase);
                if (!playerStationDockPointsSpawned) SpawnPlayerStationDockPoints(orbit);
                else if (stationPadPort == null) SpawnStationPads(orbit);
            }
            var station = db.Stations.Find(value => value != null && value.index == orbit);
            Traffic?.SetStation(operational && Station != null ? Station.transform : null);
            Navigation.StationObject = Station;
            Navigation.RefreshPlayerStation(orbit, operational, ownerName ?? GameNames.Station(station));
        }
    }
}
