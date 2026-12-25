// NpcCloak.cs
// An NPC's cloak (PlayerFighter::handleCloaking / cloak, Reference/research/npc_traffic_ai.md 5.5): the Specters (race 10)
// and Trunt Harval's Scimitar. Cloaked for a time with 2000 ms fades in and out; while more than a quarter faded in the
// ship is off the radar and can't be locked (KIPlayer+0x70) and its engine glow hides (its lights keep glowing,
// CloakGlow). The look is the player's (GoF2/Cloak, PlayerCloak): the hull dissolves into the refracted screen.
//   handleCloaking   when panicking a 50 % chance, otherwise every 8000 ms a 30 % chance, for 9000 + rnd(5000) ms
//   level scripts    cloak(ms) (the ambush fly-ins), setCloakingPossible(false) (asleep / cutscene Specters)
//   remake           an EMP hit (Settings.EmpBreaksCloak) drops it at once and keeps it off for 6 s (Break)
// Plain class run by NpcShip.

using System.Collections.Generic;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public class NpcCloak
    {
        const float FadeMs = 2000f, RollEveryMs = 8000f;
        static readonly int AnimValueId = Shader.PropertyToID("_AnimValue"), CloakRateId = Shader.PropertyToID("_CloakRate");

        /// <summary>setCloakingPossible 0xf0ae4: the ship may cloak on its own (handleCloaking); switched off while cloaked,
        /// the cloak's timer jumps past its end (the ship shows again).</summary>
        public bool Possible
        {
            get => possible;
            set { possible = value; if (!value && Cloaked) Stop(); }
        }
        bool possible = true;
        public bool Cloaked => totalMs > 0f;
        /// <summary>Off the radar / lock: cloaked more than a quarter.</summary>
        public bool Hidden => Cloaked && Percentage >= 25f;
        /// <summary>0..100 of the fade (in over 2000 ms, out over the last 2000 ms).</summary>
        public float Percentage
        {
            get
            {
                if (!Cloaked) return 0f;
                float left = totalMs - elapsedMs;
                return Mathf.Clamp01(Mathf.Min(elapsedMs, left) / FadeMs) * 100f;
            }
        }

        readonly List<(Renderer r, Material[] original, Material[] cloak)> hull = new List<(Renderer, Material[], Material[])>();
        readonly CloakGlow glow = new CloakGlow();
        readonly object owner = new object();
        Renderer[] shownBy;   // the hull's renderers, CloakPass's on-screen check
        float totalMs, elapsedMs, rollMs, brokenMs;
        const float BrokenMs = 6000f;

        /// <summary>Remake (Settings.EmpBreaksCloak): an EMP hit drops the cloak at once, and it can't cloak again on its own
        /// for 6 s (a panicking ship rolled every frame); true = it was cloaked.</summary>
        public bool Break()
        {
            brokenMs = BrokenMs;
            if (!Cloaked) return false;
            Stop();
            return true;
        }
        bool swapped;

        /// <summary>Modified: under an engine transform (`*_engine*`), as CloakGlow tells the engine glow.</summary>
        static bool UnderEngine(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (t.name.Contains("_engine")) return true;
                if (t == root) break;
            }
            return false;
        }

        /// <param name="keepEngine">another player's ship: its engine glow stays on like the local player's (#85)</param>
        /// <summary>'anySurface' (remake: a cloaked container, World.LootContainer): every renderer but particles takes the cloak,
        /// whatever its shader, its texture from _BaseMap or _MainTex.</summary>
        public NpcCloak(Transform model, bool keepEngine = false, bool anySurface = false)
        {
            glow.KeepEngine = keepEngine;
            if (model == null) return;
            var assets = CombatAssets.Load();
            var shader = assets != null ? assets.cloakShader : null;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                bool lit = anySurface || mats.Length > 0 && mats[0] != null && mats[0].shader != null && (mats[0].shader.name.Contains("Lit") || mats[0].shader.name == "GoF2/Hull");   // the hull (GoF2/Hull: URP Lit + the original's reflection)
                // Modified: the hull's opaque unlit / alpha-tested parts cloak too (PlayerCloak, the user's report, 2026-11-17).
                if (!lit && mats.Length > 0 && mats[0] != null && mats[0].shader != null
                    && (mats[0].shader.name == "GoF2/Unlit" || mats[0].shader.name == "GoF2/AlphaTest") && !UnderEngine(r.transform, model))
                    lit = true;
                if (!lit) { glow.Add(r, model); continue; }
                if (shader == null) continue;
                var cloak = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(shader);
                    if (mats[i] != null)
                    {
                        if (mats[i].HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mats[i].GetTexture("_BaseMap"));
                        else if (mats[i].HasProperty("_MainTex")) m.SetTexture("_BaseMap", mats[i].GetTexture("_MainTex"));   // Modified: also the unlit hull parts'
                        if (mats[i].HasProperty("_BumpMap")) m.SetTexture("_BumpMap", mats[i].GetTexture("_BumpMap"));
                        // Modified: the hull's specular map and glowing panels, for its look while still there (GoF2/Cloak)
                        if (mats[i].HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", mats[i].GetTexture("_MetallicGlossMap"));
                        if (mats[i].IsKeywordEnabled("_EMISSION") && mats[i].HasProperty("_EmissionMap"))
                        {
                            m.SetTexture("_EmissionMap", mats[i].GetTexture("_EmissionMap"));
                            m.SetColor("_EmissionColor", mats[i].GetColor("_EmissionColor"));
                        }
                    }
                    if (assets.cloakMap != null) m.SetTexture("_CloakMap", assets.cloakMap);
                    cloak[i] = m;
                }
                hull.Add((r, mats, cloak));
            }
        }

        /// <summary>PlayerFighter::cloak(ms, instant) 0xf0aa4: cloaked for ms + 4000 (the two fades on top; below 1 ms
        /// 5000 + rnd(5000)); 'instant' starts fully cloaked (the timer at 2000).</summary>
        public void Cloak(float ms, bool instant = false)
        {
            if (ms < 1f) ms = 5000f + Random.Range(0, 5000);
            totalMs = ms + 2f * FadeMs;
            elapsedMs = instant ? FadeMs : 0f;
        }

        public void Stop()
        {
            totalMs = elapsedMs = 0f;
            Swap(false);
        }

        /// <summary>Remake (a cue's "cloak off", NpcShip.CueCloak): shows again over the fade instead of at once.</summary>
        public void FadeOut()
        {
            if (Cloaked) elapsedMs = Mathf.Max(elapsedMs, totalMs - FadeMs * (Percentage / 100f));
        }

        /// <summary>Per frame (handleCloaking 0xf0b00: nothing moves while the ship is EMP-disabled); 'mayRoll' = it may cloak on
        /// its own (awake), 'panicking' = PlayerFighter+0x1d8.</summary>
        public void Update(float dtMs, bool mayRoll, bool panicking, bool empDisabled = false)
        {
            if (brokenMs > 0f) brokenMs -= dtMs;
            if (empDisabled) return;
            if (!Cloaked)
            {
                if (!Possible || !mayRoll || brokenMs > 0f) return;
                rollMs += dtMs;
                bool roll = panicking ? Random.value < 1f - Mathf.Pow(0.5f, dtMs / OriginalFrame.Ms) : rollMs >= RollEveryMs && Random.Range(0, 100) < 30;
                if (rollMs >= RollEveryMs) rollMs = 0f;
                if (roll) { totalMs = 9000f + Random.Range(0, 5000); elapsedMs = 0f; }   // +0x2c4 = 9000 + rnd(5000), fades included
                return;
            }
            elapsedMs += dtMs;
            if (elapsedMs >= totalMs) { Stop(); return; }
            Look(Percentage, elapsedMs);
        }

        float shownMs;

        /// <summary>Multiplayer (NetPlayer): another player's cloak at 'pct' (0..100, their game's PlayerCloak), 0 = off.</summary>
        public void Show(float pct, float dtMs)
        {
            if (pct <= 0f) { if (swapped) Swap(false); shownMs = 0f; return; }
            shownMs += dtMs;
            Look(pct, shownMs);
        }

        void Look(float pct, float ms)
        {
            Swap(true);
            foreach (var h in hull)
                foreach (var m in h.cloak) { m.SetFloat(AnimValueId, pct / 100f); m.SetFloat(CloakRateId, ms * 0.001f); }
            glow.Apply(pct);
        }

        void Swap(bool on)
        {
            if (swapped == on) return;
            swapped = on;
            foreach (var h in hull) if (h.r != null) h.r.sharedMaterials = on ? h.cloak : h.original;
            if (!on) glow.Restore();
            glow.Defer(owner, on);   // Modified: its lights drawn after the hull, so its depth hides those behind it
            if (on && shownBy == null && hull.Count > 0) shownBy = hull.ConvertAll(h => h.r).ToArray();   // (none: always)
            GoF2Remake.Visuals.CloakPass.Request(owner, on, shownBy);   // remake: no copy of the frame while it is off screen
        }

        public void Dispose()
        {
            Swap(false);
            foreach (var h in hull) foreach (var m in h.cloak) if (m != null) Object.Destroy(m);
        }
    }
}
