using System;
using System.Collections.Generic;
using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Lightweight static service locator connecting runtime TacOps modules without direct assembly coupling.
    /// </summary>
    public static class TacOpsServices
    {
        private static readonly Dictionary<Type, object> Services = new Dictionary<Type, object>(16);
        private static readonly List<IRadarTrackable> RadarRegistry = new List<IRadarTrackable>(32);

        public static ITacOpsAudio Audio { get; private set; }
        public static ITacOpsVfx Vfx { get; private set; }
        public static IGameLoopController GameLoop { get; private set; }
        public static IArmoryShopController ArmoryShop { get; private set; }
        public static IReadOnlyList<IRadarTrackable> RadarTrackables => RadarRegistry;

        public static void Register<T>(T instance) where T : class
        {
            if (instance == null)
            {
                Unregister<T>();
                return;
            }

            Services[typeof(T)] = instance;

            if (instance is ITacOpsAudio audio) Audio = audio;
            if (instance is ITacOpsVfx vfx) Vfx = vfx;
            if (instance is IGameLoopController loop) GameLoop = loop;
            if (instance is IArmoryShopController shop) ArmoryShop = shop;
        }

        public static void Unregister<T>(T expectedInstance = null) where T : class
        {
            Type key = typeof(T);
            if (expectedInstance != null && Services.TryGetValue(key, out object current) && !ReferenceEquals(current, expectedInstance))
            {
                return;
            }

            Services.Remove(key);

            if (key == typeof(ITacOpsAudio) && (expectedInstance == null || ReferenceEquals(Audio, expectedInstance)))
            {
                Audio = null;
            }
            if (key == typeof(ITacOpsVfx) && (expectedInstance == null || ReferenceEquals(Vfx, expectedInstance)))
            {
                Vfx = null;
            }
            if (key == typeof(IGameLoopController) && (expectedInstance == null || ReferenceEquals(GameLoop, expectedInstance)))
            {
                GameLoop = null;
            }
            if (key == typeof(IArmoryShopController) && (expectedInstance == null || ReferenceEquals(ArmoryShop, expectedInstance)))
            {
                ArmoryShop = null;
            }
        }

        public static bool TryGet<T>(out T service) where T : class
        {
            if (Services.TryGetValue(typeof(T), out object raw) && raw is T typed)
            {
                service = typed;
                return true;
            }

            service = null;
            return false;
        }

        public static T Get<T>() where T : class
        {
            return TryGet(out T service) ? service : null;
        }

        public static void RegisterRadarTrackable(IRadarTrackable trackable)
        {
            if (trackable == null || RadarRegistry.Contains(trackable)) return;
            RadarRegistry.Add(trackable);
        }

        public static void UnregisterRadarTrackable(IRadarTrackable trackable)
        {
            if (trackable == null) return;
            RadarRegistry.Remove(trackable);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetAll()
        {
            Services.Clear();
            RadarRegistry.Clear();
            Audio = null;
            Vfx = null;
            GameLoop = null;
            ArmoryShop = null;
        }
    }
}
