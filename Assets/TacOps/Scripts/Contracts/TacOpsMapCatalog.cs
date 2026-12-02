using System;

namespace TacOps.Contracts
{
    /// <summary>
    /// Frozen 2-map registry for OPERATION: IRON KILLHOUSE + BREACH HOUSE physics destruction sandbox.
    /// Keeps Killhouse_Main.unity 100% preserved while highlighting BreachHouse.unity as the default showcase arena.
    /// </summary>
    public static class TacOpsMapCatalog
    {
        public const string BreachHouseSceneName = "BreachHouse";
        public const string KillhouseSceneName = "Killhouse_Main";

        public readonly struct MapEntry
        {
            public readonly string SceneName;
            public readonly string DisplayNameZh;
            public readonly string DisplayNameEn;
            public readonly string SubtitleZh;
            public readonly string SubtitleEn;
            public readonly bool IsPhysicsSandbox;

            public MapEntry(
                string sceneName,
                string displayNameZh,
                string displayNameEn,
                string subtitleZh,
                string subtitleEn,
                bool isPhysicsSandbox)
            {
                SceneName = sceneName;
                DisplayNameZh = displayNameZh;
                DisplayNameEn = displayNameEn;
                SubtitleZh = subtitleZh;
                SubtitleEn = subtitleEn;
                IsPhysicsSandbox = isPhysicsSandbox;
            }
        }

        public static readonly MapEntry BreachHouse = new MapEntry(
            BreachHouseSceneName,
            "破坏工坊 [大型乱斗]",
            "BREACH HOUSE [FFA BRAWL]",
            "全员乱斗 · 物理破坏 · 补给站购枪与护甲",
            "FREE-FOR-ALL BRAWL · DESTRUCTION · ARMORY SHOP",
            true);

        public static readonly MapEntry KillhouseMain = new MapEntry(
            KillhouseSceneName,
            "钢铁杀戮屋 [经典靶场]",
            "IRON KILLHOUSE [CLASSIC]",
            "经典日间靶场 · 全员自由乱斗",
            "CLASSIC DAYLIGHT RANGE · FREE-FOR-ALL BRAWL",
            false);

        public static readonly MapEntry[] AllMaps =
        {
            BreachHouse,
            KillhouseMain
        };

        public static bool IsBreachHouse(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName)
                && string.Equals(sceneName, BreachHouseSceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsKillhouse(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName)
                && string.Equals(sceneName, KillhouseSceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static MapEntry FindBySceneName(string sceneName)
        {
            if (IsBreachHouse(sceneName))
            {
                return BreachHouse;
            }
            return KillhouseMain;
        }

        public static string GetAlternateSceneName(string currentSceneName)
        {
            return IsBreachHouse(currentSceneName) ? KillhouseSceneName : BreachHouseSceneName;
        }
    }
}
