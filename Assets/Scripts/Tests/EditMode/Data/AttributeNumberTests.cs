// AttributeNumberTests.cs
// The remake's own item attributes (numbers 100 and up; 0-99 are the original game's) are plain numbers picked by hand in
// many classes. Two features picking the same one went unnoticed until a merge (2026-12-01: the cargo spoofer's chance and
// the repair bots' hull rate both 146). This fails when two attribute constants, or two stat names of items.json, share a
// number. A new attribute takes FreeNumber: one past the highest in use (gaps may be read straight from data files).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class AttributeNumberTests
    {
        const int RemakeFrom = 100;

        /// <summary>Every `const int ...Attr` / `...Attribute` of the game's assemblies at RemakeFrom or above.</summary>
        static List<(string name, int value)> Constants()
        {
            var l = new List<(string, int)>();
            foreach (var asm in UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies().Where(a => a.GetName().Name.StartsWith("GoF2.") && !a.GetName().Name.Contains("Test")))
            {
                Type[] types;
                try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                    foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                        if (f.IsLiteral && f.FieldType == typeof(int) && (f.Name.EndsWith("Attr") || f.Name.EndsWith("Attribute")))
                        {
                            int v = (int)f.GetRawConstantValue();
                            if (v >= RemakeFrom) l.Add(($"{t.FullName}.{f.Name}", v));
                        }
            }
            return l;
        }

        static Dictionary<string, int> StatNames() =>
            (Dictionary<string, int>)typeof(ItemStats).GetField("Ids", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        [Test]
        public void NoTwoAttributeConstantsShareANumber()
        {
            var clashes = Constants().GroupBy(c => c.value).Where(g => g.Count() > 1)
                .Select(g => $"{g.Key}: {string.Join(", ", g.Select(c => c.name))}").ToList();
            Assert.IsEmpty(clashes, "attribute numbers used twice:\n" + string.Join("\n", clashes) + "\nnext free: " + FreeNumber());
        }

        [Test]
        public void NoTwoStatNamesShareANumber()
        {
            var clashes = StatNames().Where(kv => kv.Value >= RemakeFrom).GroupBy(kv => kv.Value).Where(g => g.Count() > 1)
                .Select(g => $"{g.Key}: {string.Join(", ", g.Select(kv => kv.Key))}").ToList();
            Assert.IsEmpty(clashes, "items.json stat names on the same attribute:\n" + string.Join("\n", clashes));
        }

        /// <summary>The number for a new remake attribute: one past the highest any constant or stat name uses.</summary>
        public static int FreeNumber() => Constants().Select(c => c.value).Concat(StatNames().Values).DefaultIfEmpty(RemakeFrom - 1).Max() + 1;
    }
}
