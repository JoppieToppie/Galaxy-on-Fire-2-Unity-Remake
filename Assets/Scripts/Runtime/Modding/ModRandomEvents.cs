using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    /// <summary>Active mods' random-events.json entries, layered by key in mod load order.</summary>
    public static class ModRandomEvents
    {
        public static void Apply(Database db)
        {
            var catalog = RandomEvents.BuiltIn.ToDictionary(k => k.key, k => k, StringComparer.Ordinal);
            foreach (var mod in ModManager.Active)
            {
                if (mod == null || mod.IsBase) continue;
                const string file = "random-events.json";
                try
                {
                    var json = mod.Source.ReadText(file);
                    if (json != null) ApplyFile(db, catalog, json, message => Debug.LogWarning($"{mod.Id}/{file}: {message}"));
                }
                catch (Exception e) { Debug.LogWarning($"{mod.Id}/{file}: {e.Message}"); }
            }
            RandomEvents.ReplaceCatalog(catalog.Values);
        }

        internal static void ApplyFile(Database db, Dictionary<string, RandomEvents.Kind> catalog, string json, Action<string> warn)
        {
            var entries = JArray.Parse(json);
            foreach (var entry in entries)
            {
                try
                {
                    if (!(entry is JObject fields)) throw new JsonException("Each entry must be an object.");
                    var definition = (JObject)fields.DeepClone();
                    string key = (string)definition["key"];
                    if (string.IsNullOrEmpty(key) || key.Length > 64 || key.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-')))
                        throw new JsonException("Use a key of up to 64 lowercase ASCII letters, digits, underscores or hyphens.");
                    catalog.TryGetValue(key, out var prior);
                    var templateField = definition["template"];
                    string templateKey = (string)templateField;
                    var template = templateKey == null ? null : Array.Find(RandomEvents.BuiltIn, k => k.key == templateKey);
                    if (templateKey != null && template == null) throw new JsonException($"Unknown built-in template '{templateKey}'.");
                    var kind = (template ?? prior)?.Copy() ?? new RandomEvents.Kind { fromStep = 0x10, callRace = -1 };
                    definition.Remove("key");
                    definition.Remove("template");
                    bool remove = (bool?)definition["remove"] ?? false;
                    definition.Remove("remove");
                    kind.key = key;
                    kind.id = prior?.id ?? StableId(key);
                    if (catalog.Values.Any(k => k.key != key && k.id == kind.id)) throw new JsonException($"Scenario ID collision for '{key}'.");
                    if (remove)
                    {
                        kind.enabled = false;
                        catalog[key] = kind;
                        continue;
                    }
                    if (templateField?.Type == JTokenType.Null) kind.template = null;
                    if (definition["ships"] is JToken ships)
                    {
                        kind.ships = ReadShips(db, ships);
                        kind.template = null;
                        if (definition["waves"] == null) kind.waves = 0;
                    }
                    definition.Remove("ships");
                    var serializer = JsonSerializer.Create(new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
                    using (var reader = definition.CreateReader()) serializer.Populate(reader, kind);
                    if (kind.title == null) kind.title = key;
                    if (kind.call == null) kind.call = kind.title;
                    if (kind.template == null && (kind.ships == null || !kind.ships.Any(s => s.side == RandomEvents.Hostile || s.side == RandomEvents.Boss)))
                        throw new JsonException($"Scenario '{key}' needs at least one hostile or boss ship group.");
                    if (kind.pay < 0f || kind.pay > 3f || float.IsNaN(kind.pay) ||
                        kind.holdSeconds < 0f || kind.holdSeconds > 3600f || float.IsNaN(kind.holdSeconds) ||
                        kind.waves < 0 || kind.waves > 10 || kind.fromStep < 0)
                        throw new JsonException($"Scenario '{key}' has an out-of-range payout, timer, wave count or campaign step.");
                    if (kind.escape && (kind.holdSeconds <= 0f || kind.ships != null && !kind.ships.Any(s => s.side == RandomEvents.Boss)))
                        throw new JsonException($"Escape scenario '{key}' needs a timer and a boss.");
                    catalog[key] = kind;
                }
                catch (Exception e) { warn(e.Message); }
            }
        }

        static RandomEvents.ShipGroup[] ReadShips(Database db, JToken token)
        {
            if (!(token is JArray groups) || groups.Count == 0 || groups.Count > 12)
                throw new JsonException("ships must contain 1 to 12 ship groups.");
            return groups.Select(group =>
            {
                string side = (string)group["side"];
                int role = side switch
                {
                    "hostile" => RandomEvents.Hostile, "boss" => RandomEvents.Boss, "helper" => RandomEvents.Helper,
                    "protect" => RandomEvents.Protect, "third" => RandomEvents.Third,
                    _ => throw new JsonException($"Unknown ship side '{side}'."),
                };
                int race = -1;
                var raceRef = group["race"];
                if (raceRef != null && !int.TryParse(raceRef.ToString(), out race) &&
                    !ModRaces.TryResolve(raceRef.ToString(), null, out race))
                    throw new JsonException($"Unknown race '{raceRef}'.");
                int count = (int?)group["count"] ?? 1;
                float spread = (float?)group["spread"] ?? 10000f;
                float hull = (float?)group["hull"] ?? 1f;
                float guns = (float?)group["guns"] ?? 1f;
                if (race < -1 || (race > 10 && !ModRaces.Is(race)) || count < 1 || count > 12 ||
                    !(spread >= 0f && spread <= 40000f) || !(hull >= 0.1f && hull <= 10f) || !(guns >= 0.1f && guns <= 10f))
                    throw new JsonException("Invalid race, count, spread, hull or guns in a ship group.");
                string shipRef = (string)group["ship"];
                int ship = -1;
                if (shipRef != null && (!ModContent.TryResolveShip(shipRef, out ship) || db.Ship(ship) == null))
                    throw new JsonException($"Unknown ship '{shipRef}'.");
                return new RandomEvents.ShipGroup
                {
                    side = role, race = race, count = count, ship = ship, name = (string)group["name"],
                    spread = spread, hull = hull, guns = guns, freighter = (bool?)group["freighter"] ?? false,
                };
            }).ToArray();
        }

        // IDs travel with network spawn specs. Use a key-derived positive ID beyond the stock range.
        static int StableId(string key)
        {
            uint hash = 2166136261;
            foreach (char c in key) hash = unchecked((hash ^ c) * 16777619);
            return (int)((hash & 0x3fffffff) | 0x40000000);
        }
    }
}
