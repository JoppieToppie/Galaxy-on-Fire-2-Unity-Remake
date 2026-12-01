// ModBuilderViewShield.cs
// ModBuilderView (partial): the shield look's fields (ships.json / items.json "shieldLook", Flight.ShieldLook) on the Ship
// page and on a shield item's page: on / off, the pattern (a PNG copied into the project's textures), the colours (full,
// drained, hit flare, break), opacity, size, edge glow, tiling and drift, the flare's strength and fade, the break and the
// return with their mod sounds by name.

using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class ModBuilderView
    {
        static readonly float[] DefaultShieldColour = { 0.3f, 0.7f, 1f };

        /// <summary>The fields on 'page' for the block 'get' returns (null: off), stored with 'set'; 'fileId' names a copied
        /// pattern, 'edited' after each change, 'rebuild' redraws the page.</summary>
        void ShieldLookFields(VisualElement page, Func<JObject> get, Action<JObject> set, string fileId, Action edited, Action rebuild, string note)
        {
            Heading(page, T("mbShieldLook", "Shield look"));
            var o = get();
            FlagButton(Row(page), T("mbShieldLookOn", "Its own shield bubble"), o != null, v =>
            {
                set(v ? new JObject { ["color"] = new JArray(DefaultShieldColour[0], DefaultShieldColour[1], DefaultShieldColour[2]) } : null);
                edited();
            }, rebuild);
            Note(page, note);
            if (o == null) return;
            var box = Add(page, new VisualElement(), "mbv-page-box");
            void Changed() => edited();
            float Num(string k, float d) => o[k] is JValue v && (v.Type == JTokenType.Float || v.Type == JTokenType.Integer) ? (float)v : d;
            void SetNum(string k, float v, float d) { if (Mathf.Approximately(v, d)) o.Remove(k); else o[k] = Math.Round(v, 3); Changed(); }

            // The pattern.
            var trow = Row(box);
            string tex = (string)o["texture"];
            Add(trow, new Label($"{T("mbShieldTexture", "Pattern")}: {(string.IsNullOrEmpty(tex) ? T("mbShieldNoTexture", "none (plain)") : System.IO.Path.GetFileName(tex))}"), "mbv-inline-label");
            Act(trow, T("mbChoose", "Choose…"), () => PickTexture(T("mbPickShieldTexture", "Choose the pattern (white shows, black doesn't; tiled round the bubble)"), path =>
            {
                o["texture"] = Project.AddFile(path, "textures", fileId + "_shield", System.IO.Path.GetExtension(path));
                Changed();
                rebuild();
            }), "mbv-step");
            if (!string.IsNullOrEmpty(tex)) Act(trow, "×", () => { o.Remove("texture"); if (!(o["color"] is JArray)) o["color"] = new JArray(DefaultShieldColour[0], DefaultShieldColour[1], DefaultShieldColour[2]); Changed(); rebuild(); }, "mbv-step");

            ColourField(box, o, "color", T("mbShieldColour", "Colour (RGB; above 1 glows)"), true, Changed, rebuild);
            ColourField(box, o, "emptyColor", T("mbShieldEmpty", "Another colour when drained"), false, Changed, rebuild);
            Float(box, T("mbShieldOpacity", "Opacity at rest (0: only on hits)"), Num("opacity", 0.15f), 0f, 10f, v => SetNum("opacity", v, 0.15f));
            FlagButton(Row(box), T("mbShieldHullShape", "In the hull's shape (not a bubble)"),
                string.Equals((string)o["shape"], "hull", StringComparison.OrdinalIgnoreCase),
                v => { if (v) o["shape"] = "hull"; else o.Remove("shape"); Changed(); }, rebuild);
            Float(box, T("mbShieldSize", "Size (1 = fitted round the ship)"), Num("size", 1f), 0.05f, 10f, v => SetNum("size", v, 1f));
            Float(box, T("mbShieldRim", "Edge glow (0: even all over)"), Num("rim", 2f), 0f, 16f, v => SetNum("rim", v, 2f));
            Float(box, T("mbShieldTiling", "Pattern repeats"), Num("tiling", 4f), 0.01f, 100f, v => SetNum("tiling", v, 4f));
            var scroll = o["scroll"] as JArray;
            var srow = Row(box, "mbv-xyz");
            Add(srow, new Label(T("mbShieldScroll", "Pattern drift (repeats a second, across / up)")), "mbv-inline-label");
            for (int k = 0; k < 2; k++)
            {
                int c = k;
                Float(srow, "UV".Substring(c, 1), scroll != null && scroll.Count > c ? (float)scroll[c] : 0f, -10f, 10f, v =>
                {
                    var a = o["scroll"] as JArray ?? new JArray(0f, 0f);
                    while (a.Count < 2) a.Add(0f);
                    a[c] = Math.Round(v, 3);
                    if ((float)a[0] == 0f && (float)a[1] == 0f) o.Remove("scroll"); else o["scroll"] = a;
                    Changed();
                });
            }

            Float(box, T("mbShieldFlare", "Hit flare strength"), Num("flare", 1f), 0f, 20f, v => SetNum("flare", v, 1f));
            ColourField(box, o, "flareColor", T("mbShieldFlareColour", "Its own hit flare colour"), false, Changed, rebuild);
            Float(box, T("mbShieldFlareMs", "Hit flare fades over (ms)"), Num("flareMs", 400f), 10f, 10000f, v => SetNum("flareMs", v, 400f));
            ColourField(box, o, "breakColor", T("mbShieldBreakColour", "Its own colour when it breaks"), false, Changed, rebuild);
            Float(box, T("mbShieldBreakMs", "Breaking lasts (ms)"), Num("breakMs", 500f), 10f, 10000f, v => SetNum("breakMs", v, 500f));
            Text(box, T("mbShieldBreakSound", "Sound when it breaks (a sound in the mod's sounds folder)"), (string)o["breakSound"], 80,
                 v => { if (string.IsNullOrWhiteSpace(v)) o.Remove("breakSound"); else o["breakSound"] = v.Trim(); Changed(); });
            Float(box, T("mbShieldRestoreMs", "Coming back lasts (ms)"), Num("restoreMs", 600f), 10f, 10000f, v => SetNum("restoreMs", v, 600f));
            Text(box, T("mbShieldRestoreSound", "Sound when it comes back"), (string)o["restoreSound"], 80,
                 v => { if (string.IsNullOrWhiteSpace(v)) o.Remove("restoreSound"); else o["restoreSound"] = v.Trim(); Changed(); });
        }

        /// <summary>An RGB field for o[key]; 'always' shows it without the on / off switch (the main colour).</summary>
        void ColourField(VisualElement page, JObject o, string key, string label, bool always, Action changed, Action rebuild)
        {
            var colour = o[key] as JArray;
            if (!always)
                FlagButton(Row(page), label, colour != null, v =>
                {
                    if (v) o[key] = new JArray(1f, 1f, 1f); else o.Remove(key);
                    changed();
                }, rebuild);
            else if (colour == null)
            {
                // a pattern alone: white tints nothing
                Act(Row(page), label, () => { o[key] = new JArray(DefaultShieldColour[0], DefaultShieldColour[1], DefaultShieldColour[2]); changed(); rebuild(); }, "mbv-add");
                return;
            }
            else Add(page, new Label(label), "mbv-note");
            if (colour == null || colour.Count < 3) return;
            var crow = Row(page, "mbv-xyz");
            for (int k = 0; k < 3; k++)
            {
                int c = k;
                Float(crow, "RGB".Substring(c, 1), (float)colour[c], 0f, 20f, v => { colour[c] = Math.Round(v, 3); changed(); });
            }
        }
    }
}
