// NetPlayerModel.cs
// NetPlayer: A remote player's ship: its model, turret and weapon models, exhaust, cloak, engine loop and EMP lightning (part of the partial NetPlayer; its fields are in NetPlayer.cs).

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetPlayer
    {
        // ---- Remote ship: turret and weapon models ---------------------------------------------------------------
        /// <summary>The mounted turret on the model (CutScene::checkForTurret's static turret: the shots are mirrored), and a
        /// kit ship's weapon models (ModHardpoints; the shots come mirrored from the owner's muzzles).</summary>
        void BuildTurret()
        {
            if (turretModel != null) Destroy(turretModel);
            if (weaponModels != null) Destroy(weaponModels);
            turretModel = weaponModels = null;
            if (model == null) return;
            // On the mounts of the build their model shows (a kit ship: theirs; else the ship's own).
            var kitBuild = ShownBuild;
            if (turretItem.Value.Length > 0) turretModel = PlayerTurret.BuildStatic(NetGame.Db, ship.Value, TurretStacks(turretItem.Value), model.transform, kitBuild);
            weaponModels = Modding.ModHardpoints.AttachWeapons(NetGame.Db, ship.Value, WeaponStacks(NetGame.Db, Weapons), model.transform, kitBuild);
        }
        // ---- Remote ship: model and look -------------------------------------------------------------------------
        void OnModShipModels()
        {
            if (this != null && !IsOwner && IsSpawned) BuildModel(ship.Value);
        }
        void BuildModel(int index)
        {
            if (model != null) Destroy(model);
            model = null;
            if (index < 0 || NetGame.Dedicated) return;   // a dedicated server shows nobody
            // A customizable ship in this player's build (its parts loading meanwhile show the default build; ModShips.ModelsChanged
            // builds it again), any other ship its own model.
            var kitBuild = Modding.ModShipKits.RemoteBuild(index, BuildText);
            var prefab = AssembledObject.LoadPrefab(kitBuild != null ? Modding.ModShipKits.VariantAssembly(index, kitBuild) : Database.Shared.ShipAssembly(index));
            if (prefab == null)
            {
                if (obstacle != null) { obstacle.volumes.Clear(); obstacle.enabled = false; }
                if (target != null) { target.enabled = false; target.radius = 0f; target.untargetable = true; }
                return;
            }
            model = Instantiate(prefab, transform, false);
            model.GetComponent<AssembledObject>()?.SetPlayerVariant(true);
            // The hit cube and the collision sphere from the model's size (its renderers' bounds, at the origin pose).
            var bounds = new Bounds(transform.position, Vector3.zero);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) if (r is MeshRenderer || r is SkinnedMeshRenderer) bounds.Encapsulate(r.bounds);   // not the trails (empty at the origin)
            float size = Mathf.Max(5f, bounds.extents.magnitude);
            if (target != null) target.radius = size * 0.7f;
            if (obstacle != null)
            {
                obstacle.volumes.Clear();
                obstacle.volumes.Add(CollisionVolume.Sphere(Vector3.zero, size * CollisionScale));
            }
            model.SetActive(shown);
            if (target != null) { target.enabled = shown; target.untargetable = !shown; }
            if (obstacle != null) obstacle.enabled = shown && !look.phase;
            // Shots hit and the local ship slides along its real shape; with Original ship collision its cube and its sphere.
            HullCollision.AttachShip(model, target, obstacle, HullCollision.FlyableShip(index), index, TurretItems, kitBuild);
            BuildTurret();
            // Its look and sound: the exhaust (their build's exhaust style, ModExhausts, in place of the particles), the cloak,
            // the engine loop (3D, at space distances).
            if (kitBuild != null) Modding.ModExhausts.Apply(Database.Shared, index, model, kitBuild,
                                                            Modding.ModShipKits.MountsShown(Database.Shared, index, 3, kitBuild));
            asm = model.GetComponent<AssembledObject>();
            if (exhaust != null) Destroy(exhaust);
            exhaust = ShipExhaust.AttachRemote(gameObject, Database.Shared, model.transform, index, () => shown && look.engine && look.cloak < 25,
                                               () => Boost, () => look.cloak,
                                               mounts: kitBuild != null ? Modding.ModShipKits.MountsShown(Database.Shared, index, 3, kitBuild) : null);
            cloakLook?.Dispose();
            cloakLook = new World.NpcCloak(model.transform, keepEngine: true);
            if (engineLoop != null) Destroy(engineLoop);
            engineLoop = World.HangarFlight.AddEngine(model, true, Database.Shared, index, out engineVolume);
            if (engineLoop != null) EngineVoices.Setup3D(engineLoop);   // the engine events' rolloff (0.05 .. 500 m) in space
        }
        /// <summary>Remote: the ship, its marker, lock and collision only in the local player's orbit.</summary>
        void SetShown(bool on)
        {
            shown = on;
            if (model != null) model.SetActive(on);
            if (target != null) { target.enabled = on && model != null; target.untargetable = !target.enabled; }
            if (obstacle != null) obstacle.enabled = on && model != null && !look.phase;
            if (!on) { mirror?.Clear(); sparks?.SetEmitting(false); if (engineLoop != null) engineLoop.Stop(); }
            else smoothing.Snap();
        }
        /// <summary>Remote, shown: the glow, the engine loop, the cloak and the EMP lightning from the owner's state.</summary>
        void ApplyLook(float dtMs)
        {
            if (model == null) return;
            bool cloaked = look.cloak > 0, hidden = look.cloak >= 25;
            asm?.SetExhaust(look.engine && !hidden, true);
            cloakLook?.Show(look.cloak, dtMs);
            if (target != null)
            {
                target.cloaked = cloaked;          // NPCs keep chasing but hold their fire (Target.cloaked)
                // Off the radar, its markers and the lock (a lock held is dropped, CombatRadar) as soon as the cloak engages,
                // like the original's Player+0x5e; the auto turrets and sentries ignore it too.
                target.untargetable = !shown || cloaked;
                target.boosting = look.boost > 0;   // remake: a boost (or the cloak) shakes off the missiles homing on them (Gun)
                target.phased = look.phase;          // remake: a phase cloak: shots and blasts pass through
            }
            if (obstacle != null) obstacle.enabled = shown && !look.phase;   // and the local ship flies through it
            if (engineLoop != null)
            {
                bool run = look.engine && !hidden;
                engineLoop.volume = engineVolume;
                engineLoop.pitch = 1f + 0.12f * Boost;
                if (run && !engineLoop.isPlaying) engineLoop.Play();
                else if (!run && engineLoop.isPlaying) engineLoop.Stop();
            }
            if (look.empShock && sparks == null) sparks = new EmpSparks(transform);
            sparks?.SetEmitting(look.empShock);
        }
    }
}
