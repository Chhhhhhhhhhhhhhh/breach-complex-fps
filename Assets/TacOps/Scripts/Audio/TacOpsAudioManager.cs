using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using TacOps.Contracts;

namespace TacOps.Audio
{
    /// <summary>
    /// AAA pooled spatial & adaptive tactical audio engine for OPERATION: IRON KILLHOUSE.
    /// - Implements ITacOpsAudio and registers into TacOpsServices.Audio.
    /// - 24-voice pooled 3D AudioSource pool with priority stealing (zero runtime Instantiate/GC).
    /// - Dedicated 2D UI & Combat Feedback sources (unscaled pause-safe UI playback).
    /// - Dual crossfading Ambience & phase-locked Adaptive Combat Music + Low-HP Heartbeat.
    /// - Dynamic sidechain ducking + AudioLowPassFilter muffling for Pause, Low-HP, and Shellshock.
    /// - Safe optional AudioMixer parameter binding (GetFloat check) with headless-safe software bus gain fallback.
    /// </summary>
    public sealed class TacOpsAudioManager : MonoBehaviour, ITacOpsAudio
    {
        public static TacOpsAudioManager Instance { get; private set; }

        private sealed class SpatialVoice
        {
            public GameObject Host;
            public Transform Transform;
            public AudioSource Source;
#if !UNITY_WEBGL
            public AudioLowPassFilter LowPass;
#endif
            public AudioBusGroup Bus;
            public float BaseVolume;
            public int Priority;
            public float StartUnscaledTime;
            public bool Active;
        }

        private sealed class PlayerGunVoice
        {
            public GameObject Host;
            public Transform Transform;
            public AudioSource Source;
#if !UNITY_WEBGL
            public AudioLowPassFilter LowPass;
#endif
            public float BaseVolume;
            public float TailDuckCurrent;
            public float TailDuckTarget;
            public float StartUnscaledTime;
            public bool Active;
        }

        private struct ScheduledSfx
        {
            public bool Pending;
            public float TriggerUnscaledTime;
            public Vector3 Position;
            public float VolumeScale;
            public bool IsShellCasing;
            public SoundEventId EventId;
        }

        [Header("Audio Library")]
        [SerializeField] private TacOpsAudioLibrarySO library;

        [Header("Voice Pool")]
        [SerializeField, Min(8)] private int spatialPoolSize = 24;
        [SerializeField] private bool enableAutomaticPlayerShellCasingEcho = true;
        [SerializeField, Range(0f, 1f)] private float autoShellCasingVolume = 0.24f;

        [Header("Gunfeel & Tactile Feedback Dynamics")]
        [SerializeField, Range(0.85f, 1.0f)] private float playerShotPitchMin = 0.96f;
        [SerializeField, Range(1.0f, 1.15f)] private float playerShotPitchMax = 1.04f;
        [SerializeField, Range(0.85f, 1.0f)] private float playerShotVolumeMin = 0.95f;
        [SerializeField, Range(1.0f, 1.12f)] private float playerShotVolumeMax = 1.03f;
        [SerializeField, Range(0.35f, 0.95f)] private float fullAutoTailDuckFactor = 0.62f;
        [SerializeField, Range(0f, 0.06f)] private float killConfirmLayerDelaySeconds = 0.015f;
        [SerializeField, Range(0f, 0.06f)] private float bodyHitMinIntervalSeconds = 0.018f;
        [SerializeField, Range(0f, 1f)] private float headshotArmorLayerScale = 0.52f;

        [Header("Optional Unity AudioMixer Routing")]
        [SerializeField] private AudioMixer optionalMixer = null;
        [SerializeField] private AudioMixerGroup sfxMixerGroup = null;
        [SerializeField] private AudioMixerGroup feedbackMixerGroup = null;
        [SerializeField] private AudioMixerGroup uiMixerGroup = null;
        [SerializeField] private AudioMixerGroup ambienceMixerGroup = null;
        [SerializeField] private AudioMixerGroup musicMixerGroup = null;
        [SerializeField] private string masterVolumeParam = "MasterVol";
        [SerializeField] private string sfxVolumeParam = "SFXVol";
        [SerializeField] private string musicVolumeParam = "MusicVol";

        [Header("Dynamic Ducking & Muffling")]
        [SerializeField, Range(-18f, 0f)] private float maxDuckDb = -6.5f;
        [SerializeField, Range(-18f, 0f)] private float pauseDuckDb = -6.0f;
        [SerializeField, Range(-18f, 0f)] private float playerDeadDuckDb = -8.5f;
#if UNITY_WEBGL
#pragma warning disable 0414
#endif
        [SerializeField, Range(5000f, 22000f)] private float normalLowPassHz = 22000f;
        [SerializeField, Range(400f, 4000f)] private float pausedLowPassHz = 1100f;
        [SerializeField, Range(400f, 4000f)] private float lowHealthLowPassHz = 980f;
        [SerializeField, Range(300f, 3000f)] private float shellshockLowPassHz = 680f;
        [SerializeField, Range(300f, 3000f)] private float playerDeadLowPassHz = 620f;
#if UNITY_WEBGL
#pragma warning restore 0414
#endif
        [SerializeField, Min(0.5f)] private float intensitySmoothSpeed = 1.6f;

        [Header("Event Bus Integration")]
        [SerializeField] private bool autoSubscribeTacOpsEvents = true;

        [Header("Phase 9B BreachHouse & M870 Shotgun SFX Bank")]
        [SerializeField] private AudioClip[] breachShotM870Clips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPumpRackClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachShellInsertClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachWoodBreakClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachDrywallBreakClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachGlassShatterClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachDoorKickClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPropaneHissClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachExtinguisherHissClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachMegaExplosionClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPlayerKickClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPropGrabClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPropThrowClips = Array.Empty<AudioClip>();

        [Header("Phase 11A Player Death & Respawn SFX Bank")]
        [SerializeField] private AudioClip[] breachPlayerDeathClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] breachPlayerRespawnClips = Array.Empty<AudioClip>();

        private const int BreachSlotCount = 15;
        private readonly int[] _breachLastClipIndex = new int[BreachSlotCount];
        private readonly float[] _breachLastTriggerTime = new float[BreachSlotCount];

        private SpatialVoice[] _spatialPool;
        private PlayerGunVoice[] _playerWeaponPool;
        private PlayerGunVoice[] _playerTailPool;
        private readonly Dictionary<int, string> _weaponIdCodeCache = new Dictionary<int, string>(16);
        private float _lastPlayerTailUnscaledTime = -10f;
        private AudioSource _uiSource;
        private AudioSource _feedbackSource;
        private AudioSource _deathFeedbackSource;
        private float _deathFeedbackBaseVolume = 1f;
        private AudioSource[] _feedbackHitSources;
        private AudioSource[] _feedbackArmorSources;
        private AudioSource[] _feedbackKillSources;
        private int _feedbackHitCursor;
        private int _feedbackArmorCursor;
        private int _feedbackKillCursor;
        private float _lastPlayerShotUnscaledTime = -10f;
        private float _lastPlayerShotPitch = 1f;
        private float _lastBodyHitUnscaledTime = -10f;
        private float _lastHitFeedbackUnscaledTime = -10f;
        private AudioSource _ambienceSource;
        private AudioSource _musicTensionSource;
        private AudioSource _musicCombatSource;
        private AudioSource _heartbeatSource;
#if !UNITY_WEBGL
        private AudioLowPassFilter _ambienceLowPass;
        private AudioLowPassFilter _musicTensionLowPass;
        private AudioLowPassFilter _musicCombatLowPass;
        private float _currentLowPassHz = 22000f;
#endif

        private readonly ScheduledSfx[] _scheduledQueue = new ScheduledSfx[12];
        private int _scheduledCursor;

        // Bus gain state (0..1 linear)
        private UserSettingsData _settings = UserSettingsData.Default;
        private bool _mixerControlsMaster;
        private bool _mixerControlsSfx;
        private bool _mixerControlsMusic;

        // Dynamic envelope states
        private float _duckCurrent;
        private float _duckTarget;
        private float _duckHoldRemaining;
        private float _duckReleaseDuration = 0.25f;

        private bool _isPaused;
        private float _pauseBlend;
        private bool _isPlayerDeadMuffled;
        private float _playerDeadBlend;
        private float _lowHealthTarget;
        private float _lowHealthCurrent;
        private float _shellshockCurrent;

        private float _explicitCombatIntensity = 0.1f;
        private float _autoCombatHeat;
        private float _currentCombatIntensity = 0.1f;

        private bool _initialized;
        private bool _subscribed;

        public TacOpsAudioLibrarySO Library => library;
        public bool IsPlayerDeadMuffled => _isPlayerDeadMuffled;

        public void SetLibrary(TacOpsAudioLibrarySO newLibrary)
        {
            library = newLibrary;
            if (library != null)
            {
                library.InvalidateCache();
            }

            if (_initialized)
            {
                BindLoopClipsAndStart();
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            InitializeIfNeeded();
            TacOpsServices.Register<ITacOpsAudio>(this);
        }

        private void OnEnable()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            InitializeIfNeeded();
            TacOpsServices.Register<ITacOpsAudio>(this);
            SubscribeEvents();
            ApplySettings(_settings);
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            UnsubscribeEvents();
            TacOpsServices.Unregister<ITacOpsAudio>(this);
        }

        private void InitializeIfNeeded()
        {
            if (_initialized)
            {
                return;
            }

            for (int i = 0; i < BreachSlotCount; i++)
            {
                _breachLastClipIndex[i] = -1;
                _breachLastTriggerTime[i] = -10f;
            }

            ProbeOptionalMixer();
            BuildDedicatedSources();
            BuildPlayerWeaponPool();
            BuildSpatialPool();
            BindLoopClipsAndStart();
            ApplySettings(_settings);
            _initialized = true;
        }

        private void ProbeOptionalMixer()
        {
            _mixerControlsMaster = false;
            _mixerControlsSfx = false;
            _mixerControlsMusic = false;

            if (optionalMixer == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(masterVolumeParam) && optionalMixer.GetFloat(masterVolumeParam, out _))
            {
                _mixerControlsMaster = true;
            }

            if (!string.IsNullOrEmpty(sfxVolumeParam) && optionalMixer.GetFloat(sfxVolumeParam, out _))
            {
                _mixerControlsSfx = true;
            }

            if (!string.IsNullOrEmpty(musicVolumeParam) && optionalMixer.GetFloat(musicVolumeParam, out _))
            {
                _mixerControlsMusic = true;
            }
        }

        private void BuildDedicatedSources()
        {
            _uiSource = Create2DSource("UI_2D", uiMixerGroup, priority: 32, ignoreListenerPause: true, out _);
            _feedbackSource = Create2DSource("Feedback_2D", feedbackMixerGroup, priority: 8, ignoreListenerPause: false, out _);
            _deathFeedbackSource = Create2DSource("DeathFeedback_2D", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);

            // Dedicated polyphonic 2D combat hit-confirmation pools so consecutive hits, armor cracks,
            // headshot dinks, and kill chimes never bend each other's pitch or clip together.
            _feedbackHitSources = new AudioSource[3];
            for (int i = 0; i < _feedbackHitSources.Length; i++)
            {
                _feedbackHitSources[i] = Create2DSource($"FeedbackHit_2D_{i:00}", feedbackMixerGroup, priority: 4, ignoreListenerPause: false, out _);
            }

            _feedbackArmorSources = new AudioSource[2];
            for (int i = 0; i < _feedbackArmorSources.Length; i++)
            {
                _feedbackArmorSources[i] = Create2DSource($"FeedbackArmor_2D_{i:00}", feedbackMixerGroup, priority: 5, ignoreListenerPause: false, out _);
            }

            _feedbackKillSources = new AudioSource[2];
            for (int i = 0; i < _feedbackKillSources.Length; i++)
            {
                _feedbackKillSources[i] = Create2DSource($"FeedbackKill_2D_{i:00}", feedbackMixerGroup, priority: 3, ignoreListenerPause: false, out _);
            }

#if !UNITY_WEBGL
            _ambienceSource = Create2DSource("Ambience_Loop", ambienceMixerGroup, priority: 128, ignoreListenerPause: true, out _ambienceLowPass, attachLowPass: true);
            _ambienceSource.loop = true;

            _musicTensionSource = Create2DSource("MusicTension_Loop", musicMixerGroup, priority: 120, ignoreListenerPause: true, out _musicTensionLowPass, attachLowPass: true);
            _musicTensionSource.loop = true;

            _musicCombatSource = Create2DSource("MusicCombat_Loop", musicMixerGroup, priority: 118, ignoreListenerPause: true, out _musicCombatLowPass, attachLowPass: true);
            _musicCombatSource.loop = true;
#else
            _ambienceSource = Create2DSource("Ambience_Loop", ambienceMixerGroup, priority: 128, ignoreListenerPause: true, out _, attachLowPass: false);
            _ambienceSource.loop = true;

            _musicTensionSource = Create2DSource("MusicTension_Loop", musicMixerGroup, priority: 120, ignoreListenerPause: true, out _, attachLowPass: false);
            _musicTensionSource.loop = true;

            _musicCombatSource = Create2DSource("MusicCombat_Loop", musicMixerGroup, priority: 118, ignoreListenerPause: true, out _, attachLowPass: false);
            _musicCombatSource.loop = true;
#endif

            _heartbeatSource = Create2DSource("Heartbeat_Loop", feedbackMixerGroup, priority: 24, ignoreListenerPause: false, out _);
            _heartbeatSource.loop = true;
        }

        private void BuildPlayerWeaponPool()
        {
            const int playerGunVoices = 6;
            _playerWeaponPool = new PlayerGunVoice[playerGunVoices];

            GameObject poolRoot = new GameObject("PlayerWeaponVoicePool");
            poolRoot.transform.SetParent(transform, false);

            for (int i = 0; i < playerGunVoices; i++)
            {
                _playerWeaponPool[i] = CreatePlayerGunVoice(
                    poolRoot.transform,
                    $"PlayerGunVoice_{i:00}",
                    spatialBlend: 0.12f,
                    minDistance: 2.0f,
                    maxDistance: 85.0f,
                    spread: 35f,
                    priority: 4);
            }

            // Dedicated 2-voice acoustic fire-tail pool so sustained rapid fire stays crisp while
            // single shots and burst endings bloom with full courtyard/canyon tail resonance.
            const int playerTailVoices = 2;
            _playerTailPool = new PlayerGunVoice[playerTailVoices];

            GameObject tailRoot = new GameObject("PlayerWeaponTailPool");
            tailRoot.transform.SetParent(transform, false);

            for (int i = 0; i < playerTailVoices; i++)
            {
                _playerTailPool[i] = CreatePlayerGunVoice(
                    tailRoot.transform,
                    $"PlayerGunTail_{i:00}",
                    spatialBlend: 0.18f,
                    minDistance: 2.5f,
                    maxDistance: 120.0f,
                    spread: 50f,
                    priority: 12);
            }
        }

        private PlayerGunVoice CreatePlayerGunVoice(
            Transform parent,
            string childName,
            float spatialBlend,
            float minDistance,
            float maxDistance,
            float spread,
            int priority)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(parent, false);

            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = spatialBlend;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.spread = spread;
            src.dopplerLevel = 0f;
            src.priority = priority;
            if (sfxMixerGroup != null)
            {
                src.outputAudioMixerGroup = sfxMixerGroup;
            }

#if !UNITY_WEBGL
            AudioLowPassFilter lpf = go.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency = normalLowPassHz;
            lpf.lowpassResonanceQ = 1.0f;
            lpf.enabled = false;
#endif

            return new PlayerGunVoice
            {
                Host = go,
                Transform = go.transform,
                Source = src,
#if !UNITY_WEBGL
                LowPass = lpf,
#endif
                BaseVolume = 1f,
                TailDuckCurrent = 1f,
                TailDuckTarget = 1f,
                StartUnscaledTime = 0f,
                Active = false
            };
        }

        private AudioSource Create2DSource(
            string childName,
            AudioMixerGroup mixerGroup,
            int priority,
            bool ignoreListenerPause,
            out AudioLowPassFilter lowPass,
            bool attachLowPass = false)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);

            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.priority = priority;
            src.ignoreListenerPause = ignoreListenerPause;
            if (mixerGroup != null)
            {
                src.outputAudioMixerGroup = mixerGroup;
            }

#if !UNITY_WEBGL
            if (attachLowPass)
            {
                lowPass = go.AddComponent<AudioLowPassFilter>();
                lowPass.cutoffFrequency = normalLowPassHz;
                lowPass.lowpassResonanceQ = 1.0f;
                lowPass.enabled = false;
            }
            else
            {
                lowPass = null;
            }
#else
            lowPass = null;
#endif

            return src;
        }

        private void BuildSpatialPool()
        {
            int count = Mathf.Clamp(spatialPoolSize, 8, 64);
            _spatialPool = new SpatialVoice[count];

            GameObject poolRoot = new GameObject("SpatialVoicePool");
            poolRoot.transform.SetParent(transform, false);

            for (int i = 0; i < count; i++)
            {
                GameObject go = new GameObject($"Voice_{i:00}");
                go.transform.SetParent(poolRoot.transform, false);

                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1.5f;
                src.maxDistance = 60f;
                src.spread = 0f;
                src.dopplerLevel = 0.25f;
                src.priority = 64;

#if !UNITY_WEBGL
                AudioLowPassFilter lpf = go.AddComponent<AudioLowPassFilter>();
                lpf.cutoffFrequency = normalLowPassHz;
                lpf.lowpassResonanceQ = 1.0f;
                lpf.enabled = false;
#endif

                _spatialPool[i] = new SpatialVoice
                {
                    Host = go,
                    Transform = go.transform,
                    Source = src,
#if !UNITY_WEBGL
                    LowPass = lpf,
#endif
                    Bus = AudioBusGroup.SFX,
                    BaseVolume = 1f,
                    Priority = 64,
                    StartUnscaledTime = 0f,
                    Active = false
                };
            }
        }

        private void BindLoopClipsAndStart()
        {
            if (library == null)
            {
                return;
            }

            if (_ambienceSource != null && library.AmbienceLoop != null && _ambienceSource.clip != library.AmbienceLoop)
            {
                _ambienceSource.clip = library.AmbienceLoop;
                _ambienceSource.volume = 0f;
                _ambienceSource.Play();
            }

            // Start both music stems synchronized on the exact same frame so crossfades stay 100% phase-locked
            bool startMusic = false;
            if (_musicTensionSource != null && library.TensionMusicLoop != null && _musicTensionSource.clip != library.TensionMusicLoop)
            {
                _musicTensionSource.clip = library.TensionMusicLoop;
                _musicTensionSource.volume = 0f;
                startMusic = true;
            }

            if (_musicCombatSource != null && library.CombatMusicLoop != null && _musicCombatSource.clip != library.CombatMusicLoop)
            {
                _musicCombatSource.clip = library.CombatMusicLoop;
                _musicCombatSource.volume = 0f;
                startMusic = true;
            }

            if (startMusic)
            {
                double dspStart = AudioSettings.dspTime + 0.05;
                if (_musicTensionSource != null && _musicTensionSource.clip != null)
                {
                    _musicTensionSource.PlayScheduled(dspStart);
                }
                if (_musicCombatSource != null && _musicCombatSource.clip != null)
                {
                    _musicCombatSource.PlayScheduled(dspStart);
                }
            }

            if (_heartbeatSource != null && library.HeartbeatLoop != null && _heartbeatSource.clip != library.HeartbeatLoop)
            {
                _heartbeatSource.clip = library.HeartbeatLoop;
                _heartbeatSource.volume = 0f;
            }
        }

        private void SubscribeEvents()
        {
            if (!autoSubscribeTacOpsEvents || _subscribed)
            {
                return;
            }

            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnPlayerHudUpdated += HandlePlayerHudUpdated;
            TacOpsEvents.OnWeaponFired += HandleWeaponFiredForIntensity;
            TacOpsEvents.OnHostileShotFired += HandleHostileShotForIntensity;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnPlayerHudUpdated -= HandlePlayerHudUpdated;
            TacOpsEvents.OnWeaponFired -= HandleWeaponFiredForIntensity;
            TacOpsEvents.OnHostileShotFired -= HandleHostileShotForIntensity;
            _subscribed = false;
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            ApplySettings(in settings);
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            SetPaused(next == GameState.Paused);

            switch (next)
            {
                case GameState.Title:
                case GameState.Loadout:
                    _autoCombatHeat = 0f;
                    SetCombatIntensity(0.08f);
                    SetLowHealthFactor(0f);
                    SetPlayerDeadMuffle(false);
                    break;
                case GameState.Playing:
                    if (previous != GameState.Paused)
                    {
                        SetCombatIntensity(Mathf.Max(_explicitCombatIntensity, 0.32f));
                    }
                    break;
                case GameState.Victory:
                case GameState.Defeat:
                    _autoCombatHeat = 0f;
                    SetCombatIntensity(0.05f);
                    SetLowHealthFactor(0f);
                    SetPlayerDeadMuffle(false);
                    break;
            }
        }

        private void HandlePlayerHudUpdated(PlayerHudState state)
        {
            float factor = Mathf.Clamp01(Mathf.InverseLerp(0.42f, 0.08f, state.HealthNormalized));
            SetLowHealthFactor(factor);
        }

        private void HandleWeaponFiredForIntensity(WeaponId weapon, Vector3 muzzlePos, Vector3 dir)
        {
            _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.14f);
        }

        private void HandleHostileShotForIntensity(Vector3 worldOrigin)
        {
            _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.10f);
        }

        // =====================================================================
        // ITacOpsAudio Implementation
        // =====================================================================

        public void PlayOneShot(SoundEventId id, Vector3 worldPosition, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (!_initialized || library == null || id == SoundEventId.None || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!library.TryGetEvent(id, out SoundEventEntry entry))
            {
                return;
            }

            PlayEntry(entry, worldPosition, volumeScale, pitchScale);

            // Explosions trigger brief tactical shellshock muffling when detonating nearby
            if (id == SoundEventId.ExplosionFrag || id == SoundEventId.ExplosionBarrel)
            {
                TriggerShellshockFromWorldPoint(worldPosition, id == SoundEventId.ExplosionBarrel ? 1.0f : 0.85f);
            }
        }

        public void PlayUI(SoundEventId id, float volumeScale = 1f)
        {
            if (!_initialized || library == null || id == SoundEventId.None || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!library.TryGetEvent(id, out SoundEventEntry entry))
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            // Route combat hit/kill feedback through dedicated polyphonic 2D channels so consecutive
            // hits and layered kill chimes never bend pitch or clip against each other.
            if (id == SoundEventId.HitmarkerBody || id == SoundEventId.HitmarkerHeadshot)
            {
                _lastHitFeedbackUnscaledTime = Time.unscaledTime;
                PlayClipOn2DPool(_feedbackHitSources, ref _feedbackHitCursor, clip, entry.Bus, entry.Volume * volumeScale, pitch, 0f);
            }
            else if (id == SoundEventId.KillConfirm)
            {
                float delay = (Time.unscaledTime - _lastHitFeedbackUnscaledTime < 0.012f) ? killConfirmLayerDelaySeconds : 0f;
                PlayClipOn2DPool(_feedbackKillSources, ref _feedbackKillCursor, clip, entry.Bus, entry.Volume * volumeScale, pitch, delay);
            }
            else
            {
                AudioSource target = entry.Bus == AudioBusGroup.Feedback ? _feedbackSource : _uiSource;
                if (target == null)
                {
                    return;
                }

                float finalVol = Mathf.Clamp01(entry.Volume * volumeScale * GetSoftwareBusGain(entry.Bus));
                target.pitch = pitch;
                target.PlayOneShot(clip, finalVol);
            }

            if (entry.DuckStrength > 0.01f)
            {
                TriggerDuck(entry.DuckStrength, entry.DuckDuration);
            }
        }

        public void PlayWeaponShot(WeaponId weapon, Vector3 worldPosition, bool isPlayer)
        {
            if (!_initialized || library == null || weapon == WeaponId.None)
            {
                return;
            }

            SoundEventId soundId = ResolveWeaponSound(weapon, isPlayer);
            if (soundId == SoundEventId.None)
            {
                // Auto-route expanded 8-gun arsenal WeaponId values (e.g. M870/B12, KR76, MG55, SR7, HC50)
                // cleanly through the keyed weapon bank API without compile coupling on enum values.
                string weaponCode = GetCachedWeaponIdName(weapon);
                if (!string.IsNullOrEmpty(weaponCode))
                {
                    PlayWeaponFireByCode(weaponCode, worldPosition, isPlayer, 1f);
                }
                return;
            }

            bool isPlayerFirearm = isPlayer &&
                (weapon == WeaponId.M4A1 || weapon == WeaponId.MP7 || weapon == WeaponId.M1911);

            if (isPlayerFirearm && library.TryGetEvent(soundId, out SoundEventEntry playerEntry))
            {
                PlayPlayerWeaponShot(playerEntry, worldPosition);
            }
            else
            {
                PlayOneShot(soundId, worldPosition, 1f, 1f);
            }

            if (isPlayer)
            {
                _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.16f);

                if (enableAutomaticPlayerShellCasingEcho && isPlayerFirearm)
                {
                    float delay = weapon == WeaponId.M1911 ? 0.36f : 0.31f;
                    delay += UnityEngine.Random.Range(-0.04f, 0.05f);
                    Vector3 casingPos = worldPosition + Vector3.down * 1.15f + UnityEngine.Random.insideUnitSphere * 0.25f;
                    ScheduleShellCasing(casingPos, delay, autoShellCasingVolume);
                }
            }
        }

        // =====================================================================
        // Expanded 8-Gun Arsenal String-Code Audio API
        // Canonical codes (case-insensitive, hyphen-tolerant, legacy-alias safe):
        //   "VX4", "PDW7", "B12", "P45", "KR76", "MG55", "SR7", "HC50"
        // =====================================================================

        /// <summary>
        /// Returns true if the active audio library contains a populated fire audio bank for the given weapon code.
        /// </summary>
        public bool HasWeaponBank(string weaponCode)
        {
            return library != null
                && library.TryGetWeaponBank(weaponCode, out WeaponAudioBankEntry bank)
                && bank != null
                && bank.HasFireClips;
        }

        /// <summary>
        /// Plays a weapon gunshot by weapon code across all 8 arsenal weapons (VX4, PDW7, B12, P45, KR76, MG55, SR7, HC50).
        /// Automatically routes player shots through the first-person gunfeel voice pool + acoustic fire-tail layer + shell echo,
        /// and remote/AI shots through the 3D spatialized voice pool with distance-appropriate tail presence.
        /// Safely falls back to legacy SoundEventId / BreachSfx banks if WeaponBanks has not yet been bound.
        /// </summary>
        public void PlayWeaponFireByCode(string weaponCode, Vector3 worldPosition, bool isPlayer = true, float volumeScale = 1f)
        {
            if (!_initialized || string.IsNullOrEmpty(weaponCode) || volumeScale <= 0.0001f)
            {
                return;
            }

            string normalized = TacOpsAudioLibrarySO.NormalizeWeaponCode(weaponCode);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            if (library != null && library.TryGetWeaponBank(normalized, out WeaponAudioBankEntry bank) && bank.HasFireClips)
            {
                float clampedScale = Mathf.Clamp(volumeScale, 0f, 1.5f);
                AudioClip fireClip = bank.PickFireClip(out float clipPitch);
                if (fireClip == null)
                {
                    return;
                }

                if (isPlayer)
                {
                    PlayPlayerWeaponClip(
                        fireClip,
                        worldPosition,
                        bank.FireVolume * clampedScale,
                        bank.MinDistance,
                        bank.MaxDistance,
                        bank.DuckStrength,
                        bank.DuckDuration,
                        AudioBusGroup.SFX,
                        bank.PlayerSpatialBlend,
                        bank.Priority);

                    if (bank.HasFireTailClips && bank.FireTailVolume > 0.001f)
                    {
                        AudioClip tailClip = bank.PickFireTailClip(out float tailPitch);
                        if (tailClip != null)
                        {
                            PlayPlayerWeaponTailClip(
                                tailClip,
                                worldPosition,
                                bank.FireTailVolume * clampedScale,
                                tailPitch,
                                bank.MinDistance,
                                Mathf.Max(bank.MaxDistance, 110f));
                        }
                    }

                    _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + bank.CombatHeatDelta);

                    if (enableAutomaticPlayerShellCasingEcho && bank.EmitShellCasingEcho)
                    {
                        float delay = Mathf.Max(0.12f, bank.ShellCasingDelay + UnityEngine.Random.Range(-0.04f, 0.05f));
                        Vector3 casingPos = worldPosition + Vector3.down * 1.15f + UnityEngine.Random.insideUnitSphere * 0.25f;
                        ScheduleShellCasing(casingPos, delay, autoShellCasingVolume);
                    }
                }
                else
                {
                    float enemyVol = bank.FireVolume * bank.EnemyFireVolumeScale * clampedScale;
                    PlayClipOnSpatialPool(
                        fireClip,
                        AudioBusGroup.SFX,
                        worldPosition,
                        enemyVol,
                        Mathf.Clamp(clipPitch, 0.5f, 2.0f),
                        bank.EnemySpatialBlend,
                        Mathf.Max(2.5f, bank.MinDistance),
                        Mathf.Max(bank.MaxDistance, 75f),
                        Mathf.Clamp(bank.Priority + 16, 16, 96));

                    if (bank.HasFireTailClips && bank.FireTailVolume > 0.001f)
                    {
                        AudioClip tailClip = bank.PickFireTailClip(out float tailPitch);
                        if (tailClip != null)
                        {
                            PlayClipOnSpatialPool(
                                tailClip,
                                AudioBusGroup.SFX,
                                worldPosition,
                                bank.FireTailVolume * 0.45f * clampedScale,
                                Mathf.Clamp(tailPitch, 0.5f, 2.0f),
                                1f,
                                Mathf.Max(4.0f, bank.MinDistance * 1.5f),
                                Mathf.Max(bank.MaxDistance * 1.15f, 110f),
                                104);
                        }
                    }

                    _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.10f);
                }

                return;
            }

            TryPlayLegacyWeaponFireFallback(normalized, worldPosition, isPlayer, volumeScale);
        }

        /// <summary>
        /// Explicitly plays a weapon's acoustic fire tail by weapon code.
        /// Note: PlayWeaponFireByCode already layers FireTail automatically; use this only for manual tail cues.
        /// </summary>
        public void PlayWeaponFireTailByCode(string weaponCode, Vector3 worldPosition, bool isPlayer = true, float volumeScale = 1f)
        {
            if (!_initialized || library == null || string.IsNullOrEmpty(weaponCode) || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!library.TryGetWeaponBank(weaponCode, out WeaponAudioBankEntry bank) || !bank.HasFireTailClips)
            {
                return;
            }

            AudioClip tailClip = bank.PickFireTailClip(out float pitch);
            if (tailClip == null)
            {
                return;
            }

            float scaledVol = bank.FireTailVolume * Mathf.Clamp(volumeScale, 0f, 1.5f);
            if (isPlayer)
            {
                PlayPlayerWeaponTailClip(tailClip, worldPosition, scaledVol, pitch, bank.MinDistance, Mathf.Max(bank.MaxDistance, 110f));
            }
            else
            {
                PlayClipOnSpatialPool(
                    tailClip,
                    AudioBusGroup.SFX,
                    worldPosition,
                    scaledVol * 0.72f,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    1f,
                    Mathf.Max(3.5f, bank.MinDistance * 1.5f),
                    Mathf.Max(bank.MaxDistance * 1.15f, 110f),
                    96);
            }
        }

        /// <summary>
        /// Plays a weapon reload phase foley clip by weapon code and phase tag.
        /// Accepted phases (case-insensitive):
        ///   - MagOut: "MagOut", "ReloadMagOut", "Out", "CoverOpen", "BoxOut"
        ///   - MagIn:  "MagIn", "ReloadMagIn", "In", "ShellIn", "ShellInsert", "BoxIn", "BeltLoad"
        ///   - Bolt:   "Bolt", "ReloadBolt", "BoltRack", "BoltSlap", "SlideRelease", "PumpRack", "Chamber", "CoverClose"
        /// </summary>
        public void PlayWeaponReloadByCode(string weaponCode, string phase, Vector3 worldPosition, bool isPlayer = true, float volumeScale = 1f)
        {
            if (!_initialized || string.IsNullOrEmpty(phase) || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!TryResolveReloadPhase(phase, out int phaseKind))
            {
                return;
            }

            string normalized = TacOpsAudioLibrarySO.NormalizeWeaponCode(weaponCode);
            float clampedScale = Mathf.Clamp(volumeScale, 0f, 1.5f);

            if (library != null && !string.IsNullOrEmpty(normalized) && library.TryGetWeaponBank(normalized, out WeaponAudioBankEntry bank))
            {
                AudioClip clip = null;
                float pitch = 1f;
                switch (phaseKind)
                {
                    case 0: clip = bank.PickReloadMagOutClip(out pitch); break;
                    case 1: clip = bank.PickReloadMagInClip(out pitch); break;
                    case 2: clip = bank.PickReloadBoltClip(out pitch); break;
                }

                if (clip != null)
                {
                    float vol = bank.ReloadVolume * clampedScale * (isPlayer ? 1f : 0.55f);
                    PlayClipOnSpatialPool(
                        clip,
                        AudioBusGroup.SFX,
                        worldPosition,
                        vol,
                        Mathf.Clamp(pitch, 0.5f, 2.0f),
                        spatialBlend: isPlayer ? 0.14f : 0.95f,
                        minDist: isPlayer ? 1.2f : 2.0f,
                        maxDist: isPlayer ? 18f : 28f,
                        priority: isPlayer ? 22 : 76);
                    return;
                }
            }

            PlayLegacyReloadFallback(normalized, phaseKind, worldPosition, isPlayer, clampedScale);
        }

        /// <summary>
        /// Plays a weapon equip / draw foley clip by weapon code across all 8 arsenal weapons.
        /// Safely falls back to SoundEventId.WeaponEquip if a specific weapon bank is unbound.
        /// </summary>
        public void PlayWeaponEquipByCode(string weaponCode, Vector3 worldPosition, bool isPlayer = true, float volumeScale = 1f)
        {
            if (!_initialized || volumeScale <= 0.0001f)
            {
                return;
            }

            string normalized = TacOpsAudioLibrarySO.NormalizeWeaponCode(weaponCode);
            float clampedScale = Mathf.Clamp(volumeScale, 0f, 1.5f);

            if (library != null && !string.IsNullOrEmpty(normalized) && library.TryGetWeaponBank(normalized, out WeaponAudioBankEntry bank))
            {
                AudioClip clip = bank.PickEquipClip(out float pitch);
                if (clip != null)
                {
                    float vol = bank.EquipVolume * clampedScale * (isPlayer ? 1f : 0.55f);
                    PlayClipOnSpatialPool(
                        clip,
                        AudioBusGroup.SFX,
                        worldPosition,
                        vol,
                        Mathf.Clamp(pitch, 0.5f, 2.0f),
                        spatialBlend: isPlayer ? 0.12f : 0.92f,
                        minDist: isPlayer ? 1.2f : 2.0f,
                        maxDist: isPlayer ? 16f : 24f,
                        priority: isPlayer ? 24 : 80);
                    return;
                }
            }

            PlayOneShot(SoundEventId.WeaponEquip, worldPosition, isPlayer ? clampedScale * 0.85f : clampedScale * 0.50f, UnityEngine.Random.Range(0.97f, 1.03f));
        }

        public void TriggerDuck(float strength = 1f, float duration = 0.25f)
        {
            float clamped = Mathf.Clamp01(strength);
            if (clamped >= _duckTarget)
            {
                _duckTarget = clamped;
                _duckHoldRemaining = Mathf.Max(_duckHoldRemaining, Mathf.Clamp(duration * 0.28f, 0.02f, 0.35f));
                _duckReleaseDuration = Mathf.Max(0.10f, duration);
            }
            else if (_duckHoldRemaining > 0f)
            {
                _duckHoldRemaining = Mathf.Max(_duckHoldRemaining, duration * 0.15f);
            }
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
        }

        /// <summary>
        /// Smoothly ducks (-8.5 dB) and, on non-WebGL platforms, low-pass muffles world combat SFX, ambience,
        /// and music while the player is fallen during the death camera sequence, snapping cleanly back on respawn.
        /// Dedicated 2D death/respawn cues remain unmuffled so lethal impact and redeploy audio read crisply.
        /// On WebGL, AudioLowPassFilter is omitted (WebAudio compatibility) while -8.5 dB ducking remains active.
        /// </summary>
        public void SetPlayerDeadMuffle(bool isDead)
        {
            _isPlayerDeadMuffled = isDead;
            if (!isDead)
            {
                _playerDeadBlend = 0f;
                _lowHealthTarget = 0f;
                _lowHealthCurrent = 0f;
                _shellshockCurrent = 0f;
                if (_initialized)
                {
                    UpdateContinuousLoopsAndVoices(0f);
                }
            }
        }

        public void SetLowHealthFactor(float normalized)
        {
            _lowHealthTarget = Mathf.Clamp01(normalized);
        }

        public void SetCombatIntensity(float normalized)
        {
            _explicitCombatIntensity = Mathf.Clamp01(normalized);
        }

        public void ApplySettings(in UserSettingsData settings)
        {
            _settings = settings;
            _settings.MasterVolume = Mathf.Clamp01(settings.MasterVolume);
            _settings.SfxVolume = Mathf.Clamp01(settings.SfxVolume);
            _settings.MusicVolume = Mathf.Clamp01(settings.MusicVolume);

            if (optionalMixer != null)
            {
                if (_mixerControlsMaster)
                {
                    optionalMixer.SetFloat(masterVolumeParam, LinearToMixerDb(_settings.MasterVolume));
                }
                if (_mixerControlsSfx)
                {
                    optionalMixer.SetFloat(sfxVolumeParam, LinearToMixerDb(_settings.SfxVolume));
                }
                if (_mixerControlsMusic)
                {
                    optionalMixer.SetFloat(musicVolumeParam, LinearToMixerDb(_settings.MusicVolume));
                }
            }

            if (_initialized)
            {
                UpdateContinuousLoopsAndVoices(0f);
            }
        }

        // =====================================================================
        // Extended AAA Helper Methods (Impacts, Shell Casings, Visor & Slide)
        // =====================================================================

        public void PlaySurfaceImpact(SurfaceType surface, Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!_initialized || library == null || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!library.TryGetSurfaceImpact(surface, out SurfaceImpactEntry entry))
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            PlayClipOnSpatialPool(
                clip,
                AudioBusGroup.SFX,
                worldPosition,
                entry.Volume * volumeScale,
                pitch,
                spatialBlend: 1f,
                minDist: entry.MinDistance,
                maxDist: entry.MaxDistance,
                priority: 84);
        }

        public void PlayShellCasing(Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!_initialized || library == null || library.ShellCasing == null || volumeScale <= 0.0001f)
            {
                return;
            }

            PlayEntry(library.ShellCasing, worldPosition, volumeScale, 1f);
        }

        public void PlaySlideRelease(Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!_initialized || library == null || library.ReloadSlideRelease == null || volumeScale <= 0.0001f)
            {
                return;
            }

            PlayEntry(library.ReloadSlideRelease, worldPosition, volumeScale, 1f);
        }

        /// <summary>
        /// Frozen Phase 8A tactile combat hit confirmation API.
        /// Plays crisp, layered, zero-mud 2D hit/armor/headshot/kill audio feedback:
        /// - Body hit (!isHeadshot && !isArmorHit): meaty ballistic-vest/flesh thud + crisp tactical tick.
        /// - Armor hit (isArmorHit): crisp ceramic/steel crunch + sharp metallic ping.
        /// - Headshot (isHeadshot): crisp tactical metallic helmet dink + visceral crack (plus subtle armor layer if armored).
        /// - Kill Confirm (isKill): layers signature tactical confirmation chime + tight sub-bass drop on top
        ///   with a 15ms micro-stagger so both Headshot Dink and Kill Chime shine cleanly without clipping.
        /// </summary>
        public void PlayHitImpactFeedback(bool isHeadshot, bool isArmorHit, bool isKill)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;

            if (!isHeadshot && !isArmorHit && !isKill)
            {
                if (now - _lastBodyHitUnscaledTime < bodyHitMinIntervalSeconds)
                {
                    return;
                }

                _lastBodyHitUnscaledTime = now;
            }

            _lastHitFeedbackUnscaledTime = now;

            if (isHeadshot)
            {
                PlayEventOn2DPool(SoundEventId.HitmarkerHeadshot, _feedbackHitSources, ref _feedbackHitCursor, 1.0f, 0f);

                if (isArmorHit && library.HitmarkerArmorVisor != null &&
                    library.HitmarkerArmorVisor.Clips != null && library.HitmarkerArmorVisor.Clips.Length > 0)
                {
                    PlayEntryOn2DPool(library.HitmarkerArmorVisor, _feedbackArmorSources, ref _feedbackArmorCursor, headshotArmorLayerScale, 0f);
                }
            }
            else if (isArmorHit)
            {
                if (library.HitmarkerArmorVisor != null &&
                    library.HitmarkerArmorVisor.Clips != null && library.HitmarkerArmorVisor.Clips.Length > 0)
                {
                    PlayEntryOn2DPool(library.HitmarkerArmorVisor, _feedbackArmorSources, ref _feedbackArmorCursor, 1.0f, 0f);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.HitmarkerBody, _feedbackHitSources, ref _feedbackHitCursor, 1.0f, 0f);
                }
            }
            else
            {
                float bodyScale = isKill ? 0.90f : 1.0f;
                PlayEventOn2DPool(SoundEventId.HitmarkerBody, _feedbackHitSources, ref _feedbackHitCursor, bodyScale, 0f);
            }

            if (isKill)
            {
                PlayEventOn2DPool(SoundEventId.KillConfirm, _feedbackKillSources, ref _feedbackKillCursor, 1.0f, killConfirmLayerDelaySeconds);
                TriggerDuck(0.28f, 0.18f);
            }
        }

        public void PlayHitFeedback(in HitResult hit)
        {
            if (!_initialized || library == null || !hit.Accepted)
            {
                return;
            }

            bool isArmor = hit.HitZone == HitZone.ArmorVisor || hit.SurfaceType == SurfaceType.Metal;
            bool isHead = hit.IsHeadshot || hit.HitZone == HitZone.Head;
            PlayHitImpactFeedback(isHead, isArmor, hit.Killed);
        }

        // =====================================================================
        // Phase 9B Frozen Cross-Module BreachHouse & M870 Shotgun Audio API
        // =====================================================================

        /// <summary>
        /// Frozen Phase 9B breach, destruction, M870 shotgun, and Phase 11A player death/respawn SFX API.
        /// 100% safe when called with unknown keys or unbound clip arrays (never throws).
        /// Supported sfxKey values:
        ///   ShotM870, PumpRack, ShellInsert, WoodBreak, DrywallBreak, GlassShatter,
        ///   DoorKick, PropaneHiss, ExtinguisherHiss, MegaExplosion, PlayerKick, PropGrab, PropThrow,
        ///   PlayerDeath, PlayerRespawn.
        /// </summary>
        public void PlayBreachSfx(string sfxKey, Vector3 worldPos, float volumeScale = 1f)
        {
            if (!_initialized || string.IsNullOrEmpty(sfxKey) || volumeScale <= 0.0001f)
            {
                return;
            }

            if (!TryResolveBreachProfile(
                    sfxKey,
                    out int slotIndex,
                    out AudioClip[] clips,
                    out bool routePlayerWeaponPool,
                    out bool route2DDramatic,
                    out float baseVolume,
                    out float pitchMin,
                    out float pitchMax,
                    out float spatialBlend,
                    out float minDistance,
                    out float maxDistance,
                    out int priority,
                    out float duckStrength,
                    out float duckDuration,
                    out float minIntervalSeconds,
                    out float combatHeatDelta,
                    out bool triggerShellshock))
            {
                return;
            }

            if (clips == null || clips.Length == 0)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (minIntervalSeconds > 0f && (now - _breachLastTriggerTime[slotIndex]) < minIntervalSeconds)
            {
                return;
            }

            AudioClip clip = PickBreachClip(clips, slotIndex);
            if (clip == null)
            {
                return;
            }

            _breachLastTriggerTime[slotIndex] = now;
            float scaledVolume = baseVolume * Mathf.Clamp(volumeScale, 0f, 1.5f);

            if (route2DDramatic)
            {
                float loPitch = Mathf.Min(pitchMin, pitchMax);
                float hiPitch = Mathf.Max(pitchMin, pitchMax);
                float pitch = Mathf.Approximately(loPitch, hiPitch) ? loPitch : UnityEngine.Random.Range(loPitch, hiPitch);

                AudioSource target = _deathFeedbackSource != null ? _deathFeedbackSource : _feedbackSource;
                if (target != null)
                {
                    _deathFeedbackBaseVolume = Mathf.Clamp(scaledVolume, 0f, 1.5f);
                    float pauseFactor = DbToLinear(_pauseBlend * pauseDuckDb);
                    target.Stop();
                    target.clip = clip;
                    target.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
                    target.priority = Mathf.Clamp(priority, 0, 256);
                    target.volume = Mathf.Clamp01(_deathFeedbackBaseVolume * GetSoftwareBusGain(AudioBusGroup.Feedback) * pauseFactor);
                    target.Play();
                }

                if (duckStrength > 0.01f)
                {
                    TriggerDuck(duckStrength, duckDuration);
                }
            }
            else if (routePlayerWeaponPool)
            {
                PlayPlayerWeaponClip(
                    clip,
                    worldPos,
                    scaledVolume,
                    minDistance,
                    maxDistance,
                    duckStrength,
                    duckDuration,
                    spatialBlendOverride: spatialBlend,
                    priorityOverride: priority);
            }
            else
            {
                float loPitch = Mathf.Min(pitchMin, pitchMax);
                float hiPitch = Mathf.Max(pitchMin, pitchMax);
                float pitch = Mathf.Approximately(loPitch, hiPitch) ? loPitch : UnityEngine.Random.Range(loPitch, hiPitch);

                PlayClipOnSpatialPool(
                    clip,
                    AudioBusGroup.SFX,
                    worldPos,
                    scaledVolume,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    spatialBlend,
                    minDistance,
                    maxDistance,
                    priority);

                if (duckStrength > 0.01f)
                {
                    TriggerDuck(duckStrength, duckDuration);
                }
            }

            if (combatHeatDelta > 0f)
            {
                _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + combatHeatDelta);
            }

            if (triggerShellshock)
            {
                TriggerShellshockFromWorldPoint(worldPos, 1.0f);
            }
        }

        /// <summary>
        /// Programmatic binder helper for scene/asset builders (also bindable directly via SerializedObject).
        /// </summary>
        public bool SetBreachAudioClips(string sfxKey, AudioClip[] clips)
        {
            if (string.IsNullOrEmpty(sfxKey))
            {
                return false;
            }

            AudioClip[] safeClips = clips ?? Array.Empty<AudioClip>();

            if (string.Equals(sfxKey, "ShotM870", StringComparison.OrdinalIgnoreCase)) { breachShotM870Clips = safeClips; return true; }
            if (string.Equals(sfxKey, "PumpRack", StringComparison.OrdinalIgnoreCase)) { breachPumpRackClips = safeClips; return true; }
            if (string.Equals(sfxKey, "ShellInsert", StringComparison.OrdinalIgnoreCase)) { breachShellInsertClips = safeClips; return true; }
            if (string.Equals(sfxKey, "WoodBreak", StringComparison.OrdinalIgnoreCase)) { breachWoodBreakClips = safeClips; return true; }
            if (string.Equals(sfxKey, "DrywallBreak", StringComparison.OrdinalIgnoreCase)) { breachDrywallBreakClips = safeClips; return true; }
            if (string.Equals(sfxKey, "GlassShatter", StringComparison.OrdinalIgnoreCase)) { breachGlassShatterClips = safeClips; return true; }
            if (string.Equals(sfxKey, "DoorKick", StringComparison.OrdinalIgnoreCase)) { breachDoorKickClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PropaneHiss", StringComparison.OrdinalIgnoreCase)) { breachPropaneHissClips = safeClips; return true; }
            if (string.Equals(sfxKey, "ExtinguisherHiss", StringComparison.OrdinalIgnoreCase)) { breachExtinguisherHissClips = safeClips; return true; }
            if (string.Equals(sfxKey, "MegaExplosion", StringComparison.OrdinalIgnoreCase)) { breachMegaExplosionClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PlayerKick", StringComparison.OrdinalIgnoreCase)) { breachPlayerKickClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PropGrab", StringComparison.OrdinalIgnoreCase)) { breachPropGrabClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PropThrow", StringComparison.OrdinalIgnoreCase)) { breachPropThrowClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PlayerDeath", StringComparison.OrdinalIgnoreCase)) { breachPlayerDeathClips = safeClips; return true; }
            if (string.Equals(sfxKey, "PlayerRespawn", StringComparison.OrdinalIgnoreCase)) { breachPlayerRespawnClips = safeClips; return true; }

            return false;
        }

        private bool TryResolveBreachProfile(
            string sfxKey,
            out int slotIndex,
            out AudioClip[] clips,
            out bool routePlayerWeaponPool,
            out bool route2DDramatic,
            out float baseVolume,
            out float pitchMin,
            out float pitchMax,
            out float spatialBlend,
            out float minDistance,
            out float maxDistance,
            out int priority,
            out float duckStrength,
            out float duckDuration,
            out float minIntervalSeconds,
            out float combatHeatDelta,
            out bool triggerShellshock)
        {
            slotIndex = -1;
            clips = null;
            routePlayerWeaponPool = false;
            route2DDramatic = false;
            baseVolume = 1f;
            pitchMin = 0.96f;
            pitchMax = 1.04f;
            spatialBlend = 0.95f;
            minDistance = 2.0f;
            maxDistance = 50f;
            priority = 48;
            duckStrength = 0f;
            duckDuration = 0.20f;
            minIntervalSeconds = 0f;
            combatHeatDelta = 0f;
            triggerShellshock = false;

            if (string.Equals(sfxKey, "ShotM870", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 0;
                clips = breachShotM870Clips;
                routePlayerWeaponPool = true;
                baseVolume = 1.12f;
                pitchMin = 0.97f;
                pitchMax = 1.03f;
                spatialBlend = 0.10f;
                minDistance = 2.5f;
                maxDistance = 95f;
                priority = 2;
                duckStrength = 0.85f;
                duckDuration = 0.34f;
                combatHeatDelta = 0.22f;
                return true;
            }

            if (string.Equals(sfxKey, "PumpRack", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 1;
                clips = breachPumpRackClips;
                baseVolume = 0.90f;
                pitchMin = 0.97f;
                pitchMax = 1.03f;
                spatialBlend = 0.14f;
                minDistance = 1.5f;
                maxDistance = 20f;
                priority = 18;
                return true;
            }

            if (string.Equals(sfxKey, "ShellInsert", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 2;
                clips = breachShellInsertClips;
                baseVolume = 0.84f;
                pitchMin = 0.96f;
                pitchMax = 1.05f;
                spatialBlend = 0.12f;
                minDistance = 1.2f;
                maxDistance = 15f;
                priority = 24;
                return true;
            }

            if (string.Equals(sfxKey, "WoodBreak", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 3;
                clips = breachWoodBreakClips;
                baseVolume = 0.96f;
                pitchMin = 0.91f;
                pitchMax = 1.09f;
                spatialBlend = 0.95f;
                minDistance = 2.5f;
                maxDistance = 54f;
                priority = 36;
                duckStrength = 0.18f;
                duckDuration = 0.14f;
                minIntervalSeconds = 0.030f;
                return true;
            }

            if (string.Equals(sfxKey, "DrywallBreak", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 4;
                clips = breachDrywallBreakClips;
                baseVolume = 0.94f;
                pitchMin = 0.90f;
                pitchMax = 1.10f;
                spatialBlend = 0.95f;
                minDistance = 2.5f;
                maxDistance = 50f;
                priority = 38;
                duckStrength = 0.18f;
                duckDuration = 0.14f;
                minIntervalSeconds = 0.030f;
                return true;
            }

            if (string.Equals(sfxKey, "GlassShatter", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 5;
                clips = breachGlassShatterClips;
                baseVolume = 0.96f;
                pitchMin = 0.93f;
                pitchMax = 1.08f;
                spatialBlend = 0.94f;
                minDistance = 2.5f;
                maxDistance = 55f;
                priority = 30;
                duckStrength = 0.22f;
                duckDuration = 0.16f;
                minIntervalSeconds = 0.030f;
                return true;
            }

            if (string.Equals(sfxKey, "DoorKick", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 6;
                clips = breachDoorKickClips;
                baseVolume = 1.05f;
                pitchMin = 0.95f;
                pitchMax = 1.05f;
                spatialBlend = 0.55f;
                minDistance = 2.5f;
                maxDistance = 58f;
                priority = 12;
                duckStrength = 0.55f;
                duckDuration = 0.26f;
                combatHeatDelta = 0.16f;
                return true;
            }

            if (string.Equals(sfxKey, "PropaneHiss", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 7;
                clips = breachPropaneHissClips;
                baseVolume = 0.98f;
                pitchMin = 0.96f;
                pitchMax = 1.04f;
                spatialBlend = 0.95f;
                minDistance = 3.0f;
                maxDistance = 62f;
                priority = 20;
                return true;
            }

            if (string.Equals(sfxKey, "ExtinguisherHiss", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 8;
                clips = breachExtinguisherHissClips;
                baseVolume = 0.96f;
                pitchMin = 0.96f;
                pitchMax = 1.04f;
                spatialBlend = 0.92f;
                minDistance = 2.8f;
                maxDistance = 54f;
                priority = 22;
                return true;
            }

            if (string.Equals(sfxKey, "MegaExplosion", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 9;
                clips = breachMegaExplosionClips;
                baseVolume = 1.15f;
                pitchMin = 0.94f;
                pitchMax = 1.04f;
                spatialBlend = 0.72f;
                minDistance = 6.0f;
                maxDistance = 115f;
                priority = 2;
                duckStrength = 0.95f;
                duckDuration = 0.45f;
                minIntervalSeconds = 0.045f;
                combatHeatDelta = 0.35f;
                triggerShellshock = true;
                return true;
            }

            if (string.Equals(sfxKey, "PlayerKick", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 10;
                clips = breachPlayerKickClips;
                baseVolume = 0.92f;
                pitchMin = 0.95f;
                pitchMax = 1.06f;
                spatialBlend = 0.18f;
                minDistance = 1.5f;
                maxDistance = 24f;
                priority = 16;
                duckStrength = 0.25f;
                duckDuration = 0.14f;
                return true;
            }

            if (string.Equals(sfxKey, "PropGrab", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 11;
                clips = breachPropGrabClips;
                baseVolume = 0.82f;
                pitchMin = 0.94f;
                pitchMax = 1.06f;
                spatialBlend = 0.25f;
                minDistance = 1.2f;
                maxDistance = 18f;
                priority = 40;
                return true;
            }

            if (string.Equals(sfxKey, "PropThrow", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 12;
                clips = breachPropThrowClips;
                baseVolume = 0.88f;
                pitchMin = 0.94f;
                pitchMax = 1.06f;
                spatialBlend = 0.25f;
                minDistance = 1.5f;
                maxDistance = 24f;
                priority = 34;
                return true;
            }

            if (string.Equals(sfxKey, "PlayerDeath", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 13;
                clips = breachPlayerDeathClips;
                route2DDramatic = true;
                baseVolume = 1.0f;
                pitchMin = 1.0f;
                pitchMax = 1.0f;
                spatialBlend = 0f;
                minDistance = 1.0f;
                maxDistance = 20f;
                priority = 1;
                duckStrength = 0.65f;
                duckDuration = 0.85f;
                minIntervalSeconds = 0.25f;
                return true;
            }

            if (string.Equals(sfxKey, "PlayerRespawn", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 14;
                clips = breachPlayerRespawnClips;
                route2DDramatic = true;
                baseVolume = 0.96f;
                pitchMin = 0.98f;
                pitchMax = 1.02f;
                spatialBlend = 0f;
                minDistance = 1.0f;
                maxDistance = 20f;
                priority = 2;
                duckStrength = 0.22f;
                duckDuration = 0.20f;
                minIntervalSeconds = 0.15f;
                return true;
            }

            return false;
        }

        private AudioClip PickBreachClip(AudioClip[] clips, int slotIndex)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            if (clips.Length == 1)
            {
                return clips[0];
            }

            int lastIdx = (slotIndex >= 0 && slotIndex < _breachLastClipIndex.Length) ? _breachLastClipIndex[slotIndex] : -1;
            int idx = UnityEngine.Random.Range(0, clips.Length);
            if (idx == lastIdx)
            {
                idx = (idx + 1 + UnityEngine.Random.Range(0, clips.Length - 1)) % clips.Length;
            }

            for (int attempt = 0; attempt < clips.Length; attempt++)
            {
                int candidate = (idx + attempt) % clips.Length;
                if (clips[candidate] != null)
                {
                    if (slotIndex >= 0 && slotIndex < _breachLastClipIndex.Length)
                    {
                        _breachLastClipIndex[slotIndex] = candidate;
                    }
                    return clips[candidate];
                }
            }

            return null;
        }

        // =====================================================================
        // Core Voice Allocation, Scheduling & Per-Frame DSP Envelope Update
        // =====================================================================

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            ProcessScheduledQueue();
            UpdateContinuousLoopsAndVoices(dt);
        }

        private void PlayEventOn2DPool(SoundEventId id, AudioSource[] pool, ref int cursor, float volumeScale, float delaySeconds)
        {
            if (library == null || id == SoundEventId.None)
            {
                return;
            }

            if (!library.TryGetEvent(id, out SoundEventEntry entry))
            {
                return;
            }

            PlayEntryOn2DPool(entry, pool, ref cursor, volumeScale, delaySeconds);
        }

        private void PlayEntryOn2DPool(SoundEventEntry entry, AudioSource[] pool, ref int cursor, float volumeScale, float delaySeconds)
        {
            if (entry == null)
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            PlayClipOn2DPool(pool, ref cursor, clip, entry.Bus, entry.Volume * volumeScale, pitch, delaySeconds);
        }

        private void PlayClipOn2DPool(
            AudioSource[] pool,
            ref int cursor,
            AudioClip clip,
            AudioBusGroup bus,
            float baseVolume,
            float pitch,
            float delaySeconds)
        {
            if (clip == null)
            {
                return;
            }

            AudioSource src = null;
            if (pool != null && pool.Length > 0)
            {
                // Prefer any currently idle voice in the dedicated 2D pool first
                for (int i = 0; i < pool.Length; i++)
                {
                    int idx = (cursor + i) % pool.Length;
                    if (pool[idx] != null && !pool[idx].isPlaying)
                    {
                        src = pool[idx];
                        cursor = (idx + 1) % pool.Length;
                        break;
                    }
                }

                // All voices busy: advance round-robin to steal the oldest voice cleanly
                if (src == null)
                {
                    src = pool[cursor % pool.Length];
                    cursor = (cursor + 1) % pool.Length;
                }
            }

            if (src == null)
            {
                src = _feedbackSource;
            }

            if (src == null)
            {
                return;
            }

            float finalVol = Mathf.Clamp01(baseVolume * GetSoftwareBusGain(bus));
            src.Stop();
            src.clip = clip;
            src.volume = finalVol;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);

            if (delaySeconds > 0.0005f)
            {
                double dspNow = AudioSettings.dspTime;
                if (dspNow > 0.0001)
                {
                    src.PlayScheduled(dspNow + delaySeconds);
                }
                else
                {
                    src.PlayDelayed(delaySeconds);
                }
            }
            else
            {
                src.Play();
            }
        }

        private void PlayPlayerWeaponShot(SoundEventEntry entry, Vector3 worldPosition)
        {
            if (entry == null)
            {
                return;
            }

            AudioClip clip = entry.PickClip(out _);
            if (clip == null)
            {
                return;
            }

            if (!PlayPlayerWeaponClip(
                    clip,
                    worldPosition,
                    entry.Volume,
                    entry.MinDistance,
                    entry.MaxDistance,
                    entry.DuckStrength,
                    entry.DuckDuration,
                    bus: entry.Bus))
            {
                PlayEntry(entry, worldPosition, 1f, 1f);
            }
        }

        private bool PlayPlayerWeaponClip(
            AudioClip clip,
            Vector3 worldPosition,
            float nominalVolume,
            float minDistance,
            float maxDistance,
            float duckStrength,
            float duckDuration,
            AudioBusGroup bus = AudioBusGroup.SFX,
            float spatialBlendOverride = 0.12f,
            int priorityOverride = 4)
        {
            if (clip == null)
            {
                return false;
            }

            PlayerGunVoice voice = AcquirePlayerWeaponVoice();
            if (voice == null)
            {
                PlayClipOnSpatialPool(
                    clip,
                    bus,
                    worldPosition,
                    nominalVolume,
                    UnityEngine.Random.Range(playerShotPitchMin, playerShotPitchMax),
                    spatialBlendOverride,
                    Mathf.Max(1.0f, minDistance),
                    Mathf.Max(minDistance + 1f, maxDistance),
                    priorityOverride);
                if (duckStrength > 0.01f)
                {
                    TriggerDuck(duckStrength, duckDuration);
                }
                return true;
            }

            float now = Time.unscaledTime;
            float sinceLastShot = now - _lastPlayerShotUnscaledTime;
            _lastPlayerShotUnscaledTime = now;

            // Smoothly carve headroom out of overlapping previous shot tails so rapid fire
            // remains ferocious, percussive, and never washes into clipped mud.
            if (_playerWeaponPool != null)
            {
                for (int i = 0; i < _playerWeaponPool.Length; i++)
                {
                    PlayerGunVoice other = _playerWeaponPool[i];
                    if (other != null && other != voice && other.Active && other.Source.isPlaying)
                    {
                        other.TailDuckTarget = Mathf.Max(0.22f, other.TailDuckTarget * fullAutoTailDuckFactor);
                    }
                }
            }

            // Organic micro-pitch (0.96..1.04) with anti-repeat spread so rapid shots never phase
            float loPitch = Mathf.Min(playerShotPitchMin, playerShotPitchMax);
            float hiPitch = Mathf.Max(playerShotPitchMin, playerShotPitchMax);
            float pitch = UnityEngine.Random.Range(loPitch, hiPitch);
            if (Mathf.Abs(pitch - _lastPlayerShotPitch) < 0.015f)
            {
                float mid = 0.5f * (loPitch + hiPitch);
                pitch = _lastPlayerShotPitch > mid
                    ? UnityEngine.Random.Range(loPitch, mid)
                    : UnityEngine.Random.Range(mid, hiPitch);
            }
            _lastPlayerShotPitch = pitch;

            // Subtle micro-dynamics + crisp first-shot-of-burst transient authority
            float loVol = Mathf.Min(playerShotVolumeMin, playerShotVolumeMax);
            float hiVol = Mathf.Max(playerShotVolumeMin, playerShotVolumeMax);
            float burstAccent = sinceLastShot > 0.22f ? 1.04f : 1.0f;
            float baseVol = Mathf.Clamp(nominalVolume * UnityEngine.Random.Range(loVol, hiVol) * burstAccent, 0f, 1.25f);

            voice.Transform.position = worldPosition;
            voice.BaseVolume = baseVol;
            voice.TailDuckCurrent = 1f;
            voice.TailDuckTarget = 1f;
            voice.StartUnscaledTime = now;
            voice.Active = true;

            AudioSource src = voice.Source;
            src.Stop();
            src.outputAudioMixerGroup = ResolveMixerGroup(bus);
            src.clip = clip;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.spatialBlend = Mathf.Clamp01(spatialBlendOverride);
            src.minDistance = Mathf.Max(1.0f, minDistance);
            src.maxDistance = Mathf.Max(src.minDistance + 1f, maxDistance);
            src.priority = Mathf.Clamp(priorityOverride, 0, 256);
            src.volume = ComputePlayerWeaponVoiceVolume(voice);

#if !UNITY_WEBGL
            if (voice.LowPass != null)
            {
                bool shouldMuffle = _currentLowPassHz < 19500f;
                voice.LowPass.enabled = shouldMuffle;
                if (shouldMuffle)
                {
                    voice.LowPass.cutoffFrequency = _currentLowPassHz;
                }
            }
#endif

            src.Play();

            if (duckStrength > 0.01f)
            {
                TriggerDuck(duckStrength, duckDuration);
            }

            return true;
        }

        private PlayerGunVoice AcquirePlayerWeaponVoice()
        {
            if (_playerWeaponPool == null || _playerWeaponPool.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < _playerWeaponPool.Length; i++)
            {
                PlayerGunVoice v = _playerWeaponPool[i];
                if (!v.Source.isPlaying)
                {
                    v.Active = false;
                    return v;
                }
            }

            PlayerGunVoice oldest = _playerWeaponPool[0];
            for (int i = 1; i < _playerWeaponPool.Length; i++)
            {
                if (_playerWeaponPool[i].StartUnscaledTime < oldest.StartUnscaledTime)
                {
                    oldest = _playerWeaponPool[i];
                }
            }

            return oldest;
        }

        private void PlayEntry(SoundEventEntry entry, Vector3 worldPosition, float volumeScale, float pitchScale)
        {
            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            float finalPitch = Mathf.Clamp(pitch * pitchScale, 0.5f, 2.0f);

            // Route pure 2D UI & Feedback directly to dedicated low-latency 2D channels
            if (entry.SpatialBlend <= 0.001f && (entry.Bus == AudioBusGroup.UI || entry.Bus == AudioBusGroup.Feedback))
            {
                AudioSource target = entry.Bus == AudioBusGroup.Feedback ? _feedbackSource : _uiSource;
                if (target != null)
                {
                    float vol = Mathf.Clamp01(entry.Volume * volumeScale * GetSoftwareBusGain(entry.Bus));
                    target.pitch = finalPitch;
                    target.PlayOneShot(clip, vol);
                }
            }
            else
            {
                PlayClipOnSpatialPool(
                    clip,
                    entry.Bus,
                    worldPosition,
                    entry.Volume * volumeScale,
                    finalPitch,
                    entry.SpatialBlend,
                    entry.MinDistance,
                    entry.MaxDistance,
                    entry.Priority);
            }

            if (entry.DuckStrength > 0.01f)
            {
                TriggerDuck(entry.DuckStrength, entry.DuckDuration);
            }
        }

        private void PlayClipOnSpatialPool(
            AudioClip clip,
            AudioBusGroup bus,
            Vector3 worldPosition,
            float baseVolume,
            float pitch,
            float spatialBlend,
            float minDist,
            float maxDist,
            int priority)
        {
            SpatialVoice voice = AcquireVoice(priority);
            if (voice == null)
            {
                return;
            }

            voice.Transform.position = worldPosition;
            voice.Bus = bus;
            voice.BaseVolume = Mathf.Clamp(baseVolume, 0f, 1.5f);
            voice.Priority = priority;
            voice.StartUnscaledTime = Time.unscaledTime;
            voice.Active = true;

            AudioSource src = voice.Source;
            src.Stop();
            src.outputAudioMixerGroup = ResolveMixerGroup(bus);
            src.clip = clip;
            src.pitch = pitch;
            src.spatialBlend = Mathf.Clamp01(spatialBlend);
            src.minDistance = Mathf.Max(0.1f, minDist);
            src.maxDistance = Mathf.Max(src.minDistance + 0.5f, maxDist);
            src.priority = Mathf.Clamp(priority, 0, 256);
            src.volume = ComputeSpatialVoiceVolume(voice);

#if !UNITY_WEBGL
            if (voice.LowPass != null)
            {
                bool shouldMuffle = _currentLowPassHz < 19500f && bus == AudioBusGroup.SFX;
                voice.LowPass.enabled = shouldMuffle;
                if (shouldMuffle)
                {
                    voice.LowPass.cutoffFrequency = _currentLowPassHz;
                }
            }
#endif

            src.Play();
        }

        private SpatialVoice AcquireVoice(int incomingPriority)
        {
            if (_spatialPool == null || _spatialPool.Length == 0)
            {
                return null;
            }

            // 1. Prefer any idle voice first
            for (int i = 0; i < _spatialPool.Length; i++)
            {
                SpatialVoice v = _spatialPool[i];
                if (!v.Source.isPlaying)
                {
                    v.Active = false;
                    return v;
                }
            }

            // 2. Priority stealing: steal the lowest-importance (highest priority number), oldest voice
            SpatialVoice bestCandidate = null;
            int worstPriority = incomingPriority;
            float oldestTime = float.MaxValue;

            for (int i = 0; i < _spatialPool.Length; i++)
            {
                SpatialVoice v = _spatialPool[i];
                if (v.Priority > worstPriority || (v.Priority == worstPriority && v.StartUnscaledTime < oldestTime))
                {
                    worstPriority = v.Priority;
                    oldestTime = v.StartUnscaledTime;
                    bestCandidate = v;
                }
            }

            return bestCandidate;
        }

        private void ScheduleShellCasing(Vector3 pos, float delaySec, float volScale)
        {
            _scheduledCursor = (_scheduledCursor + 1) % _scheduledQueue.Length;
            _scheduledQueue[_scheduledCursor] = new ScheduledSfx
            {
                Pending = true,
                TriggerUnscaledTime = Time.unscaledTime + Mathf.Max(0.02f, delaySec),
                Position = pos,
                VolumeScale = volScale,
                IsShellCasing = true,
                EventId = SoundEventId.None
            };
        }

        private void ProcessScheduledQueue()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < _scheduledQueue.Length; i++)
            {
                if (_scheduledQueue[i].Pending && now >= _scheduledQueue[i].TriggerUnscaledTime)
                {
                    ScheduledSfx item = _scheduledQueue[i];
                    _scheduledQueue[i].Pending = false;
                    if (item.IsShellCasing)
                    {
                        PlayShellCasing(item.Position, item.VolumeScale);
                    }
                    else if (item.EventId != SoundEventId.None)
                    {
                        PlayOneShot(item.EventId, item.Position, item.VolumeScale, 1f);
                    }
                }
            }
        }

        private void TriggerShellshockFromWorldPoint(Vector3 explosionPos, float maxStrength)
        {
            Camera cam = Camera.main;
            float dist = cam != null ? Vector3.Distance(cam.transform.position, explosionPos) : 8f;
            float proximity = Mathf.Clamp01(1f - (dist / 16f));
            if (proximity > 0.1f)
            {
                _shellshockCurrent = Mathf.Max(_shellshockCurrent, proximity * maxStrength);
            }
        }

        private void UpdateContinuousLoopsAndVoices(float dt)
        {
            // 1. Update sidechain ducking envelope
            if (_duckHoldRemaining > 0f)
            {
                _duckHoldRemaining = Mathf.Max(0f, _duckHoldRemaining - dt);
            }
            else
            {
                float releaseRate = 1f / Mathf.Max(0.08f, _duckReleaseDuration);
                _duckTarget = Mathf.MoveTowards(_duckTarget, 0f, dt * releaseRate);
            }

            float duckSpeed = _duckTarget > _duckCurrent ? 45f : 10f;
            _duckCurrent = Mathf.MoveTowards(_duckCurrent, _duckTarget, dt * duckSpeed);

            // 2. Update pause, player-dead muffle, low-health, shellshock & adaptive combat intensity blends
            _pauseBlend = Mathf.MoveTowards(_pauseBlend, _isPaused ? 1f : 0f, dt * 6.5f);
            _playerDeadBlend = _isPlayerDeadMuffled
                ? Mathf.MoveTowards(_playerDeadBlend, 1f, dt * 4.5f)
                : 0f;
            _lowHealthCurrent = Mathf.MoveTowards(_lowHealthCurrent, _lowHealthTarget, dt * 2.5f);
            _shellshockCurrent = Mathf.MoveTowards(_shellshockCurrent, 0f, dt * 0.65f);

            if (!_isPaused)
            {
                _autoCombatHeat = Mathf.MoveTowards(_autoCombatHeat, 0f, dt * 0.10f);
            }

            float targetIntensity = Mathf.Max(_explicitCombatIntensity, _autoCombatHeat);
            _currentCombatIntensity = Mathf.MoveTowards(_currentCombatIntensity, targetIntensity, dt * intensitySmoothSpeed);

#if !UNITY_WEBGL
            // 3. Compute unified low-pass cutoff (enabled ONLY when muffling is active for zero idle DSP cost!)
            float targetCutoff = normalLowPassHz;
            if (_pauseBlend > 0.01f)
            {
                targetCutoff = Mathf.Min(targetCutoff, Mathf.Lerp(normalLowPassHz, pausedLowPassHz, _pauseBlend));
            }
            if (_playerDeadBlend > 0.01f)
            {
                targetCutoff = Mathf.Min(targetCutoff, Mathf.Lerp(normalLowPassHz, playerDeadLowPassHz, _playerDeadBlend));
            }
            if (_lowHealthCurrent > 0.01f)
            {
                targetCutoff = Mathf.Min(targetCutoff, Mathf.Lerp(normalLowPassHz, lowHealthLowPassHz, _lowHealthCurrent));
            }
            if (_shellshockCurrent > 0.01f)
            {
                targetCutoff = Mathf.Min(targetCutoff, Mathf.Lerp(normalLowPassHz, shellshockLowPassHz, _shellshockCurrent));
            }

            _currentLowPassHz = dt > 0f
                ? Mathf.Lerp(_currentLowPassHz, targetCutoff, 1f - Mathf.Exp(-dt * 12f))
                : targetCutoff;

            bool lpfActive = _currentLowPassHz < 19500f;
#endif

            // 4. Compute duck multiplier for Ambience & Music (sidechain + pause + dead muffle dip)
            float duckDb = _duckCurrent * maxDuckDb + _pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb;
            float duckGain = DbToLinear(duckDb);

            // 5. Update Ambience & Adaptive Crossfading Music Loops
            float ambBus = GetSoftwareBusGain(AudioBusGroup.Ambience);
            float musBus = GetSoftwareBusGain(AudioBusGroup.Music);
            float fbBus = GetSoftwareBusGain(AudioBusGroup.Feedback);

            if (_deathFeedbackSource != null && _deathFeedbackSource.isPlaying)
            {
                float pauseFactor = DbToLinear(_pauseBlend * pauseDuckDb);
                _deathFeedbackSource.volume = Mathf.Clamp01(_deathFeedbackBaseVolume * fbBus * pauseFactor);
            }

            if (_ambienceSource != null && library != null && library.AmbienceLoop != null)
            {
                float combatAtten = Mathf.Lerp(1.0f, 0.62f, _currentCombatIntensity);
                _ambienceSource.volume = Mathf.Clamp01(library.AmbienceBaseVolume * combatAtten * duckGain * ambBus);
#if !UNITY_WEBGL
                ApplyLowPass(_ambienceLowPass, lpfActive, _currentLowPassHz);
#endif
            }

            bool hasTension = _musicTensionSource != null && library != null && library.TensionMusicLoop != null;
            bool hasCombat = _musicCombatSource != null && library != null && library.CombatMusicLoop != null;

            if (hasTension)
            {
                // Tension bed peaks at low-mid intensity, yields cleanly as full Combat Pulse takes over
                float tensionWeight = Mathf.Lerp(0.58f, 0.22f, _currentCombatIntensity);
                if (_currentCombatIntensity < 0.09f)
                {
                    tensionWeight = Mathf.Lerp(0.32f, 0.58f, _currentCombatIntensity / 0.09f);
                }
                _musicTensionSource.volume = Mathf.Clamp01(library.TensionMusicBaseVolume * tensionWeight * duckGain * musBus);
#if !UNITY_WEBGL
                ApplyLowPass(_musicTensionLowPass, lpfActive, _currentLowPassHz);
#endif
            }

            if (hasCombat)
            {
                // Smooth S-curve activation as combat heats up
                float combatWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.85f, _currentCombatIntensity));
                _musicCombatSource.volume = Mathf.Clamp01(library.CombatMusicBaseVolume * combatWeight * duckGain * musBus);
#if !UNITY_WEBGL
                ApplyLowPass(_musicCombatLowPass, lpfActive, _currentLowPassHz);
#endif
            }

            // 6. Update Low-Health Heartbeat Loop
            if (_heartbeatSource != null && library != null && library.HeartbeatLoop != null)
            {
                float hbActive = (_isPaused || _isPlayerDeadMuffled) ? 0f : Mathf.InverseLerp(0.12f, 1.0f, _lowHealthCurrent);
                float hbVol = Mathf.Clamp01(library.HeartbeatBaseVolume * hbActive * fbBus);
                _heartbeatSource.volume = hbVol;
                _heartbeatSource.pitch = Mathf.Lerp(0.96f, 1.22f, hbActive);

                if (hbVol > 0.01f && !_heartbeatSource.isPlaying)
                {
                    _heartbeatSource.Play();
                }
                else if (hbVol <= 0.005f && _heartbeatSource.isPlaying)
                {
                    _heartbeatSource.Stop();
                }
            }

            // 7. Refresh active first-person player weapon & acoustic tail voices (full-auto tail carving + pause/shellshock)
            RefreshPlayerGunPool(_playerWeaponPool, dt
#if !UNITY_WEBGL
                , lpfActive
#endif
            );
            RefreshPlayerGunPool(_playerTailPool, dt
#if !UNITY_WEBGL
                , lpfActive
#endif
            );

            // 8. Refresh active spatial voices for live settings/pause/shellshock muffling
            if (_spatialPool != null)
            {
                for (int i = 0; i < _spatialPool.Length; i++)
                {
                    SpatialVoice v = _spatialPool[i];
                    if (!v.Active)
                    {
                        continue;
                    }

                    if (!v.Source.isPlaying)
                    {
                        v.Active = false;
#if !UNITY_WEBGL
                        if (v.LowPass != null && v.LowPass.enabled)
                        {
                            v.LowPass.enabled = false;
                        }
#endif
                        continue;
                    }

                    v.Source.volume = ComputeSpatialVoiceVolume(v);
#if !UNITY_WEBGL
                    bool muffleVoice = lpfActive && v.Bus == AudioBusGroup.SFX;
                    ApplyLowPass(v.LowPass, muffleVoice, _currentLowPassHz);
#endif
                }
            }
        }

        private void RefreshPlayerGunPool(
            PlayerGunVoice[] pool,
            float dt
#if !UNITY_WEBGL
            , bool lpfActive
#endif
        )
        {
            if (pool == null)
            {
                return;
            }

            for (int i = 0; i < pool.Length; i++)
            {
                PlayerGunVoice v = pool[i];
                if (!v.Active)
                {
                    continue;
                }

                if (!v.Source.isPlaying)
                {
                    v.Active = false;
#if !UNITY_WEBGL
                    if (v.LowPass != null && v.LowPass.enabled)
                    {
                        v.LowPass.enabled = false;
                    }
#endif
                    continue;
                }

                if (dt > 0f && v.TailDuckCurrent > v.TailDuckTarget)
                {
                    v.TailDuckCurrent = Mathf.MoveTowards(v.TailDuckCurrent, v.TailDuckTarget, dt * 18f);
                }

                v.Source.volume = ComputePlayerWeaponVoiceVolume(v);
#if !UNITY_WEBGL
                ApplyLowPass(v.LowPass, lpfActive, _currentLowPassHz);
#endif
            }
        }

        private void PlayPlayerWeaponTailClip(
            AudioClip clip,
            Vector3 worldPosition,
            float nominalVolume,
            float pitch,
            float minDistance,
            float maxDistance)
        {
            if (clip == null || nominalVolume <= 0.0001f)
            {
                return;
            }

            PlayerGunVoice voice = AcquireTailVoice();
            if (voice == null)
            {
                PlayClipOnSpatialPool(
                    clip,
                    AudioBusGroup.SFX,
                    worldPosition,
                    nominalVolume,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    spatialBlend: 0.22f,
                    minDist: Mathf.Max(2.0f, minDistance),
                    maxDist: Mathf.Max(minDistance + 1f, maxDistance),
                    priority: 14);
                return;
            }

            float now = Time.unscaledTime;
            float sincePrevTail = now - _lastPlayerTailUnscaledTime;
            _lastPlayerTailUnscaledTime = now;

            // Duck any previous overlapping tail voice cleanly so sustained full-auto stays crisp
            // while single shots and burst endings bloom with full courtyard/canyon acoustic resonance.
            if (_playerTailPool != null)
            {
                for (int i = 0; i < _playerTailPool.Length; i++)
                {
                    PlayerGunVoice other = _playerTailPool[i];
                    if (other != null && other != voice && other.Active && other.Source.isPlaying)
                    {
                        other.TailDuckTarget = Mathf.Max(0.18f, other.TailDuckTarget * 0.42f);
                    }
                }
            }

            float rapidAtten = sincePrevTail < 0.24f ? 0.72f : 1.0f;
            voice.Transform.position = worldPosition;
            voice.BaseVolume = Mathf.Clamp(nominalVolume * rapidAtten, 0f, 1.25f);
            voice.TailDuckCurrent = 1f;
            voice.TailDuckTarget = 1f;
            voice.StartUnscaledTime = now;
            voice.Active = true;

            AudioSource src = voice.Source;
            src.Stop();
            src.outputAudioMixerGroup = ResolveMixerGroup(AudioBusGroup.SFX);
            src.clip = clip;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.spatialBlend = 0.18f;
            src.minDistance = Mathf.Max(2.0f, minDistance);
            src.maxDistance = Mathf.Max(src.minDistance + 1f, maxDistance);
            src.priority = 12;
            src.volume = ComputePlayerWeaponVoiceVolume(voice);

#if !UNITY_WEBGL
            if (voice.LowPass != null)
            {
                bool shouldMuffle = _currentLowPassHz < 19500f;
                voice.LowPass.enabled = shouldMuffle;
                if (shouldMuffle)
                {
                    voice.LowPass.cutoffFrequency = _currentLowPassHz;
                }
            }
#endif

            src.Play();
        }

        private PlayerGunVoice AcquireTailVoice()
        {
            if (_playerTailPool == null || _playerTailPool.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < _playerTailPool.Length; i++)
            {
                PlayerGunVoice v = _playerTailPool[i];
                if (!v.Source.isPlaying)
                {
                    v.Active = false;
                    return v;
                }
            }

            PlayerGunVoice oldest = _playerTailPool[0];
            for (int i = 1; i < _playerTailPool.Length; i++)
            {
                if (_playerTailPool[i].StartUnscaledTime < oldest.StartUnscaledTime)
                {
                    oldest = _playerTailPool[i];
                }
            }

            return oldest;
        }

        private string GetCachedWeaponIdName(WeaponId weapon)
        {
            int key = (int)weapon;
            if (_weaponIdCodeCache.TryGetValue(key, out string cached))
            {
                return cached;
            }

            string name = weapon.ToString();
            _weaponIdCodeCache[key] = name;
            return name;
        }

        private void TryPlayLegacyWeaponFireFallback(string normalizedCode, Vector3 worldPosition, bool isPlayer, float volumeScale)
        {
            if (string.Equals(normalizedCode, "B12", StringComparison.Ordinal))
            {
                PlayBreachSfx("ShotM870", worldPosition, isPlayer ? volumeScale : volumeScale * 0.85f);
                return;
            }

            if (string.Equals(normalizedCode, "VX4", StringComparison.Ordinal))
            {
                PlayWeaponShot(WeaponId.M4A1, worldPosition, isPlayer);
                return;
            }

            if (string.Equals(normalizedCode, "PDW7", StringComparison.Ordinal))
            {
                PlayWeaponShot(WeaponId.MP7, worldPosition, isPlayer);
                return;
            }

            if (string.Equals(normalizedCode, "P45", StringComparison.Ordinal))
            {
                PlayWeaponShot(WeaponId.M1911, worldPosition, isPlayer);
                return;
            }

            // Defensive fallback for new weapon codes if WeaponBanks wasn't bound yet
            if (string.Equals(normalizedCode, "MG55", StringComparison.Ordinal))
            {
                PlayOneShot(isPlayer ? SoundEventId.ShotM4A1 : SoundEventId.ShotEnemyLMG, worldPosition, volumeScale, 0.94f);
            }
            else if (string.Equals(normalizedCode, "SR7", StringComparison.Ordinal)
                || string.Equals(normalizedCode, "KR76", StringComparison.Ordinal))
            {
                PlayOneShot(isPlayer ? SoundEventId.ShotM4A1 : SoundEventId.ShotEnemyRifle, worldPosition, volumeScale, 0.88f);
            }
            else if (string.Equals(normalizedCode, "HC50", StringComparison.Ordinal))
            {
                PlayOneShot(SoundEventId.ShotM1911, worldPosition, volumeScale, 0.84f);
            }
        }

        private void PlayLegacyReloadFallback(string normalizedCode, int phaseKind, Vector3 worldPosition, bool isPlayer, float volumeScale)
        {
            float vol = isPlayer ? volumeScale * 0.88f : volumeScale * 0.48f;
            if (string.Equals(normalizedCode, "B12", StringComparison.Ordinal))
            {
                PlayBreachSfx(phaseKind == 2 ? "PumpRack" : "ShellInsert", worldPosition, vol);
                return;
            }

            if (phaseKind == 0)
            {
                PlayOneShot(SoundEventId.ReloadMagOut, worldPosition, vol, UnityEngine.Random.Range(0.97f, 1.03f));
            }
            else if (phaseKind == 1)
            {
                PlayOneShot(SoundEventId.ReloadMagIn, worldPosition, vol, UnityEngine.Random.Range(0.97f, 1.03f));
            }
            else
            {
                if ((string.Equals(normalizedCode, "P45", StringComparison.Ordinal) || string.Equals(normalizedCode, "HC50", StringComparison.Ordinal))
                    && library != null
                    && library.ReloadSlideRelease != null
                    && library.ReloadSlideRelease.Clips != null
                    && library.ReloadSlideRelease.Clips.Length > 0)
                {
                    PlaySlideRelease(worldPosition, vol);
                }
                else
                {
                    PlayOneShot(SoundEventId.ReloadBoltRack, worldPosition, vol, UnityEngine.Random.Range(0.97f, 1.03f));
                }
            }
        }

        private static bool TryResolveReloadPhase(string phase, out int phaseKind)
        {
            phaseKind = -1;
            if (string.IsNullOrEmpty(phase))
            {
                return false;
            }

            if (string.Equals(phase, "MagOut", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "ReloadMagOut", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "Out", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "CoverOpen", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "BoxOut", StringComparison.OrdinalIgnoreCase))
            {
                phaseKind = 0;
                return true;
            }

            if (string.Equals(phase, "MagIn", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "ReloadMagIn", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "In", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "ShellIn", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "ShellInsert", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "BoxIn", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "BeltLoad", StringComparison.OrdinalIgnoreCase))
            {
                phaseKind = 1;
                return true;
            }

            if (string.Equals(phase, "Bolt", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "ReloadBolt", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "BoltRack", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "BoltSlap", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "SlideRelease", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "PumpRack", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "Chamber", StringComparison.OrdinalIgnoreCase)
                || string.Equals(phase, "CoverClose", StringComparison.OrdinalIgnoreCase))
            {
                phaseKind = 2;
                return true;
            }

            return false;
        }

        private float ComputePlayerWeaponVoiceVolume(PlayerGunVoice voice)
        {
            float busGain = GetSoftwareBusGain(AudioBusGroup.SFX);
            float stateFactor = DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb);
            return Mathf.Clamp01(voice.BaseVolume * voice.TailDuckCurrent * busGain * stateFactor);
        }

        private float ComputeSpatialVoiceVolume(SpatialVoice voice)
        {
            float busGain = GetSoftwareBusGain(voice.Bus);
            float stateFactor = voice.Bus == AudioBusGroup.SFX
                ? DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb)
                : 1f;
            return Mathf.Clamp01(voice.BaseVolume * busGain * stateFactor);
        }

        private float GetSoftwareBusGain(AudioBusGroup bus)
        {
            float master = _mixerControlsMaster ? 1f : _settings.MasterVolume;
            switch (bus)
            {
                case AudioBusGroup.Music:
                case AudioBusGroup.Ambience:
                    return master * (_mixerControlsMusic ? 1f : _settings.MusicVolume);
                case AudioBusGroup.SFX:
                case AudioBusGroup.Feedback:
                case AudioBusGroup.UI:
                default:
                    return master * (_mixerControlsSfx ? 1f : _settings.SfxVolume);
            }
        }

        private AudioMixerGroup ResolveMixerGroup(AudioBusGroup bus)
        {
            switch (bus)
            {
                case AudioBusGroup.Feedback: return feedbackMixerGroup != null ? feedbackMixerGroup : sfxMixerGroup;
                case AudioBusGroup.UI:       return uiMixerGroup != null ? uiMixerGroup : sfxMixerGroup;
                case AudioBusGroup.Ambience: return ambienceMixerGroup != null ? ambienceMixerGroup : musicMixerGroup;
                case AudioBusGroup.Music:    return musicMixerGroup;
                case AudioBusGroup.SFX:
                default:                     return sfxMixerGroup;
            }
        }

        private static SoundEventId ResolveWeaponSound(WeaponId weapon, bool isPlayer)
        {
            switch (weapon)
            {
                case WeaponId.M4A1:    return isPlayer ? SoundEventId.ShotM4A1 : SoundEventId.ShotEnemyRifle;
                case WeaponId.MP7:     return isPlayer ? SoundEventId.ShotMP7 : SoundEventId.ShotEnemySMG;
                case WeaponId.M1911:   return isPlayer ? SoundEventId.ShotM1911 : SoundEventId.ShotEnemySMG;
                case WeaponId.FragM67: return SoundEventId.GrenadePin;
                case WeaponId.Melee:   return SoundEventId.MeleeSwing;
                default:               return SoundEventId.None;
            }
        }

#if !UNITY_WEBGL
        private static void ApplyLowPass(AudioLowPassFilter filter, bool enabled, float cutoffHz)
        {
            if (filter == null)
            {
                return;
            }

            if (filter.enabled != enabled)
            {
                filter.enabled = enabled;
            }

            if (enabled)
            {
                filter.cutoffFrequency = Mathf.Clamp(cutoffHz, 250f, 22000f);
            }
        }
#endif

        private static float DbToLinear(float db)
        {
            return Mathf.Pow(10f, db / 20f);
        }

        private static float LinearToMixerDb(float linear)
        {
            return linear <= 0.0001f ? -80f : Mathf.Clamp(20f * Mathf.Log10(linear), -80f, 0f);
        }
    }
}
