// ModEncounters.cs
// Remake mods: a cruise drive's encounters (Flight.CruiseEncounters; Modding/README.md "Cruise drives"), encounters.json:
//   [ { "id": "ambush", "kind": "pirates", "weight": 20, "visible": false, "minRank": 4, "security": [0, 1], "ships": 4 },
//     { "id": "beacon", "kind": "quest", "quest": "my_beacon", "weight": 5, "name": { "en": "Old beacon" } },
//     { "override": "flyby", "weight": 0 } ]
// "id" adds an entry (kinds: pirates, trader, derelict, distress, flyby, quest), "override" changes one of the game's own
// (pirates, trader, derelict, distress, flyby) or another mod's "mod:id": weight, visible, minRank, security, freePlayOnly,
// ships, name, interstellar. A "quest" entry starts that quest graph (single player) when it comes; the graph does the rest.
// "interstellar" is where it pulls the ship out between the systems: "space" (deep space), "system" (the nearest system's
// orbit), "either" (the default: one or the other) or "never".
// The rift is the remake's one entry (2026-11-04, CruiseEncounters.RiftEntry: its chance, rank and stages): a mod's "rift"
// entry only adds its "bosses" to the shared pool (its other fields are ignored with a warning, the rift can't be
// overridden), and the rift joins the table once a mod adds one. More mods with rifts mean more bosses, not more rifts.
// "music" (2026-11-06): a mod music track its fight plays in place of the battle music (World.EncounterMusic); a rift entry's
// sets the rift's (the first mod's wins).
// A rift entry's "look" (2026-11-11, for Chorus's rifts): { "systems": [...], "rift": { "model", "size" }, "portal": { "model",
// "size" }, "materials": [...], "skybox": { ... } }: how a run looks in those systems (none: anywhere): the rift standing at its
// centre, a portal opening at each stage's end that takes the stage's survivors, the sky while it runs (World.RiftEncounter).
// Looks pool like bosses (RiftLooks, RiftLookFor: a look naming the system wins over one for anywhere).

using System;
using System.Collections.Generic;
using GoF2Remake.Flight;
using Newtonsoft.Json.Linq;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModEncounters
    {
        public const string File = "encounters.json";

        public class Def
        {
            public ModInfo mod;
            public JObject json;
            public string where, localId, overrideRef;
            public Dictionary<string, string> name;
            public string key => localId != null ? mod.Id + ":" + localId : null;
        }

        static readonly HashSet<string> Fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "id", "override", "kind", "weight", "visible", "minRank", "security", "freePlayOnly", "quest", "ships", "name", "interstellar", "bosses", "music", "look",
        };

        /// <summary>A rift entry's "look": its models (the mod's GLBs, fitted to 'riftSize' / 'portalSize' game units), their
        /// materials, its sky, the systems it is for (references, resolved when asked; empty: anywhere).</summary>
        public sealed class RiftLook
        {
            public ModInfo mod;
            public readonly List<string> systems = new List<string>();
            public string rift, portal;
            public float riftSize = 30000f, portalSize = 8000f;
            public List<Data.CustomShipMaterial> materials = new List<Data.CustomShipMaterial>();
            public ModWorld.Skybox skybox;
        }

        static int revision = -1;
        static List<CruiseEncounters.Entry> all;
        static List<RiftLook> looks = new List<RiftLook>();
        static Dictionary<string, Def> defByKey = new Dictionary<string, Def>(StringComparer.Ordinal);
        static readonly string[] RiftOwnFields = { "weight", "visible", "minRank", "security", "freePlayOnly", "ships", "name", "interstellar" };

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { revision = -1; all = null; defByKey.Clear(); looks.Clear(); }

        public static void Parse(ModInfo mod, List<Def> into)
        {
            var token = ModJson.Read(mod.Source, File);
            if (token == null) return;
            if (!(token is JArray list)) throw new ModJsonException($"{File}: must be a list [ {{ ... }}, ... ]");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in list)
            {
                string where = ModJson.Where(t, File);
                if (!(t is JObject o)) throw new ModJsonException($"{where}: each encounter must be an object {{ ... }}");
                var d = new Def { mod = mod, json = o, where = where, localId = ModJson.Str(o, "id"), overrideRef = ModJson.Str(o, "override"), name = ModJson.Text(o, "name") };
                if ((d.localId == null) == (d.overrideRef == null))
                    throw new ModJsonException($"{where}: an encounter needs either \"id\" (a new one) or \"override\" (change one: pirates, trader, derelict, distress, flyby or \"mod:id\")");
                if (d.localId != null)
                {
                    if (!ModManifest.ValidId(d.localId)) throw new ModJsonException($"{where}: the id \"{d.localId}\" may only use a-z, 0-9, _ and -");
                    if (!ids.Add(d.localId)) throw new ModJsonException($"{where}: the id \"{d.localId}\" is used twice");
                    string kind = ModJson.Str(o, "kind");
                    if (kind == null || Array.IndexOf(CruiseEncounters.Kinds, kind.ToLowerInvariant()) < 0)
                        throw new ModJsonException($"{where}: \"kind\" must be one of {string.Join(", ", CruiseEncounters.Kinds)}");
                    if (kind.ToLowerInvariant() == CruiseEncounters.Quest && string.IsNullOrEmpty(ModJson.Str(o, "quest")))
                        throw new ModJsonException($"{where}: a \"quest\" encounter needs \"quest\", the quest graph it starts");
                }
                if (ModJson.Get(o, "security") is JToken sec)
                {
                    if (!(sec is JArray sa)) throw new ModJsonException($"{where}: \"security\" must be a list of levels [0, 1] (0 Dangerous .. 3 Secure)");
                    foreach (var v in sa)
                        if (v.Type != JTokenType.Integer || (double)v < 0 || (double)v > 3) throw new ModJsonException($"{where}: \"security\" levels are 0 to 3");
                }
                if (ModJson.Get(o, "bosses") is JToken bosses)
                {
                    if (!(bosses is JArray entries)) throw new ModJsonException($"{where}: expected a list of bosses");
                    foreach (var entry in entries)
                    {
                        if (!(entry is JObject boss) || !(ModJson.Get(boss, "ship") is JValue ship) ||
                            (ship.Type != JTokenType.String && ship.Type != JTokenType.Integer) || string.IsNullOrWhiteSpace((string)ship))
                            throw new ModJsonException($"{where}: each boss needs a ship");
                        if (!float.IsFinite(ModJson.Float(boss, "raiders", 8f, File)))
                            throw new ModJsonException($"{where}: raiders must be finite");
                    }
                }
                string between = ModJson.Str(o, "interstellar");
                if (between != null && Array.IndexOf(CruiseEncounters.Places, between.ToLowerInvariant()) < 0)
                    throw new ModJsonException($"{where}: \"interstellar\" must be one of {string.Join(", ", CruiseEncounters.Places)}");
                foreach (var f in new[] { "weight", "minRank", "ships" }) ModJson.Int(o, f, 0, File);
                foreach (var f in new[] { "visible", "freePlayOnly" }) ModJson.Bool(o, f, false, File);
                foreach (var prop in o.Properties())
                    if (!Fields.Contains(prop.Name)) mod.Warnings.Add($"{ModJson.Where(prop, File)}: unknown field \"{prop.Name}\" (ignored)");
                into.Add(d);
            }
        }

        /// <summary>The table the active mods make of the game's own (CruiseEncounters.BuiltIn): their overrides applied, their
        /// entries added (ids "mod:id"), in load order; made again when the mods change.</summary>
        public static List<CruiseEncounters.Entry> All()
        {
            if (all != null && revision == ModManager.Revision) return all;
            var nextDefs = new Dictionary<string, Def>(StringComparer.Ordinal);
            var nextLooks = new List<RiftLook>();
            var list = CruiseEncounters.BuiltIn();
            foreach (var mod in ModManager.Active)
                foreach (var d in ModContent.Parse(mod).encounters)
                {
                    if (d.overrideRef != null)
                    {
                        if (string.Equals(d.overrideRef, CruiseEncounters.Rift, StringComparison.OrdinalIgnoreCase))
                        {
                            mod.Warnings.Add($"{d.where}: the rift can't be overridden: its chance is the remake's, a mod's \"rift\" entry adds \"bosses\" (ignored)");
                            continue;
                        }
                        var target = list.Find(e => string.Equals(e.id, d.overrideRef, StringComparison.OrdinalIgnoreCase));
                        if (target == null) { mod.Warnings.Add($"{d.where}: no encounter \"{d.overrideRef}\" to override (ignored)"); continue; }
                        Apply(d, target);
                        continue;
                    }
                    var e = new CruiseEncounters.Entry { id = d.key, kind = ModJson.Str(d.json, "kind").ToLowerInvariant(), quest = ModJson.Str(d.json, "quest") };
                    Apply(d, e);
                    if (e.kind == CruiseEncounters.Rift)
                    {
                        // the remake's one rift: this mod only adds its bosses to the pool
                        var rift = list.Find(x => x.id == CruiseEncounters.Rift);
                        if (rift == null) list.Add(rift = CruiseEncounters.RiftEntry());
                        if (e.bosses != null) (rift.bosses ??= new List<CruiseEncounters.RiftBoss>()).AddRange(e.bosses);
                        if (rift.music == null && e.music != null) rift.music = e.music;
                        if (ModJson.Get(d.json, "look") is JToken lt)
                        {
                            try { nextLooks.Add(ParseLook(d.mod, lt, d.where)); }
                            catch (ModJsonException x) { d.mod.Warnings.Add(x.Message + " (the look is ignored)"); }
                        }
                        foreach (var f in RiftOwnFields)
                            if (ModJson.Get(d.json, f) != null)
                                d.mod.Warnings.Add($"{d.where}: \"{f}\" (ignored): the rift's chance and stages are the remake's, a mod's rift only adds \"bosses\"");
                        continue;
                    }
                    list.Add(e);
                    nextDefs[e.id] = d;
                }
            defByKey = nextDefs;
            looks = nextLooks;
            all = list;
            revision = ModManager.Revision;
            return all;
        }

        /// <summary>The rifts' looks of the active mods (made with the table).</summary>
        public static List<RiftLook> RiftLooks() { All(); return looks; }

        /// <summary>The look of a rift run in 'system': the first naming it, else the first for anywhere, else null (the plain rift).</summary>
        public static RiftLook RiftLookFor(int system)
        {
            RiftLook any = null;
            foreach (var l in RiftLooks())
            {
                if (l.systems.Count == 0) { any ??= l; continue; }
                foreach (var r in l.systems)
                    if (ModWorld.TryResolveSystem(r, out int s) && s == system) return l;
            }
            return any;
        }

        static readonly HashSet<string> LookFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "systems", "rift", "portal", "materials", "skybox" };

        static RiftLook ParseLook(ModInfo mod, JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: a rift's \"look\" must be an object");
            foreach (var p in o.Properties())
                if (!LookFields.Contains(p.Name)) mod.Warnings.Add($"{where}: unknown look field \"{p.Name}\" (ignored)");
            var l = new RiftLook { mod = mod };
            l.systems.AddRange(ModJson.Strings(o, "systems"));
            (string model, float size) Model(string key, float size)
            {
                if (!(ModJson.Get(o, key) is JObject m)) return (null, size);
                string path = ModJson.Str(m, "model");
                if (path != null && !mod.Source.Exists(path)) throw new ModJsonException($"{where}: the look's {key} model {path} isn't in the mod");
                return (path, UnityEngine.Mathf.Max(100f, ModJson.Float(m, "size", size, File)));
            }
            (l.rift, l.riftSize) = Model("rift", l.riftSize);
            (l.portal, l.portalSize) = Model("portal", l.portalSize);
            if (ModJson.Get(o, "materials") is JArray mats)
                foreach (var m in mats) l.materials.Add(UnityEngine.JsonUtility.FromJson<Data.CustomShipMaterial>(m.ToString()));
            if (ModJson.Get(o, "skybox") is JToken sky) l.skybox = ModWorld.ParseSkyboxOf(mod, sky, where + " look");
            return l;
        }

        static void Apply(Def d, CruiseEncounters.Entry e)
        {
            var o = d.json;
            e.weight = ModJson.Int(o, "weight", e.weight, File);
            e.visible = ModJson.Bool(o, "visible", e.visible, File);
            e.minRank = ModJson.Int(o, "minRank", e.minRank, File);
            e.freePlayOnly = ModJson.Bool(o, "freePlayOnly", e.freePlayOnly, File);
            e.ships = ModJson.Int(o, "ships", e.ships, File);
            if (ModJson.Str(o, "music") is string music && music.Length > 0) e.music = music;
            if (ModJson.Get(o, "bosses") is JArray bl)   // a rift's (RiftEncounter)
            {
                e.bosses = new List<CruiseEncounters.RiftBoss>();
                foreach (var b in bl)
                    if (b is JObject bo && ModJson.Str(bo, "ship") is string ship)
                        e.bosses.Add(new CruiseEncounters.RiftBoss { ship = ship, race = ModJson.Str(bo, "race"), weapon = ModJson.Str(bo, "weapon"), secondary = ModJson.Str(bo, "secondary"), raiders = UnityEngine.Mathf.Clamp(ModJson.Float(bo, "raiders", 8f, File), 0.5f, 200f) });
                if (e.bosses.Count == 0) e.bosses = null;
            }
            if (ModJson.Str(o, "interstellar") is string between) e.interstellar = between.ToLowerInvariant();
            if (ModJson.Get(o, "security") is JArray sa)
            {
                var levels = new List<int>();
                foreach (var v in sa) levels.Add((int)v);
                e.security = levels.ToArray();
            }
            if (d.name != null) e.name = ModContent.TranslatedText(d.mod, "encounter." + (d.localId ?? d.overrideRef) + ".name", d.name);
        }
    }
}
