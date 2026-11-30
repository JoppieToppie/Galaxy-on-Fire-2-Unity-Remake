// StationMenuFacility.cs
// Part of StationMenu: the Facility button (remake, Data.Facilities): the station's Facility screen (FacilityScreen),
// where the facility is built, its output collected (only when asked: it never fills the hold by itself) and upgraded.

using GoF2Remake.Data;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class StationMenu
    {
        void OpenFacility()
        {
            if (level == null || level.Station == null || facilityScreen == null || facilityScreen.IsOpen || DialogOpen) return;
            if (RefuseObserver()) return;
            if (!Facilities.Offered(level.Database, level.Station.index)) return;
            CloseHangar();
            crewScreen?.Close();
            lounge?.CloseChat(false);
            if (missions != null && missions.IsOpen) missions.Close();
            if (status != null && status.IsOpen) status.Close();
            if (root.focusController?.focusedElement is VisualElement f) f.Blur();
            facilityScreen.Open();
            BuildHints(InputMode.Current);
        }

        public void OnFacilityClosed()
        {
            Select(facilityButton);
            BuildHints(InputMode.Current);
        }
    }
}
