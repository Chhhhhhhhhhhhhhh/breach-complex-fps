using System;
using UnityEngine;

namespace TacOps.Contracts
{
    // UI order. The LAN protocol uses separate, stable map identifiers.
    public static class TacOpsMapCatalog
    {
        public const string BreachHouseSceneName = "BreachHouse";
        public const string HarborDepotSceneName = "HarborDepot";
        public const string KillhouseSceneName = "Killhouse_Main";

        public const string SummitLineSceneName = "SummitLine";
        public const string LastFerrySceneName = "LastFerry";
        public const string BlackoutSceneName = "Blackout";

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

        public static readonly MapEntry HarborDepot = new MapEntry(
            HarborDepotSceneName,
            "7号港务货场 [大型三线]",
            "HARBOR DEPOT [3-LANE FFA]",
            "112m大型三线港口 · 集装箱与载具掩体 · 全员自由乱斗",
            "112M 3-LANE PORT · VEHICLES & CONTAINERS · FFA BRAWL",
            true);

        public static readonly MapEntry KillhouseMain = new MapEntry(
            KillhouseSceneName,
            "靶场",
            "Firing Range",
            "固定靶与移动靶",
            "Stationary and moving targets",
            false);

        public static readonly MapEntry SummitLine = new MapEntry(
            SummitLineSceneName,
            "雪岭索道", "Summit Line",
            "临崖栈道    /    双层索道站", "Cliff walk   /   Two-level terminal", true);

        public static readonly MapEntry LastFerry = new MapEntry(
            LastFerrySceneName,
            "末班渡轮", "Last Ferry",
            "渡轮车舱    /    双侧登船桥", "Car deck   /   Twin gangways", true);

        public static readonly MapEntry Blackout = new MapEntry(
            BlackoutSceneName,
            "雨夜断桥", "Blackout",
            "下沉河岸    /    高架街区", "Riverwalk   /   Broken overpass", true);

        public static readonly MapEntry[] AllMaps =
        {
            HarborDepot,
            KillhouseMain,
            SummitLine,
            LastFerry,
            Blackout
        };

        public static int IndexOf(string sceneName)
        {
            for (int i = 0; i < AllMaps.Length; i++)
                if (string.Equals(AllMaps[i].SceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        public static bool IsRange(string sceneName) => IsKillhouse(sceneName);
        public static bool IsDistrict(string sceneName) => IndexOf(sceneName) >= 2;
        public static string SectorCode(int index) => index switch
        {
            2 => "09", 3 => "07", 4 => "03", _ => string.Empty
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

        public static string ResolveLoadableSceneName(string requestedSceneName)
        {
            int index = IndexOf(requestedSceneName);
            if (index >= 0 && IsSceneLoadable(AllMaps[index].SceneName)) return AllMaps[index].SceneName;
            foreach (var map in AllMaps)
                if (IsSceneLoadable(map.SceneName)) return map.SceneName;
            return HarborDepotSceneName;
        }

        public static MapEntry FindBySceneName(string sceneName)
        {
            int index = IndexOf(sceneName);
            return index >= 0 ? AllMaps[index] : HarborDepot;
        }

        public static string GetAlternateSceneName(string currentSceneName)
        {
            int index = IndexOf(currentSceneName);
            for (int step = 1; step <= AllMaps.Length; step++)
            {
                string candidate = AllMaps[(index + step) % AllMaps.Length].SceneName;
                if (IsSceneLoadable(candidate)) return candidate;
            }
            return HarborDepotSceneName;
        }
    }
}
