using UnityEngine;

namespace TacOps.Core
{
    // Scene previews still use the original three photographs. The actual sky
    // is resolved once for the round, never on hover or when opening a menu.
    public static class EncoreWeather
    {
        public const int Count = 8;
        const string Prefix = "Encore.Weather.2.";
        static readonly string[] Chinese = { "地图原景", "晴天", "阵雨", "多云", "薄雾", "暴雨", "飘雪", "晨曦" };
        static readonly string[] English = { "Signature", "Clear", "Showers", "Cloudy", "Mist", "Heavy rain", "Snow", "Dawn" };
        static readonly System.Random Seeds = new System.Random();
        internal static int Revision { get; private set; }

        // Unity's Windows preferences are shared by all windows under the
        // same user. Keep this running instance's choices stable until edited.
        static int? enabled, randomize, fixedId;
        static int Read(ref int? entry, string key)
        {
            entry ??= PlayerPrefs.GetInt(Prefix + key, 1);
            return entry.Value;
        }

        static void Save(ref int? entry, string key, int value)
        {
            if (Read(ref entry,key) == value) return;
            entry = value;
            PlayerPrefs.SetInt(Prefix + key, value);
            PlayerPrefs.Save();
            Revision++;
        }

        public static bool Enabled
        {
            get => Read(ref enabled,"Enabled") != 0;
            set => Save(ref enabled,"Enabled",value ? 1 : 0);
        }
        public static bool Randomize
        {
            get => Read(ref randomize,"Random") != 0;
            set => Save(ref randomize,"Random",value ? 1 : 0);
        }
        public static int Fixed
        {
            get => Mathf.Clamp(Read(ref fixedId,"Fixed"),0,Count - 1);
            set => Save(ref fixedId,"Fixed",Mathf.Clamp(value,0,Count - 1));
        }

        public static string Name(int id, bool english) =>
            (english ? English : Chinese)[Mathf.Clamp(id, 0, Count - 1)];

        public static int Preview => !Enabled ? 1 : Randomize ? 0 : Fixed switch
        {
            0 or 7 => 0, 1 or 3 => 1, _ => 2
        };

        // Reserve the low IDs for fixed conditions. A seed recreates the entire
        // forecast without consuming any gameplay or AI random numbers.
        public static int NewPlan() => !Enabled ? 1 : Randomize ? Seeds.Next(1000, int.MaxValue) : Fixed;
    }

    internal sealed class WeatherForecast
    {
        // Permitted successors. Leave a storm through showers, and move
        // between rain and snow through a dry, cloudy or misty interval.
        static readonly int[][] Next = {
            new[] { 3, 4, 1 }, new[] { 3, 3, 7, 0, 4 }, new[] { 5, 3, 4 },
            new[] { 2, 1, 4, 0, 2, 6 }, new[] { 7, 2, 3, 6, 7 },
            new[] { 2 }, new[] { 3, 4 }, new[] { 1, 3, 4 }
        };
        internal const float Transition = 36f;
        internal int From { get; private set; }
        internal int To { get; private set; }
        internal float Begin { get; private set; }
        internal float End { get; private set; }
        internal int Plan { get; private set; }
        int site;
        uint state;

        int Pick(int size)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)((state >> 8) % (uint)size);
        }

        internal void Start(int plan, int location)
        {
            Plan = plan;
            site = location;
            state = (uint)plan;
            if (plan < 1000)
            {
                From = To = Mathf.Clamp(plan, 0, EncoreWeather.Count - 1);
                Begin = End = float.PositiveInfinity;
                return;
            }
            // Snowfall is common on the ridge and rare at the waterfront.
            int first = Pick(10);
            To = first >= 8 ? (site == 9 ? 6 : 0) : first;
            if (site != 9 && To == 6 && Pick(3) != 0) To = 3;
            if (site == 9 && To == 5) To = 6;
            From = To;
            End = 0;
            Advance();
        }

        void Advance()
        {
            int previous = From;
            From = To;
            var candidates = Next[From];
            for (int i = 0; i < 6; ++i)
            {
                To = candidates[Pick(candidates.Length)];
                if (From == 0 && site == 3) To = Pick(2) == 0 ? 2 : 3;
                if (From == 0 && site == 9) To = Pick(2) == 0 ? 6 : 3;
                if (site != 9 && To == 6 && Pick(4) != 0) To = From == 3 ? 4 : 3;
                if (site == 9 && To == 5) To = 4;
                if (previous != To || candidates.Length == 1) break;
            }
            Begin = End + 62f + Pick(42);
            End = Begin + Transition;
        }

        internal float At(float seconds)
        {
            while (seconds >= End) Advance();
            return seconds <= Begin ? 0 : Mathf.Clamp01((seconds - Begin) / Transition);
        }
    }
}
