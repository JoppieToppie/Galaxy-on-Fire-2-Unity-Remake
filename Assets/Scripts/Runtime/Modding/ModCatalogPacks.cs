using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace GoF2Remake.Modding
{
    public static partial class ModCatalog
    {
        public sealed class PackMember
        {
            public string id, minVersion, maxVersion;
        }

        public sealed class Pack
        {
            public string id, owner, author, gameVersions, minGameVersion, maxGameVersion, loadOrder, tested;
            public Dictionary<string, string> name, description;
            public List<PackMember> members = new List<PackMember>();
            public string Name => ModManifest.Pick(name) ?? id;
            public string Description => ModManifest.Pick(description) ?? "";
        }

        public static IReadOnlyList<Pack> Packs { get; private set; } = Array.Empty<Pack>();

        public static List<Pack> ParsePacks(string json, IReadOnlyList<Entry> mods)
        {
            var result = new List<Pack>();
            JObject root;
            try { root = JObject.Parse(json); }
            catch { return result; }
            if (!(root["packs"] is JArray packs) || packs.Count > 128) return result;
            var entries = mods.ToDictionary(entry => entry.id, StringComparer.Ordinal);
            foreach (var item in packs.OfType<JObject>())
            {
                var pack = new Pack
                {
                    id = ModJson.Str(item, "id"), owner = ModJson.Str(item, "owner"),
                    author = ModJson.Str(item, "author"), name = ModJson.Text(item, "name"),
                    description = ModJson.Text(item, "description"), gameVersions = ModJson.Str(item, "gameVersions"),
                    minGameVersion = ModJson.Str(item, "minGameVersion"), maxGameVersion = ModJson.Str(item, "maxGameVersion"),
                    loadOrder = ModJson.Str(item, "loadOrder"), tested = ModJson.Str(item, "tested")
                };
                if (!ModManifest.ValidId(pack.id) || string.IsNullOrWhiteSpace(pack.owner)
                    || string.IsNullOrWhiteSpace(pack.Description) || string.IsNullOrWhiteSpace(pack.gameVersions)
                    || string.IsNullOrWhiteSpace(pack.loadOrder) || string.IsNullOrWhiteSpace(pack.tested)
                    || result.Any(other => other.id == pack.id)
                    || !(item["members"] is JArray members) || members.Count == 0 || members.Count > 64) continue;
                bool valid = true;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var member in members)
                {
                    if (!(member is JObject data)) { valid = false; break; }
                    var next = new PackMember { id = ModJson.Str(data, "id"), minVersion = ModJson.Str(data, "minVersion"), maxVersion = ModJson.Str(data, "maxVersion") };
                    if (next.id == null || !entries.TryGetValue(next.id, out var entry) || !ids.Add(next.id)
                        || !string.Equals(entry.owner, pack.owner, StringComparison.OrdinalIgnoreCase)
                        || string.IsNullOrWhiteSpace(next.minVersion)) { valid = false; break; }
                    pack.members.Add(next);
                }
                if (valid) result.Add(pack);
            }
            return result;
        }

        public static bool PackSupports(string version, string minimum, string maximum) =>
            (string.IsNullOrEmpty(minimum) || ModManifest.VersionAtLeast(version, minimum))
            && (string.IsNullOrEmpty(maximum) || ModManifest.VersionAtLeast(maximum, version));

        /// <summary>Resolve dependencies in order, then skip installed current members. No installs happen during planning.</summary>
        public static List<Entry> PlanPack(Pack pack, IReadOnlyList<Entry> catalog,
            Func<string, string> installedVersion, string gameVersion, out List<string> errors)
        {
            var problems = new List<string>();
            var planned = new List<Entry>();
            var entries = catalog.ToDictionary(entry => entry.id, StringComparer.Ordinal);
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var limits = pack.members.ToDictionary(member => member.id, StringComparer.Ordinal);
            if (!PackSupports(gameVersion, pack.minGameVersion, pack.maxGameVersion))
                problems.Add("This pack does not support game version " + gameVersion + ".");
            void Visit(string id, string required, int depth)
            {
                string installed = installedVersion(id);
                if (depth > 64 || visiting.Contains(id)) { problems.Add("Dependency cycle or excessive depth at " + id + "."); return; }
                entries.TryGetValue(id, out var entry);
                if (entry == null)
                {
                    if (installed == null || !PackSupports(installed, required, null)) problems.Add("Missing dependency " + id + ".");
                    return;
                }
                limits.TryGetValue(id, out var limit);
                string minimum = limit?.minVersion;
                string maximum = limit?.maxVersion;
                var state = Compare(entry.version, installed);
                string resolved = state == Installed.Same || state == Installed.Newer ? installed : entry.version;
                if (!PackSupports(resolved, minimum, maximum) || !PackSupports(resolved, required, null))
                {
                    problems.Add("Unsupported version for " + id + ". The pack needs a compatibility review.");
                    return;
                }
                if (!visited.Add(id)) return;
                visiting.Add(id);
                foreach (string dependency in entry.dependencies)
                {
                    entry.dependencyVersions.TryGetValue(dependency, out string needed);
                    Visit(dependency, needed, depth + 1);
                }
                visiting.Remove(id);
                if (state == Installed.No || state == Installed.Older) planned.Add(entry);
            }
            foreach (var member in pack.members) Visit(member.id, member.minVersion, 0);
            errors = problems.Distinct().ToList();
            return planned;
        }
    }
}
