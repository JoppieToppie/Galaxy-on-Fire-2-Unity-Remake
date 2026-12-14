// CooldownView.cs
// Remake-only: the booster's and the cloak's recharge for keyboard and controller play, under the status bars next to the
// secondary weapon's plate. The original shows the boost charge only on its touch button (Hud::draw 18: the button's alpha)
// and the cloak's in the quick menu's entry (getCloakRechargeRate); with keys or a pad neither is on screen. Each is the
// equipment's own shop icon (GoF2Icons/item_NNN), lit from the left as it recharges (booster: FlightModel
// BoostRechargePercent, dim while boosting; cloak: Cloak.ChargeRate / RechargeRate, dim while cloaked) and lit with a short
// flash once it is ready. Hidden in touch mode (the touch buttons show it) and without the equipment.
// Remake (players' suggestion): the icon sweeps left to right: the part not yet recharged is see-through (a dark shade
// over the right), the whole icon opaque when ready; while the device runs (boosting, cloaked, the time extender slowing
// the world) the lit part drains with what is left, with a cyan edge. The time extender (category 26) has its slot too,
// and each active device (PlayerDevices: GoF3's, mod items) its own after it (the strike charge lights up as it charges).
// Remake (2026-11-13, Chorus's Rites): a Rite's slot sweeps with the Void energy toward its cost (PlayerDevices.Charge), and
// the pool itself follows the slots as pips (Chorus's PlayerEnergyWidget segments): the regular ones amber, the one growing
// back filled from the left, the bonus ones cyan; then the Void Crystals aboard that feed the regrowth (red with none).
// Remake (a player's wish, 2026-10-18): the first slot is the selected secondary weapon's icon, lit as it reloads
// (WeaponSystem.SecondaryReload); shown as its plate is (ammo left, not in the turret view).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed class CooldownView
    {
        const int BoosterCategory = 14, TimeExtenderCategory = 26;
        const float FlashSeconds = 0.6f;

        sealed class Slot
        {
            public VisualElement root, shade;
            public int item = -1;
            public bool wasReady = true;
            public float flashUntil;
        }

        readonly VisualElement row;
        readonly Slot secondary, turret, injector, extender, cloak, boost;
        readonly List<Slot> devices = new List<Slot>();
        VisualElement rite;
        Label fuel;
        readonly List<VisualElement> pips = new List<VisualElement>();

        public CooldownView(VisualElement parent)
        {
            row = new VisualElement { name = "cooldowns", pickingMode = PickingMode.Ignore };
            row.AddToClassList("cooldowns");
            parent.Add(row);
            secondary = Make();
            turret = Make();   // remake (#314): the auto turret on / off
            injector = Make();
            extender = Make();
            cloak = Make();
            boost = Make();
        }

        Slot Make()
        {
            var s = new Slot { root = new VisualElement { pickingMode = PickingMode.Ignore } };
            s.root.AddToClassList("cooldown");
            s.shade = new VisualElement { pickingMode = PickingMode.Ignore };
            s.shade.AddToClassList("cooldown-shade");
            s.root.Add(s.shade);
            row.Add(s.root);
            return s;
        }

        /// <summary>Each frame. 'shown' = keyboard / controller flight with the HUD up.</summary>
        public void Update(Database db, ShipController ship, PlayerCloak playerCloak, TimeExtender timeExtender, PlayerDevices playerDevices,
                           WeaponSystem weapons, bool shown, PlayerTurret autoTurret = null, PlayerHealth health = null)
        {
            bool armed = shown && weapons != null && weapons.SelectedSecondary >= 0 && weapons.SecondaryAmmo > 0 && !weapons.TurretView;
            float reload = armed ? weapons.SecondaryReload : 1f;
            Set(secondary, armed ? weapons.SelectedSecondary : -1, reload, reload >= 1f, -1f);
            var model = ship != null ? ship.Model : null;
            var booster = shown && model != null && model.HasBooster && db != null ? Shop.FirstMounted(db, BoosterCategory) : null;
            var rules = shown && playerCloak != null ? playerCloak.Rules : null;
            Set(boost, booster != null ? booster.index : -1,
                model == null ? 1f : model.IsBoosting ? 0f : model.BoostRechargePercent, model != null && model.BoostReady,
                model != null && model.IsBoosting ? model.BoostLeftPercent : -1f);
            Set(cloak, rules != null ? rules.item : -1,
                rules == null ? 1f : rules.State == Cloak.Phase.Charging ? rules.ChargeRate : rules.Cloaked ? 0f : rules.RechargeRate,
                rules != null && rules.Available, rules != null && rules.Cloaked ? rules.CloakLeft : -1f);
            var slowItem = shown && timeExtender != null && db != null ? Shop.FirstMounted(db, TimeExtenderCategory) : null;
            Set(extender, slowItem != null ? slowItem.index : -1,
                timeExtender == null ? 1f : timeExtender.Running ? 0f : timeExtender.RechargeRate, timeExtender != null && timeExtender.Ready,
                timeExtender != null && timeExtender.Running ? timeExtender.RunLeft : -1f);
            int injectorItem = shown && health != null ? health.ShieldInjectorItem : -1;
            Set(injector, injectorItem, health != null ? 1f - health.ShieldInjectorCooldownRemaining : 0f,
                health != null && health.ShieldInjectorReady,
                health != null && health.ShieldInjecting ? health.ShieldInjectionProgress : -1f);
            // Remake (#314): the auto turret's icon, lit while it fires on its own, shaded while switched off.
            var auto = shown ? autoTurret : null;
            Set(turret, auto != null ? auto.Item : -1, auto != null && auto.AutoEnabled ? 1f : 0f, auto != null && auto.AutoEnabled, -1f);
            var list = shown && playerDevices != null ? playerDevices.Devices : null;
            int n = list != null ? list.Count : 0;
            while (devices.Count < n) devices.Add(Make());
            for (int i = 0; i < devices.Count; i++)
            {
                if (i >= n) { Set(devices[i], -1, 1f, true, -1f); continue; }
                var d = list[i].rules;
                Set(devices[i], d.item, playerDevices.Charge(list[i]), playerDevices.Ready(list[i]), d.Active ? d.ActiveLeft : -1f);
            }
            ShowVoid(n > 0 ? playerDevices.VoidPool : null);
            row.style.display = armed || booster != null || rules != null || slowItem != null || injectorItem >= 0 || auto != null || n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The Void energy as pips after the slots (none without a Rite).</summary>
        void ShowVoid(VoidEnergy pool)
        {
            if (pool == null) { if (rite != null) rite.style.display = DisplayStyle.None; return; }
            if (rite == null)
            {
                rite = new VisualElement { name = "void-energy", pickingMode = PickingMode.Ignore };
                rite.AddToClassList("void-energy");
                row.Add(rite);
                fuel = new Label { pickingMode = PickingMode.Ignore };
                fuel.AddToClassList("void-fuel");
                rite.Add(fuel);
            }
            fuel.text = Shop.CargoOf(VoidEnergy.VoidCrystalItem) + " t";
            fuel.EnableInClassList("void-fuel--empty", pool.Starved);
            rite.style.display = DisplayStyle.Flex;
            rite.BringToFront();
            int count = pool.maxRegular + pool.Bonus;
            while (pips.Count < count)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("void-pip");
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("void-pip-fill");
                pip.Add(fill);
                rite.Insert(rite.childCount - 1, pip);   // (before the crystals)
                pips.Add(pip);
            }
            for (int i = 0; i < pips.Count; i++)
            {
                var pip = pips[i];
                pip.style.display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= count) continue;
                bool bonus = i >= pool.maxRegular;
                float fill = bonus || i < pool.Regular ? 1f : i == pool.Regular ? pool.Progress : 0f;
                pip.EnableInClassList("void-pip--bonus", bonus);
                pip[0].style.width = Length.Percent(fill * 100f);
            }
        }

        /// <summary>'charge' 0..1 recharging (1 = ready); 'left' 0..1 what is left while the device runs, -1 = not running.</summary>
        static void Set(Slot s, int item, float charge, bool ready, float left)
        {
            if (item < 0) { s.root.style.display = DisplayStyle.None; s.item = -1; s.flashUntil = 0f; s.root.RemoveFromClassList("cooldown--flash"); return; }
            s.root.style.display = DisplayStyle.Flex;
            if (item != s.item)
            {
                s.item = item;
                s.flashUntil = 0f;
                var tex = ItemInfo.ItemIcon(item);
                s.root.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground();
                s.wasReady = ready;
            }
            bool running = left >= 0f;
            float lit = running ? left : ready ? 1f : Mathf.Clamp01(charge);
            s.shade.style.width = Length.Percent((1f - lit) * 100f);   // the shade covers the right, the sweep reveals from the left
            s.root.EnableInClassList("cooldown--running", running);
            s.root.EnableInClassList("cooldown--waiting", !ready);
            if (ready && !s.wasReady) s.flashUntil = Time.unscaledTime + FlashSeconds;
            s.wasReady = ready;
            s.root.EnableInClassList("cooldown--flash", Time.unscaledTime < s.flashUntil);
        }
    }
}
