// PlayerLevel.cs
// Remake (the user's request 2026-11-29: the player's level was hard to find; the original shows it only in the Status
// window, Status::checkForLevelUp announces nothing): the level and the XP to the next one as one line (the station's
// funds, the Status window), and a notice when it goes up (the station's toast, the flight HUD's message plate).

using GoF2Remake.Data;

namespace GoF2Remake.UI
{
    public static class PlayerLevel
    {
        static string X(string key, string english) => Localization.Extra(key, english);

        /// <summary>"Level 7 · 12 XP to level 8", or "Level 20 (max)".</summary>
        public static string Line()
        {
            int rank = Session.Rank;
            if (rank >= Session.MaxRank) return string.Format(X("levelMax", "Level {0} (max)"), rank);
            return string.Format(X("levelNext", "Level {0} · {1} XP to level {2}"), rank, Session.RankStartXp(rank + 1) - Session.Xp, rank + 1);
        }

        /// <summary>The level-up notice when the level rose since the last look, else null. The first look after a new
        /// game or a load only takes the level (Session.LevelSeen); a lower one (the Debug pages) is taken quietly too.</summary>
        public static string LevelUp()
        {
            int rank = Session.Rank;
            if (Session.LevelSeen < 0 || rank <= Session.LevelSeen) { Session.LevelSeen = rank; return null; }
            Session.LevelSeen = rank;
            return string.Format(X("levelUp", "Level up! You're now level {0}."), rank);
        }
    }
}
