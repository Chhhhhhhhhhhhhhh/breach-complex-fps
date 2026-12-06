using System;
using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// 3-map registry for Breach Complex:
    /// - BreachHouse: 2-story physics destruction CQB FFA arena (default showcase)
    /// - HarborDepot: 112m x 112m 3-lane military port FFA arena (gracefully falls back to BreachHouse if not yet in build)
    /// - Killhouse_Main: classic daylight tactical range FFA arena
    /// </summary>
    public static class TacOpsMapCatalog
    {
        public const string BreachHouseSceneName = "BreachHouse";
        public const string HarborDepotSceneName = "HarborDepot";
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
            "破坏工坊 [双层破墙]",
            "BREACH HOUSE [2F BREACH]",
            "全员乱斗 · 物理破坏 · 补给站购枪与护甲",
            "FREE-FOR-ALL BRAWL · DESTRUCTION · ARMORY SHOP",
            true);

        public static readonly MapEntry HarborDepot = new MapEntry(
            HarborDepotSceneName,
            "7号港务货场 [大型三线]",
            "HARBOR DEPOT [3-LANE FFA]",
            "112m大型三线港口 · 集装箱与载具掩体 · 全员自由乱斗",
            "112M 3-LANE PORT · VEHICLES & CONTAINERS · FFA BRAWL",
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
            HarborDepot,
            KillhouseMain
        };

        public static bool IsBreachHouse(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName)
                && string.Equals(sceneName, BreachHouseSceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsHarborDepot(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName)
                && string.Equals(sceneName, HarborDepotSceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsKillhouse(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName)
                && string.Equals(sceneName, KillhouseSceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSceneLoadable(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) && Application.CanStreamedLevelBeLoaded(sceneName);
        }

        /// <summary>
        /// Returns the requested scene name when present in build settings; otherwise falls back
        /// cleanly to BreachHouse (or Killhouse_Main) so selecting HarborDepot before its scene
        /// is added to Build Settings never dead-ends deployment.
        /// </summary>
        public static string ResolveLoadableSceneName(string requestedSceneName)
        {
            if (IsSceneLoadable(requestedSceneName))
            {
                return requestedSceneName;
            }

            if (IsSceneLoadable(BreachHouseSceneName))
            {
                return BreachHouseSceneName;
            }

            if (IsSceneLoadable(KillhouseSceneName))
            {
                return KillhouseSceneName;
            }

            return string.IsNullOrEmpty(requestedSceneName) ? BreachHouseSceneName : requestedSceneName;
        }

        public static MapEntry FindBySceneName(string sceneName)
        {
            if (IsHarborDepot(sceneName))
            {
                return HarborDepot;
            }
            if (IsBreachHouse(sceneName))
            {
                return BreachHouse;
            }
            return KillhouseMain;
        }

        public static string GetAlternateSceneName(string currentSceneName)
        {
            if (IsBreachHouse(currentSceneName))
            {
                return IsSceneLoadable(HarborDepotSceneName) ? HarborDepotSceneName : KillhouseSceneName;
            }
            if (IsHarborDepot(currentSceneName))
            {
                return KillhouseSceneName;
            }
            return BreachHouseSceneName;
        }
    }
}
