// HangarWindowCrew.cs
// HangarWindow: equipping a crew pilot's ship (remake, SavedGameRules.Crew, Data.Crew; part of the partial HangarWindow,
// its fields are in HangarWindow.cs). The Crew screen's EQUIP SHIP (CrewScreen, StationMenu.EquipCrewShip) opens the
// hangar on the Ship tab with their ship in the flown ship's place (Crew.BeginEdit): gear moves between it and the
// player's hold, the Store sells and buys for it and a ship bought there replaces theirs on trade-in. Back closes the
// hangar and returns to the Crew screen; closing puts the player's own ship back.

using GoF2Remake.Data;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class HangarWindow
    {
        static string X(string key, string fallback) => Localization.Extra(key, fallback);

        /// <summary>The crew pilot whose ship the hangar works on, null = the player's own.</summary>
        public CrewMember EquippingMember => crewEquipping ? Crew.EditingMember : null;

        /// <summary>The Ship tab on the crew pilot's ship (already in place: CrewScreen's preview).</summary>
        public void BeginCrewEquip()
        {
            crewEquipping = Crew.EditingMember != null && Crew.EditingMember.id > 0;
            SetTab(Tab.Ship);
            if (crewEquipping)
                menu.ShowToast(string.Format(X("crewEquipping", "Equipping {0}'s {1}: mount items from your hold, or buy them a new ship in the Shop. Back returns to the crew."),
                    Crew.EditingMember.name, ItemInfo.ShipName(Session.ShipIndex)));
        }

        /// <summary>The pilot whose hold the Store shows (the Crew screen's HOLD), null = none.</summary>
        public CrewMember CrewHoldMember => crewHold;

        /// <summary>The hangar's Store as the crew pilot's hold: TAKE into the player's hold, STORE into theirs (their room).</summary>
        public void BeginCrewHold(CrewMember m)
        {
            crewHold = m;
            hangar = MakeHangar();
            tabShop.text = string.Format(X("crewHoldTitle", "{0}'s hold"), m.name).UiCaps();
            tab = Tab.Ship;   // (SetTab returns early on the tab already shown)
            SetTab(Tab.Shop);
            tabShip.style.display = tabBlueprints.style.display = DisplayStyle.None;   // its only tab (back with Close)
            // "With": the other side, the player's hold or another crew pilot's (only with more than one pilot)
            if (crewWithButton == null)
            {
                crewWithButton = new Button { focusable = false };
                crewWithButton.AddToClassList("hangar-tab");
                crewWithButton.AddToClassList("gof-semibold");
                crewWithButton.clicked += () => { menu.PlayRelease(); NextCrewPartner(); };
                tabBlueprints.parent.Insert(tabBlueprints.parent.IndexOf(tabBlueprints) + 1, crewWithButton);
            }
            Crew.EndCargoSwap();
            RefreshCrewWith();
            menu.ShowToast(string.Format(X("crewHoldHint", "{0}'s hold: {1} / {2} t. TAKE moves to your hold, STORE to theirs."),
                m.name, Crew.HoldLoad(m), Crew.HoldOf(level.Database, m)));
        }

        /// <summary>"With" steps on: you, then each other pilot, then you again; their hold stands in for the player's.</summary>
        void NextCrewPartner()
        {
            if (crewHold == null) return;
            var others = Session.CrewMembers.FindAll(c => c != crewHold);
            int at = Crew.CargoPartner == null ? -1 : others.IndexOf(Crew.CargoPartner);
            Crew.SwapCargoWith(at + 1 < others.Count ? others[at + 1] : null);
            RefreshCrewWith();
            Rebuild();
        }

        void RefreshCrewWith()
        {
            if (crewWithButton == null) return;
            bool show = crewHold != null && Session.CrewMembers.Count > 1;
            crewWithButton.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            crewWithButton.text = string.Format(X("crewHoldWith", "With: {0}"),
                Crew.CargoPartner != null ? Crew.CargoPartner.name : X("crewHoldYou", "your hold")).UiCaps() + "  ›";
        }

        /// <summary>The station's stock, or a crew pilot's hold as a storage (crew hold mode).</summary>
        Hangar MakeHangar()
        {
            if (crewHold == null) return new Hangar(level.Database, level.Stock);
            var stock = new StationStock { station = level.Stock.station, items = crewHold.cargo };
            return new Hangar(level.Database, stock) { TransferTo = crewHold };
        }

        /// <summary>The player's own ship back on the pad.</summary>
        void EndCrewPreview()
        {
            crewEquipping = false;
            if (Crew.Editing == null) return;
            Crew.EndEdit();
            level.ReplacePlayerShip(Session.ShipIndex);
        }
    }
}
