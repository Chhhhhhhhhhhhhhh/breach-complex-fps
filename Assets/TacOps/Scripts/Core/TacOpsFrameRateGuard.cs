using UnityEngine;
using UnityEngine.SceneManagement;
using TacOps.Contracts;

namespace TacOps.Core
{
    /// <summary>
    /// Persistent runtime frame-rate guard:
    /// 1) Throttles FPS to 30 while the application window is unfocused to stop background CPU/GPU burn.
    /// 2) Automatically caps FPS to 60 in MainMenu (Title), Loadout, Settings, Pause, Armory modal,
    ///    and PostMatch (Victory/Defeat) states so the GPU rests cool (&lt; 40W), and immediately restores
    ///    the player's configured gameplay FPS cap on active gameplay.
    /// 3) Detects broken D3D11 windowed/borderless VSync (when VSync fails to throttle past 1.06x refreshHz)
    ///    and engages a safe software cap clamped to [60, 165] Hz.
    /// </summary>
    public sealed class TacOpsFrameRateGuard : MonoBehaviour
    {
        public const int UnfocusedFpsCap = 30;
        public const int MenuIdleFpsCap = 60;
        private const int VSyncFallbackMinHz = 60;
        private const int VSyncFallbackMaxHz = 165;
        private const float BrokenVSyncTriggerSeconds = 0.65f;

        private static TacOpsFrameRateGuard s_Instance;

        private bool _isFocused = true;
        private bool _vsyncFallbackActive;
        private bool _isArmoryOpen;
        private GameState _currentGameState = GameState.Title;
        private float _smoothedDt = 1f / 60f;
        private float _unboundedTimer;

        public static bool IsVSyncFallbackActive => s_Instance != null && s_Instance._vsyncFallbackActive;
        public static bool IsMenuCapActive => s_Instance != null && s_Instance.ShouldApplyMenuCap();
        public static GameState TrackedGameState => s_Instance != null ? s_Instance._currentGameState : GameState.Title;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void EnsureInstalled()
        {
#if UNITY_WEBGL
            return;
#else
            if (s_Instance != null)
            {
                s_Instance.RebindEventsAndSyncState();
                return;
            }

            GameObject go = new GameObject("TacOps_FrameRateGuard");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<TacOpsFrameRateGuard>();
#endif
        }

        public static void NotifySettingsReapplied()
        {
            if (s_Instance == null)
            {
                return;
            }

            s_Instance._vsyncFallbackActive = false;
            s_Instance._unboundedTimer = 0f;
            s_Instance._smoothedDt = 1f / 60f;
            s_Instance.SubscribeEventsIdempotent();
            s_Instance.ApplyEffectiveFrameCap();
        }

        private void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_Instance = this;
            _isFocused = Application.isFocused;
            RebindEventsAndSyncState();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            SubscribeEventsIdempotent();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnsubscribeEvents();
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _isArmoryOpen = false;
            _unboundedTimer = 0f;
            _smoothedDt = 1f / 60f;
            RebindEventsAndSyncState();
        }

        private void RebindEventsAndSyncState()
        {
            SubscribeEventsIdempotent();
            IGameLoopController loop = TacOpsServices.GameLoop;
            _currentGameState = loop != null ? loop.CurrentState : GameState.Title;
            IArmoryShopController armory = TacOpsServices.ArmoryShop;
            _isArmoryOpen = armory != null && armory.IsShopOpen;
            ApplyEffectiveFrameCap();
        }

        private void SubscribeEventsIdempotent()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;
        }

        private void UnsubscribeEvents()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                _isArmoryOpen = false;
            }

            _unboundedTimer = 0f;
            _smoothedDt = 1f / 60f;
            ApplyEffectiveFrameCap();
        }

        private void HandleArmoryOpenChanged(bool isOpen)
        {
            if (_isArmoryOpen == isOpen)
            {
                return;
            }

            _isArmoryOpen = isOpen;
            _unboundedTimer = 0f;
            ApplyEffectiveFrameCap();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _isFocused = hasFocus;
            _unboundedTimer = 0f;
            _smoothedDt = 1f / 60f;
            ApplyEffectiveFrameCap();
        }

        private void Update()
        {
#if UNITY_WEBGL
            return;
#else
            // Self-heal subscriptions & state if TacOpsEvents.ResetAll() ran during a scene transition.
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != _currentGameState)
            {
                SubscribeEventsIdempotent();
                _currentGameState = loop.CurrentState;
                if (_currentGameState != GameState.Playing)
                {
                    _isArmoryOpen = false;
                }
                _unboundedTimer = 0f;
                ApplyEffectiveFrameCap();
            }

            IArmoryShopController armory = TacOpsServices.ArmoryShop;
            bool armoryOpenNow = armory != null && armory.IsShopOpen;
            if (armoryOpenNow != _isArmoryOpen)
            {
                _isArmoryOpen = armoryOpenNow;
                _unboundedTimer = 0f;
                ApplyEffectiveFrameCap();
            }

            if (!_isFocused || ShouldApplyMenuCap())
            {
                return;
            }

            if (TacOpsGraphicsSettings.CurrentFpsLimit != UserSettingsData.FpsLimitVSync)
            {
                _vsyncFallbackActive = false;
                _unboundedTimer = 0f;
                return;
            }

            if (_vsyncFallbackActive)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0.00001f || dt > 0.25f)
            {
                return;
            }

            _smoothedDt = Mathf.Lerp(_smoothedDt, dt, 0.16f);
            float measuredFps = 1f / Mathf.Max(0.0001f, _smoothedDt);
            int refreshHz = TacOpsGraphicsSettings.GetSafeDisplayRefreshHz();
            int safeClampedCap = Mathf.Clamp(refreshHz, VSyncFallbackMinHz, VSyncFallbackMaxHz);
            int brokenThreshold = Mathf.RoundToInt(refreshHz * 1.06f);

            if (measuredFps > brokenThreshold)
            {
                _unboundedTimer += dt;
                if (_unboundedTimer >= BrokenVSyncTriggerSeconds)
                {
                    _vsyncFallbackActive = true;
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = safeClampedCap;
                }
            }
            else
            {
                _unboundedTimer = Mathf.Max(0f, _unboundedTimer - dt * 2f);
            }
#endif
        }

        private bool ShouldApplyMenuCap()
        {
            if (_isArmoryOpen)
            {
                return true;
            }

            switch (_currentGameState)
            {
                case GameState.Title:
                case GameState.Loadout:
                case GameState.Paused:
                case GameState.Victory:
                case GameState.Defeat:
                    return true;
                default:
                    return false;
            }
        }

        private void ApplyEffectiveFrameCap()
        {
#if !UNITY_WEBGL
            if (!_isFocused)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = UnfocusedFpsCap;
                return;
            }

            if (ShouldApplyMenuCap())
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = MenuIdleFpsCap;
                return;
            }

            if (_vsyncFallbackActive && TacOpsGraphicsSettings.CurrentFpsLimit == UserSettingsData.FpsLimitVSync)
            {
                int refreshHz = TacOpsGraphicsSettings.GetSafeDisplayRefreshHz();
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = Mathf.Clamp(refreshHz, VSyncFallbackMinHz, VSyncFallbackMaxHz);
                return;
            }

            TacOpsGraphicsSettings.ApplyFrameRateOnly(TacOpsGraphicsSettings.CurrentFpsLimit);
#endif
        }
    }
}
