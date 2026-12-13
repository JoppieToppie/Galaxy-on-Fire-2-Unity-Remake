using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ModPackTests
    {
        static ModCatalog.Entry Entry(string id, string version = "1.0") =>
            new ModCatalog.Entry { id = id, version = version, owner = "Author" };
        static ModCatalog.Pack Pack(params string[] ids) => new ModCatalog.Pack
        {
            id = "test", members = ids.Select(id => new ModCatalog.PackMember { id = id, minVersion = "1.0" }).ToList()
        };

        [Test]
        public void LegacyCatalogAndForeignPackMembersAreHandled()
        {
            Assert.IsEmpty(ModCatalog.ParsePacks("{\"format\":1,\"mods\":[]}", Array.Empty<ModCatalog.Entry>()));
            string json = "{\"packs\":[{\"id\":\"test\",\"owner\":\"Other\",\"name\":\"Test\",\"description\":\"Test\",\"gameVersions\":\"1\",\"loadOrder\":\"a\",\"tested\":\"yes\",\"members\":[{\"id\":\"a\",\"minVersion\":\"1.0\"}]}]}";
            Assert.IsEmpty(ModCatalog.ParsePacks(json, new[] { Entry("a") }));
        }

        [Test]
        public void PackPlansDependenciesOnceAndSkipsCurrentMembers()
        {
            var a = Entry("a"); var b = Entry("b"); var core = Entry("core");
            a.dependencies.Add("core"); b.dependencies.Add("core");
            var plan = ModCatalog.PlanPack(Pack("a", "b"), new[] { a, b, core },
                id => id == "a" ? "1.0" : null, "1.0", out var errors);
            Assert.IsEmpty(errors);
            CollectionAssert.AreEqual(new[] { "core", "b" }, plan.Select(entry => entry.id));
        }

        [Test]
        public void RetryingPartialInstallOnlyPlansMissingMembers()
        {
            var plan = ModCatalog.PlanPack(Pack("a", "b"), new[] { Entry("a"), Entry("b") },
                id => id == "a" ? "1.2" : null, "1.0", out var errors);
            Assert.IsEmpty(errors);
            CollectionAssert.AreEqual(new[] { "b" }, plan.Select(entry => entry.id));
        }

        [Test]
        public void CyclesUnsupportedGameAndUnsupportedMemberVersionsRefuseInstallation()
        {
            var a = Entry("a"); var b = Entry("b");
            a.dependencies.Add("b"); b.dependencies.Add("a");
            var pack = Pack("a"); pack.minGameVersion = "2.0";
            ModCatalog.PlanPack(pack, new[] { a, b }, _ => null, "1.0", out var errors);
            Assert.AreEqual(2, errors.Count);
            pack = Pack("a"); pack.members[0].maxVersion = "1.1";
            ModCatalog.PlanPack(pack, new[] { Entry("a", "1.2") }, _ => null, "1.0", out errors);
            Assert.IsNotEmpty(errors);
        }

        [Test]
        public void NewerInstalledDependencySatisfiesThePackWithoutADowngrade()
        {
            var member = Entry("a"); member.dependencies.Add("core"); member.dependencyVersions["core"] = "2.0";
            var plan = ModCatalog.PlanPack(Pack("a"), new[] { member, Entry("core") },
                id => id == "core" ? "2.0" : null, "1.0", out var errors);
            Assert.IsEmpty(errors);
            CollectionAssert.AreEqual(new[] { "a" }, plan.Select(entry => entry.id));
        }

        [Test]
        public void UnknownDependencyIsRefusedAndInstalledDependencyIsAccepted()
        {
            var a = Entry("a"); a.dependencies.Add("missing"); a.dependencyVersions["missing"] = "2.0";
            ModCatalog.PlanPack(Pack("a"), new[] { a }, _ => null, "1.0", out var errors);
            Assert.IsNotEmpty(errors);
            ModCatalog.PlanPack(Pack("a"), new[] { a }, id => id == "missing" ? "2.0" : null, "1.0", out errors);
            Assert.IsEmpty(errors);
        }
    }
}
