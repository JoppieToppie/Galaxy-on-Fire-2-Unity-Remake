using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class ModBrowser
    {
        bool showPacks, installingPack;
        string selectedPack;
        Button modsView, packsView;
        VisualElement packMembers;

        void BuildPackViews(VisualElement parent)
        {
            parent.style.flexWrap = Wrap.Wrap;
            var views = new VisualElement { style = { flexDirection = FlexDirection.Row, width = Length.Percent(100), flexShrink = 0 } };
            parent.Add(views);
            modsView = ActionButton(views, T("modsViewMods", "Mods"), () => { showPacks = false; Rebuild(); }, "tab-button");
            packsView = ActionButton(views, T("modsViewPacks", "Mod Packs"), () => { showPacks = true; Rebuild(); }, "tab-button");
            // The detail container is built later in the constructor.
        }

        void RefreshPackViews()
        {
            modsView.EnableInClassList("tab-button--active", !showPacks);
            packsView.EnableInClassList("tab-button--active", showPacks);
            if (packMembers != null) return;
            var members = new ScrollView(ScrollViewMode.Vertical);
            packMembers = members;
            members.style.flexShrink = 0;
            members.contentContainer.style.flexShrink = 0;
            // Match the docked menu's explicit viewport sizing; maxHeight alone collapses an auto-height ScrollView.
            members.contentContainer.RegisterCallback<GeometryChangedEvent>(_ =>
                members.style.height = Mathf.Min(members.contentContainer.layout.height, 180));
            packMembers.style.maxHeight = 180;
            packMembers.AddToClassList("mods-pack-members");
            detail.Insert(detail.IndexOf(progress), packMembers);
        }

        ModCatalog.Pack SelectedPack => ModCatalog.Packs.FirstOrDefault(pack => pack.id == selectedPack);

        void RebuildPacks()
        {
            list.Clear();
            onlineRows.Clear();
            string query = search.value?.Trim() ?? "";
            var available = ModCatalog.Status == ModCatalog.State.Ready ? ModCatalog.Packs : Array.Empty<ModCatalog.Pack>();
            var packs = available.Where(pack => query.Length == 0 || Has(pack.Name, query)
                || Has(pack.Description, query) || Has(pack.owner, query) || Has(pack.author, query))
                .OrderBy(pack => pack.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (!packs.Any(pack => pack.id == selectedPack)) selectedPack = packs.FirstOrDefault()?.id;
            foreach (var pack in packs)
            {
                var row = new Button(() => { click(); selectedPack = pack.id; RefreshPack(); });
                row.AddToClassList("mods-row");
                var labels = Add(row, new VisualElement { pickingMode = PickingMode.Ignore }, "mods-row-text");
                Add(labels, new Label(pack.Name) { pickingMode = PickingMode.Ignore }, "mods-row-name");
                Add(labels, new Label((pack.author ?? pack.owner) + " · " + pack.members.Count) { pickingMode = PickingMode.Ignore }, "mods-row-sub");
                hookFocus(row);
                row.RegisterCallback<FocusInEvent>(_ => { selectedPack = pack.id; RefreshPack(); });
                list.Add(row);
                onlineRows[pack.id] = row;
            }
            empty.text = ModCatalog.Status == ModCatalog.State.Failed ? ModCatalog.Error
                : ModCatalog.Status != ModCatalog.State.Ready ? T("modsCatalogLoading", "Loading the mod catalog…")
                : T("modsPacksEmpty", "No mod packs match. Packs appear after catalog maintainer approval.");
            empty.style.display = packs.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            sortButton.text = T("modsSortName", "Name").UiCaps();
            RefreshPack();
        }

        void RefreshPack()
        {
            var pack = SelectedPack;
            count.text = string.Format(T("modsPackCount", "{0} mod packs"), ModCatalog.Packs.Count);
            note.text = T("modsPacksNote", "Author-curated configurations reviewed by catalog maintainers.");
            detail.style.visibility = pack != null ? Visibility.Visible : Visibility.Hidden;
            if (pack == null) return;
            preview.style.display = DisplayStyle.None;
            packMembers.style.display = DisplayStyle.Flex;
            name.text = pack.Name;
            meta.text = (pack.author ?? pack.owner) + " · " + pack.id + "\n" + pack.gameVersions;
            description.text = pack.Description + "\n\n" + pack.loadOrder + "\n" + pack.tested;
            var plan = ModCatalog.PlanPack(pack, ModCatalog.Mods, id => ModManager.Find(id)?.Version,
                Application.version, out var errors);
            var messages = new List<string>(errors);
            packMembers.Clear();
            foreach (var member in pack.members)
            {
                var entry = ModCatalog.Find(member.id);
                if (entry == null) continue;
                var state = ModCatalog.StateOf(entry);
                string status = state == ModCatalog.Installed.No ? T("modsPackMissing", "Missing")
                    : state == ModCatalog.Installed.Older ? T("modsBadgeUpdate", "Update") : T("modsBadgeInstalled", "Installed");
                ActionButton(packMembers, entry.Name + " · " + status, () =>
                {
                    showPacks = false;
                    search.SetValueWithoutNotify("");
                    onlineSelected = entry.id;
                    Rebuild();
                });
                if (failures.TryGetValue(member.id, out string error)) messages.Add(entry.Name + " · " + error);
            }
            foreach (var dependency in plan)
                if (failures.TryGetValue(dependency.id, out string error) && !pack.members.Any(member => member.id == dependency.id))
                    messages.Add(dependency.Name + " · " + error);
            problems.text = string.Join("\n", messages);
            problems.style.display = messages.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            installButton.style.display = DisplayStyle.Flex;
            installButton.text = T("modsInstallPack", "Install Pack").UiCaps();
            installButton.SetEnabled(ModCatalog.Status == ModCatalog.State.Ready && !ModCatalog.Busy && plan.Count > 0 && errors.Count == 0);
            onlineToggle.style.display = DisplayStyle.None;
            cancelButton.style.display = ModCatalog.Busy ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var row in onlineRows) row.Value.EnableInClassList("mods-row--selected", row.Key == pack.id);
            RefreshProgress();
        }

        void InstallPack()
        {
            var pack = SelectedPack;
            if (pack == null || ModCatalog.Status != ModCatalog.State.Ready || ModCatalog.Busy) return;
            var plan = ModCatalog.PlanPack(pack, ModCatalog.Mods, id => ModManager.Find(id)?.Version,
                Application.version, out var errors);
            if (errors.Count > 0) { notice(T("modsInstallPack", "Install Pack"), string.Join("\n", errors)); return; }
            if (plan.Count == 0) return;
            string summary = string.Join("\n", plan.Select(entry => entry.Name + " · " +
                (ModCatalog.StateOf(entry) == ModCatalog.Installed.No ? T("modsPackMissing", "Missing") : T("modsBadgeUpdate", "Update"))));
            ask(T("modsInstallPack", "Install Pack"), summary + "\n\n" +
                T("modsPackEnable", "New mods are installed turned off. Review each mod and its script permission, then enable them in the recommended load order."), () =>
            {
                // The catalog or installed versions may have changed while confirmation was open.
                var approved = ModCatalog.Packs.FirstOrDefault(item => item.id == pack.id);
                if (approved == null || ModCatalog.Status != ModCatalog.State.Ready || ModCatalog.Busy) { RefreshPack(); return; }
                var current = ModCatalog.PlanPack(approved, ModCatalog.Mods, id => ModManager.Find(id)?.Version,
                    Application.version, out var changed);
                if (changed.Count > 0 || !current.Select(entry => entry.id + "@" + entry.version)
                    .SequenceEqual(plan.Select(entry => entry.id + "@" + entry.version)))
                {
                    notice(T("modsInstallPack", "Install Pack"), T("modsPackChanged", "The pack or installed versions changed. Review the installation summary again."));
                    RefreshPack();
                    return;
                }
                installingPack = true;
                installQueue.Clear();
                foreach (var entry in current) installQueue.Enqueue(entry);
                NextInstall();
            });
        }
    }
}
