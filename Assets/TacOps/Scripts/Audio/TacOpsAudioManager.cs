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
            public float OcclusionLowPassHz = 22000f;
#endif
            public AudioBusGroup Bus;
            public float BaseVolume;
            public float OcclusionGain = 1f;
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
            public AudioReverbFilter Reverb;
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

        [Header("V10 Tactile Impact, Multi-Kill, Low-Ammo & Sub-Thump")]
        [SerializeField, Range(0f, 0.08f)] private float burstHitPitchStep = 0.025f;
        [SerializeField, Range(0f, 0.35f)] private float burstHitPitchMaxBonus = 0.15f;
        [SerializeField, Range(0.1f, 1.2f)] private float burstHitResetWindowSeconds = 0.45f;
        [SerializeField, Range(0f, 0.12f)] private float multiKillChimeDelaySeconds = 0.052f;
        [SerializeField, Range(0f, 0.08f)] private float armorBreakMinIntervalSeconds = 0.025f;
        [SerializeField, Range(0.05f, 0.5f)] private float lowAmmoThresholdRatio = 0.25f;
        [SerializeField, Range(0f, 0.12f)] private float lowAmmoMinIntervalSeconds = 0.035f;
        [SerializeField] private bool enablePlayerWeaponSubThump = true;
        [SerializeField, Range(0f, 1f)] private float weaponSubThumpMasterScale = 0.56f;

        private static readonly float[] MultiKillPitchLadder = { 1.00f, 1.08f, 1.16f, 1.25f, 1.35f };

        [Header("V13 Spatial Acoustics (Indoor Probe, Wall Occlusion & Distant Tails)")]
        [SerializeField] private bool enableSpatialAcoustics = true;
        [SerializeField] private LayerMask acousticGeometryMask = TacOpsLayers.WorldGeometryMask;
        [SerializeField, Range(0.08f, 0.50f)] private float indoorProbeIntervalSeconds = 0.165f;
        [SerializeField, Range(4f, 30f)] private float indoorCeilingCheckDistance = 12.0f;
        [SerializeField, Range(3f, 25f)] private float indoorLateralCheckDistance = 10.5f;
        [SerializeField, Range(1f, 20f)] private float indoorBlendSpeed = 5.5f;
        [SerializeField, Range(0f, 1.2f)] private float indoorTailSlapMaxScale = 0.72f;
        [SerializeField, Range(0.4f, 1.0f)] private float indoorAmbienceVolumeScale = 0.76f;
        [SerializeField, Range(-12f, 0f)] private float wallOcclusionAttenuationDb = -4.5f;
        [SerializeField, Range(1.2f, 6.0f)] private float remoteFootstepMinDistance = 2.2f;
        [SerializeField, Range(8f, 40f)] private float distantTailStartMeters = 18.0f;
        [SerializeField, Range(35f, 140f)] private float distantTailFullMeters = 75.0f;
        [SerializeField, Range(0f, 1.4f)] private float distantTailVolumeScale = 0.88f;
        [SerializeField, Range(0.01f, 0.18f)] private float distantTailMinIntervalSeconds = 0.045f;
#if UNITY_WEBGL
#pragma warning disable 0414
#endif
        [SerializeField, Range(500f, 1800f)] private float wallOcclusionCutoffMinHz = 950f;
        [SerializeField, Range(800f, 2600f)] private float wallOcclusionCutoffMaxHz = 1400f;
        [SerializeField, Range(900f, 3600f)] private float distantTailOccludedCutoffHz = 1650f;
        [SerializeField, Range(2000f, 16000f)] private float indoorAmbienceCutoffHz = 5200f;
#if UNITY_WEBGL
#pragma warning restore 0414
#endif

        // Pre-normalized static ray directions for zero-allocation ~6 Hz indoor/outdoor enclosure detection.
        private static readonly Vector3[] OverheadProbeDirs =
        {
            Vector3.up,
            new Vector3(0.573576f, 0.819152f, 0f),
            new Vector3(-0.573576f, 0.819152f, 0f),
            new Vector3(0f, 0.819152f, 0.573576f),
            new Vector3(0f, 0.819152f, -0.573576f)
        };

        private static readonly Vector3[] LateralProbeDirs =
        {
            Vector3.right,
            Vector3.left,
            Vector3.forward,
            Vector3.back
        };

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
        private PlayerGunVoice[] _playerIndoorTailPool;
        private readonly Dictionary<int, string> _weaponIdCodeCache = new Dictionary<int, string>(16);
        private float _lastPlayerTailUnscaledTime = -10f;
        private float _lastIndoorTailUnscaledTime = -10f;
        private float _lastDistantRifleTailUnscaledTime = -10f;
        private float _lastDistantHeavyTailUnscaledTime = -10f;
        private float _lastVaultFoleyUnscaledTime = -10f;
        private float _lastInspectFoleyUnscaledTime = -10f;
        private float _lastPlayerHelmetAbsorbUnscaledTime = -10f;
        private float _lastPlayerBodyArmorHitUnscaledTime = -10f;
        private AudioSource _uiSource;
        private AudioSource _feedbackSource;
        private AudioSource _deathFeedbackSource;
        private float _deathFeedbackBaseVolume = 1f;
        private AudioSource[] _feedbackHitSources;
        private AudioSource[] _feedbackArmorSources;
        private AudioSource[] _feedbackDefensiveSources;
        private AudioSource[] _feedbackKillSources;
        private AudioSource[] _feedbackArmorBreakSources;
        private AudioSource[] _feedbackMultiKillSources;
        private AudioSource[] _lowAmmoTickSources;
        private AudioSource[] _uiOneShotSources;
        private AudioSource[] _playerSubThumpSources;
        private AudioSource _playerSlideSource;
        private Transform _playerSlideTransform;
#if !UNITY_WEBGL
        private AudioLowPassFilter _playerSlideLowPass;
#endif
        private float _playerSlideBaseVolume = 0.88f;
        private float _playerSlideFadeCurrent = 1f;
        private float _playerSlideFadeRate;
        private int _feedbackHitCursor;
        private int _feedbackArmorCursor;
        private int _feedbackDefensiveCursor;
        private int _feedbackKillCursor;
        private int _feedbackArmorBreakCursor;
        private int _feedbackMultiKillCursor;
        private int _lowAmmoTickCursor;
        private int _uiOneShotCursor;
        private int _playerSubThumpCursor;
        private float _lastPlayerShotUnscaledTime = -10f;
        private float _lastPlayerShotPitch = 1f;
        private float _lastPlayerSubThumpUnscaledTime = -10f;
        private float _lastBodyHitUnscaledTime = -10f;
        private float _lastHitFeedbackUnscaledTime = -10f;
        private float _lastBurstHitUnscaledTime = -10f;
        private int _autoBurstHitCount;
        private float _lastArmorBreakUnscaledTime = -10f;
        private float _lastLowAmmoTickUnscaledTime = -10f;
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

        // Cached listener camera (eliminates per-frame / per-event Camera.main tag lookups)
        private Camera _cachedListenerCamera;
        private Transform _cachedListenerTransform;
        private float _nextCameraResolveUnscaledTime = -10f;

        // Throttled real-time indoor/outdoor acoustic state (0 = outdoor open air, 1 = enclosed room)
        private float _indoorTarget;
        private float _indoorFactor;
        private float _nextIndoorProbeUnscaledTime = -10f;

        private bool _initialized;
        private bool _subscribed;

        public TacOpsAudioLibrarySO Library => library;
        public bool IsPlayerDeadMuffled => _isPlayerDeadMuffled;
        public float ListenerIndoorFactor => _indoorFactor;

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
            _nextCameraResolveUnscaledTime = -10f;
            _nextIndoorProbeUnscaledTime = -10f;
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            _cachedListenerCamera = null;
            _cachedListenerTransform = null;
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

            // Dedicated non-starved polyphonic 2D UI & combat feedback pools (priority 1-6)
            // so hit ticks, armor breaks, headshot dinks, kill confirms, multi-kill chimes,
            // and low-ammo clicks are NEVER stolen by rapid full-auto gunfire.
            _uiOneShotSources = new AudioSource[3];
            for (int i = 0; i < _uiOneShotSources.Length; i++)
            {
                _uiOneShotSources[i] = Create2DSource($"UI_2D_Pool_{i:00}", uiMixerGroup, priority: 16, ignoreListenerPause: true, out _);
            }

            _feedbackHitSources = new AudioSource[5];
            for (int i = 0; i < _feedbackHitSources.Length; i++)
            {
                _feedbackHitSources[i] = Create2DSource($"FeedbackHit_2D_{i:00}", feedbackMixerGroup, priority: 2, ignoreListenerPause: false, out _);
            }

            _feedbackArmorSources = new AudioSource[3];
            for (int i = 0; i < _feedbackArmorSources.Length; i++)
            {
                _feedbackArmorSources[i] = Create2DSource($"FeedbackArmor_2D_{i:00}", feedbackMixerGroup, priority: 2, ignoreListenerPause: false, out _);
            }

            _feedbackDefensiveSources = new AudioSource[3];
            for (int i = 0; i < _feedbackDefensiveSources.Length; i++)
            {
                _feedbackDefensiveSources[i] = Create2DSource($"FeedbackDefensive_2D_{i:00}", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);
            }

            _feedbackArmorBreakSources = new AudioSource[2];
            for (int i = 0; i < _feedbackArmorBreakSources.Length; i++)
            {
                _feedbackArmorBreakSources[i] = Create2DSource($"FeedbackArmorBreak_2D_{i:00}", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);
            }

            _feedbackKillSources = new AudioSource[3];
            for (int i = 0; i < _feedbackKillSources.Length; i++)
            {
                _feedbackKillSources[i] = Create2DSource($"FeedbackKill_2D_{i:00}", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);
            }

            _feedbackMultiKillSources = new AudioSource[2];
            for (int i = 0; i < _feedbackMultiKillSources.Length; i++)
            {
                _feedbackMultiKillSources[i] = Create2DSource($"FeedbackMultiKill_2D_{i:00}", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);
            }

            _lowAmmoTickSources = new AudioSource[2];
            for (int i = 0; i < _lowAmmoTickSources.Length; i++)
            {
                _lowAmmoTickSources[i] = Create2DSource($"LowAmmoTick_2D_{i:00}", feedbackMixerGroup, priority: 6, ignoreListenerPause: false, out _);
            }

            _playerSubThumpSources = new AudioSource[3];
            for (int i = 0; i < _playerSubThumpSources.Length; i++)
            {
                _playerSubThumpSources[i] = Create2DSource($"PlayerWeaponSubThump_{i:00}", sfxMixerGroup, priority: 5, ignoreListenerPause: false, out _);
            }

            // Dedicated player slide whoosh voice (supports clean retrigger & smooth fade on slide-jump cancel)
            GameObject slideGo = new GameObject("PlayerSlide_Voice");
            slideGo.transform.SetParent(transform, false);
            _playerSlideTransform = slideGo.transform;
            _playerSlideSource = slideGo.AddComponent<AudioSource>();
            _playerSlideSource.playOnAwake = false;
            _playerSlideSource.loop = false;
            _playerSlideSource.spatialBlend = 0.22f;
            _playerSlideSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _playerSlideSource.minDistance = 1.5f;
            _playerSlideSource.maxDistance = 24f;
            _playerSlideSource.spread = 35f;
            _playerSlideSource.dopplerLevel = 0f;
            _playerSlideSource.priority = 10;
            if (sfxMixerGroup != null)
            {
                _playerSlideSource.outputAudioMixerGroup = sfxMixerGroup;
            }
#if !UNITY_WEBGL
            _playerSlideLowPass = slideGo.AddComponent<AudioLowPassFilter>();
            _playerSlideLowPass.cutoffFrequency = normalLowPassHz;
            _playerSlideLowPass.lowpassResonanceQ = 1.0f;
            _playerSlideLowPass.enabled = false;
#endif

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

            // Dedicated 2-voice concrete-hall early-reflection slapback pool layered when player fires indoors.
            const int indoorTailVoices = 2;
            _playerIndoorTailPool = new PlayerGunVoice[indoorTailVoices];

            GameObject indoorRoot = new GameObject("PlayerIndoorTailPool");
            indoorRoot.transform.SetParent(transform, false);

            for (int i = 0; i < indoorTailVoices; i++)
            {
                _playerIndoorTailPool[i] = CreatePlayerGunVoice(
                    indoorRoot.transform,
                    $"PlayerIndoorTail_{i:00}",
                    spatialBlend: 0.24f,
                    minDistance: 2.0f,
                    maxDistance: 45.0f,
                    spread: 65f,
                    priority: 14,
                    attachIndoorReverb: true);
            }
        }

        private PlayerGunVoice CreatePlayerGunVoice(
            Transform parent,
            string childName,
            float spatialBlend,
            float minDistance,
            float maxDistance,
            float spread,
            int priority,
            bool attachIndoorReverb = false)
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

            AudioReverbFilter reverb = null;
            if (attachIndoorReverb)
            {
                reverb = go.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.User;
                reverb.dryLevel = 0f;
                reverb.room = -1100f;
                reverb.roomHF = -480f;
                reverb.roomLF = -320f;
                reverb.decayTime = 0.42f;
                reverb.decayHFRatio = 0.65f;
                reverb.reflectionsLevel = -420f;
                reverb.reflectionsDelay = 0.008f;
                reverb.reverbLevel = -1250f;
                reverb.reverbDelay = 0.018f;
                reverb.hfReference = 4500f;
                reverb.lfReference = 240f;
                reverb.diffusion = 90f;
                reverb.density = 85f;
                reverb.enabled = false;
            }
#endif

            return new PlayerGunVoice
            {
                Host = go,
                Transform = go.transform,
                Source = src,
#if !UNITY_WEBGL
                LowPass = lpf,
                Reverb = reverb,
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
                    OcclusionLowPassHz = normalLowPassHz,
#endif
                    Bus = AudioBusGroup.SFX,
                    BaseVolume = 1f,
                    OcclusionGain = 1f,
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
                    _autoBurstHitCount = 0;
                    StopSlideWhooshV10(0.08f);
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
                    _autoBurstHitCount = 0;
                    StopSlideWhooshV10(0.08f);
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

            bool isEnemyShot = id == SoundEventId.ShotEnemyRifle
                || id == SoundEventId.ShotEnemySMG
                || id == SoundEventId.ShotEnemyLMG;
            bool isFootstep = id == SoundEventId.FootstepConcrete
                || id == SoundEventId.FootstepMetal
                || id == SoundEventId.FootstepDirt;
            bool isExplosion = id == SoundEventId.ExplosionFrag
                || id == SoundEventId.ExplosionBarrel;

            if (enableSpatialAcoustics && (isEnemyShot || isFootstep || isExplosion) && entry.SpatialBlend > 0.001f)
            {
                bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain);
                if (isFootstep && distToListener <= remoteFootstepMinDistance)
                {
                    isOccluded = false;
                    occGain = 1f;
                }

                float occCutoff = 22000f;
#if !UNITY_WEBGL
                occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener) : normalLowPassHz;
#endif
                PlayEntryWithOcclusion(entry, worldPosition, volumeScale, pitchScale, occGain, occCutoff);

                if (isEnemyShot)
                {
                    string distCode = id == SoundEventId.ShotEnemyLMG
                        ? "MG55"
                        : (id == SoundEventId.ShotEnemyRifle ? "VX4" : "PDW7");
                    TryPlayDistantGunfireTail(distCode, worldPosition, distToListener, isOccluded, volumeScale);
                }
            }
            else
            {
                PlayEntry(entry, worldPosition, volumeScale, pitchScale);
            }

            // Explosions trigger brief tactical shellshock muffling when detonating nearby
            if (isExplosion)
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
            else if (entry.Bus == AudioBusGroup.UI && _uiOneShotSources != null && _uiOneShotSources.Length > 0)
            {
                PlayClipOn2DPool(_uiOneShotSources, ref _uiOneShotCursor, clip, entry.Bus, entry.Volume * volumeScale, pitch, 0f);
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
                string legacyCode = weapon == WeaponId.M4A1 ? "VX4" : (weapon == WeaponId.MP7 ? "PDW7" : "P45");
                PlayPlayerWeaponSubThump(legacyCode, 1f);
                PlayPlayerIndoorTailSlap(worldPosition, legacyCode, 1f);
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

                    PlayPlayerWeaponSubThump(normalized, clampedScale);
                    PlayPlayerIndoorTailSlap(worldPosition, normalized, clampedScale);

                    if (bank.HasFireTailClips && bank.FireTailVolume > 0.001f)
                    {
                        AudioClip tailClip = bank.PickFireTailClip(out float tailPitch);
                        if (tailClip != null)
                        {
                            // Indoors: let tight concrete early-reflection slapback dominate; outdoors: bloom open-air tail.
                            float outdoorTailScale = enableSpatialAcoustics ? Mathf.Lerp(1.0f, 0.58f, _indoorFactor) : 1.0f;
                            PlayPlayerWeaponTailClip(
                                tailClip,
                                worldPosition,
                                bank.FireTailVolume * clampedScale * outdoorTailScale,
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
                    bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain);
                    float occCutoff = 22000f;
#if !UNITY_WEBGL
                    occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener) : normalLowPassHz;
#endif
                    float enemyVol = bank.FireVolume * bank.EnemyFireVolumeScale * clampedScale;
                    PlayClipOnSpatialPoolOccluded(
                        fireClip,
                        AudioBusGroup.SFX,
                        worldPosition,
                        enemyVol,
                        Mathf.Clamp(clipPitch, 0.5f, 2.0f),
                        bank.EnemySpatialBlend,
                        Mathf.Max(2.5f, bank.MinDistance),
                        Mathf.Max(bank.MaxDistance, 75f),
                        Mathf.Clamp(bank.Priority + 16, 16, 96),
                        occGain,
                        occCutoff);

                    if (bank.HasFireTailClips && bank.FireTailVolume > 0.001f)
                    {
                        AudioClip tailClip = bank.PickFireTailClip(out float tailPitch);
                        if (tailClip != null)
                        {
                            float tailOccGain = isOccluded ? Mathf.Lerp(1f, occGain, 0.65f) : 1f;
                            float tailCutoff = 22000f;
#if !UNITY_WEBGL
                            tailCutoff = isOccluded ? distantTailOccludedCutoffHz : normalLowPassHz;
#endif
                            float farTrim = enableSpatialAcoustics
                                ? Mathf.Lerp(1.0f, 0.45f, Mathf.InverseLerp(32f, distantTailFullMeters, distToListener))
                                : 1.0f;
                            PlayClipOnSpatialPoolOccluded(
                                tailClip,
                                AudioBusGroup.SFX,
                                worldPosition,
                                bank.FireTailVolume * 0.45f * clampedScale * farTrim,
                                Mathf.Clamp(tailPitch, 0.5f, 2.0f),
                                1f,
                                Mathf.Max(4.0f, bank.MinDistance * 1.5f),
                                Mathf.Max(bank.MaxDistance * 1.15f, 110f),
                                104,
                                tailOccGain,
                                tailCutoff);
                        }
                    }

                    TryPlayDistantGunfireTail(normalized, worldPosition, distToListener, isOccluded, clampedScale);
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
                bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain);
                float occCutoff = 22000f;
#if !UNITY_WEBGL
                occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener) : normalLowPassHz;
#endif
                PlayClipOnSpatialPoolOccluded(
                    tailClip,
                    AudioBusGroup.SFX,
                    worldPosition,
                    scaledVol * 0.72f,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    1f,
                    Mathf.Max(3.5f, bank.MinDistance * 1.5f),
                    Mathf.Max(bank.MaxDistance * 1.15f, 110f),
                    96,
                    occGain,
                    occCutoff);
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
        /// Frozen Phase 8A tactile combat hit confirmation API (preserved 100% backward compatible).
        /// Automatically delegates to PlayHitFeedbackV10 with automatic rapid-burst pitch progression.
        /// </summary>
        public void PlayHitImpactFeedback(bool isHeadshot, bool isArmorHit, bool isKill)
        {
            PlayHitFeedbackV10(isHeadshot, isArmorHit, isKill, burstHitIndex: -1, multiKillCount: 0);
        }

        // =====================================================================
        // V10 Tactical Impact, Armor-Break, Kill-Confirm, Low-Ammo & Slide API
        // =====================================================================

        /// <summary>
        /// Frozen V10 combat hit, headshot, kill-confirm &amp; multi-kill audio feedback API.
        /// Routed exclusively through dedicated non-starved 2D feedback voice pools so rapid full-auto
        /// gunfire never steals or clips hit/kill cues. Safely falls back to legacy banks if unbound.
        /// - burstHitIndex: 0, 1, 2... explicit zero-based burst hit index (+0.025 pitch/hit, cap +0.15);
        ///                  pass -1 to auto-track consecutive hits inside burstHitResetWindowSeconds (0.45s).
        /// - multiKillCount: when isKill &amp;&amp; multiKillCount &gt;= 2, layers ascending tactical lock chime
        ///                   with escalating pitch ladder 1.00 (1x) -&gt; 1.08 (2x) -&gt; 1.16 (3x) -&gt; 1.25 (4x) -&gt; 1.35 (5x+).
        /// </summary>
        public void PlayHitFeedbackV10(bool isHeadshot, bool isArmor, bool isKill, int burstHitIndex = 0, int multiKillCount = 0)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;

            if (!isHeadshot && !isArmor && !isKill)
            {
                if (now - _lastBodyHitUnscaledTime < bodyHitMinIntervalSeconds)
                {
                    return;
                }

                _lastBodyHitUnscaledTime = now;
            }

            int effectiveBurstIndex;
            if (burstHitIndex < 0)
            {
                if (now - _lastBurstHitUnscaledTime <= burstHitResetWindowSeconds)
                {
                    _autoBurstHitCount = Mathf.Min(_autoBurstHitCount + 1, 16);
                }
                else
                {
                    _autoBurstHitCount = 0;
                }
                effectiveBurstIndex = _autoBurstHitCount;
            }
            else
            {
                effectiveBurstIndex = burstHitIndex;
                _autoBurstHitCount = burstHitIndex;
            }

            _lastBurstHitUnscaledTime = now;
            _lastHitFeedbackUnscaledTime = now;

            float burstPitchBonus = Mathf.Min(Mathf.Max(0, effectiveBurstIndex) * burstHitPitchStep, burstHitPitchMaxBonus);

            // 1. Primary hit / armor / headshot layer (prefer V10 banks, seamless fallback to legacy)
            if (isHeadshot)
            {
                float headPitchScale = 1f + burstPitchBonus * 0.60f;
                bool hasV10KillHeadshot = isKill && library.KillHeadshotV10 != null && library.KillHeadshotV10.HasClips;
                float headVolScale = hasV10KillHeadshot ? 0.78f : 1.0f;

                if (library.HitHeadshotV10 != null && library.HitHeadshotV10.HasClips)
                {
                    PlayEntryOn2DPool(library.HitHeadshotV10, _feedbackHitSources, ref _feedbackHitCursor, headVolScale, 0f, headPitchScale);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.HitmarkerHeadshot, _feedbackHitSources, ref _feedbackHitCursor, headVolScale, 0f, headPitchScale);
                }

                if (isArmor)
                {
                    SoundEventEntry armorEntry = (library.HitArmorV10 != null && library.HitArmorV10.HasClips)
                        ? library.HitArmorV10
                        : library.HitmarkerArmorVisor;
                    if (armorEntry != null && armorEntry.HasClips)
                    {
                        PlayEntryOn2DPool(armorEntry, _feedbackArmorSources, ref _feedbackArmorCursor, headshotArmorLayerScale, 0f, 1f + burstPitchBonus * 0.50f);
                    }
                }
            }
            else if (isArmor)
            {
                float armorPitchScale = 1f + burstPitchBonus;
                float armorVolScale = isKill ? 0.90f : 1.0f;
                if (library.HitArmorV10 != null && library.HitArmorV10.HasClips)
                {
                    PlayEntryOn2DPool(library.HitArmorV10, _feedbackArmorSources, ref _feedbackArmorCursor, armorVolScale, 0f, armorPitchScale);
                }
                else if (library.HitmarkerArmorVisor != null && library.HitmarkerArmorVisor.HasClips)
                {
                    PlayEntryOn2DPool(library.HitmarkerArmorVisor, _feedbackArmorSources, ref _feedbackArmorCursor, armorVolScale, 0f, armorPitchScale);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.HitmarkerBody, _feedbackHitSources, ref _feedbackHitCursor, armorVolScale, 0f, armorPitchScale);
                }
            }
            else
            {
                float bodyPitchScale = 1f + burstPitchBonus;
                float bodyVolScale = isKill ? 0.88f : 1.0f;
                if (library.HitBodyV10 != null && library.HitBodyV10.HasClips)
                {
                    PlayEntryOn2DPool(library.HitBodyV10, _feedbackHitSources, ref _feedbackHitCursor, bodyVolScale, 0f, bodyPitchScale);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.HitmarkerBody, _feedbackHitSources, ref _feedbackHitCursor, bodyVolScale, 0f, bodyPitchScale);
                }
            }

            // 2. Kill confirm & headshot kill confirm layer (15ms micro-stagger for dual-transient clarity)
            if (isKill)
            {
                if (isHeadshot && library.KillHeadshotV10 != null && library.KillHeadshotV10.HasClips)
                {
                    PlayEntryOn2DPool(library.KillHeadshotV10, _feedbackKillSources, ref _feedbackKillCursor, 1.0f, killConfirmLayerDelaySeconds, 1.0f);
                    TriggerDuck(
                        library.KillHeadshotV10.DuckStrength > 0.01f ? library.KillHeadshotV10.DuckStrength : 0.34f,
                        library.KillHeadshotV10.DuckDuration > 0.01f ? library.KillHeadshotV10.DuckDuration : 0.22f);
                }
                else if (library.KillConfirmV10 != null && library.KillConfirmV10.HasClips)
                {
                    PlayEntryOn2DPool(library.KillConfirmV10, _feedbackKillSources, ref _feedbackKillCursor, 1.0f, killConfirmLayerDelaySeconds, 1.0f);
                    TriggerDuck(
                        library.KillConfirmV10.DuckStrength > 0.01f ? library.KillConfirmV10.DuckStrength : 0.28f,
                        library.KillConfirmV10.DuckDuration > 0.01f ? library.KillConfirmV10.DuckDuration : 0.18f);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.KillConfirm, _feedbackKillSources, ref _feedbackKillCursor, 1.0f, killConfirmLayerDelaySeconds, 1.0f);
                    TriggerDuck(0.28f, 0.18f);
                }

                // 3. Ascending multi-kill tactical lock chime (2x..5x+)
                if (multiKillCount >= 2 && library.MultiKillChimeV10 != null && library.MultiKillChimeV10.HasClips)
                {
                    float streakPitch = GetMultiKillPitch(multiKillCount);
                    float streakVolScale = Mathf.Lerp(0.86f, 1.08f, Mathf.InverseLerp(2f, 5f, multiKillCount));
                    PlayEntryOn2DPool(
                        library.MultiKillChimeV10,
                        _feedbackMultiKillSources,
                        ref _feedbackMultiKillCursor,
                        streakVolScale,
                        multiKillChimeDelaySeconds,
                        streakPitch);
                }
            }
        }

        /// <summary>
        /// Plays the dramatic V10 shattering ceramic/composite ballistic plate burst when enemy armor
        /// or helmet drops to zero. Routed on a dedicated non-starved 2D feedback voice pool.
        /// Pass isHelmet: true for a brighter (+0.12) helmet-pop shatter with subtle metallic ring.
        /// </summary>
        public void PlayArmorBreakV10(bool isHelmet = false)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastArmorBreakUnscaledTime < armorBreakMinIntervalSeconds)
            {
                return;
            }
            _lastArmorBreakUnscaledTime = now;

            float pitchScale = isHelmet ? 1.12f : 1.0f;
            if (library.ArmorBreakV10 != null && library.ArmorBreakV10.HasClips)
            {
                PlayEntryOn2DPool(library.ArmorBreakV10, _feedbackArmorBreakSources, ref _feedbackArmorBreakCursor, 1.0f, 0f, pitchScale);
                TriggerDuck(
                    library.ArmorBreakV10.DuckStrength > 0.01f ? library.ArmorBreakV10.DuckStrength : 0.24f,
                    library.ArmorBreakV10.DuckDuration > 0.01f ? library.ArmorBreakV10.DuckDuration : 0.16f);

                if (isHelmet)
                {
                    SoundEventEntry visorRing = (library.HitArmorV10 != null && library.HitArmorV10.HasClips)
                        ? library.HitArmorV10
                        : library.HitmarkerArmorVisor;
                    if (visorRing != null && visorRing.HasClips)
                    {
                        PlayEntryOn2DPool(visorRing, _feedbackArmorSources, ref _feedbackArmorCursor, 0.36f, 0.008f, 1.18f);
                    }
                }
                return;
            }

            // Legacy fallback if V10 ArmorBreak clips have not been bound yet
            SoundEventEntry fallback = (library.HitArmorV10 != null && library.HitArmorV10.HasClips)
                ? library.HitArmorV10
                : library.HitmarkerArmorVisor;
            if (fallback != null && fallback.HasClips)
            {
                PlayEntryOn2DPool(fallback, _feedbackArmorBreakSources, ref _feedbackArmorBreakCursor, 1.0f, 0f, isHelmet ? 1.16f : 0.94f);
            }
        }

        /// <summary>
        /// Layers a subtle dry metallic magazine-follower click under player shots when magazine
        /// drops to &lt;= 25% remaining capacity. No-ops cleanly above threshold.
        /// Intensity &amp; pitch rise subtly as remainingRatio drops from 0.25 toward 0.0.
        /// </summary>
        public void PlayLowAmmoLayerV10(float remainingRatio)
        {
            if (!_initialized || library == null || float.IsNaN(remainingRatio) || remainingRatio > lowAmmoThresholdRatio)
            {
                return;
            }

            if (library.LowAmmoTickV10 == null || !library.LowAmmoTickV10.HasClips)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastLowAmmoTickUnscaledTime < lowAmmoMinIntervalSeconds)
            {
                return;
            }
            _lastLowAmmoTickUnscaledTime = now;

            float clampedRatio = Mathf.Clamp01(remainingRatio);
            float urgency = Mathf.InverseLerp(lowAmmoThresholdRatio, 0f, clampedRatio);
            float volScale = Mathf.Lerp(0.45f, 1.05f, urgency);
            float pitchScale = Mathf.Lerp(0.96f, 1.18f, urgency);

            PlayEntryOn2DPool(library.LowAmmoTickV10, _lowAmmoTickSources, ref _lowAmmoTickCursor, volScale, 0f, pitchScale);
        }

        /// <summary>
        /// Plays the extended (~0.95s) tactical concrete/gravel knee-pad slide scrape + cloth whoosh +
        /// boot heel drag on a dedicated player movement voice. Cleanly retriggers on chained slides
        /// and falls back to legacy SoundEventId.Slide if V10 clips are unbound.
        /// </summary>
        public void PlaySlideWhooshV10(Vector3 worldPos)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            SoundEventEntry entry = (library.SlideBoostV10 != null && library.SlideBoostV10.HasClips)
                ? library.SlideBoostV10
                : null;
            if (entry == null && !library.TryGetEvent(SoundEventId.Slide, out entry))
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            if (_playerSlideSource == null)
            {
                PlayClipOnSpatialPool(
                    clip,
                    AudioBusGroup.SFX,
                    worldPos,
                    entry.Volume,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    spatialBlend: 0.22f,
                    minDist: entry.MinDistance,
                    maxDist: entry.MaxDistance,
                    priority: 10);
                return;
            }

            if (_playerSlideTransform != null)
            {
                _playerSlideTransform.position = worldPos;
            }

            _playerSlideBaseVolume = Mathf.Clamp(entry.Volume, 0f, 1.5f);
            _playerSlideFadeCurrent = 1f;
            _playerSlideFadeRate = 0f;

            _playerSlideSource.Stop();
            _playerSlideSource.outputAudioMixerGroup = ResolveMixerGroup(AudioBusGroup.SFX);
            _playerSlideSource.clip = clip;
            _playerSlideSource.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            _playerSlideSource.spatialBlend = Mathf.Clamp01(entry.SpatialBlend);
            _playerSlideSource.minDistance = Mathf.Max(0.5f, entry.MinDistance);
            _playerSlideSource.maxDistance = Mathf.Max(_playerSlideSource.minDistance + 1f, entry.MaxDistance);
            _playerSlideSource.priority = Mathf.Clamp(entry.Priority, 0, 256);
            _playerSlideSource.volume = ComputePlayerSlideVolume();

#if !UNITY_WEBGL
            if (_playerSlideLowPass != null)
            {
                bool shouldMuffle = _currentLowPassHz < 19500f;
                _playerSlideLowPass.enabled = shouldMuffle;
                if (shouldMuffle)
                {
                    _playerSlideLowPass.cutoffFrequency = _currentLowPassHz;
                }
            }
#endif

            _playerSlideSource.Play();
        }

        /// <summary>
        /// Smoothly fades out an active V10 slide whoosh (optional helper for crisp slide-jump cancels).
        /// </summary>
        public void StopSlideWhooshV10(float fadeSeconds = 0.12f)
        {
            if (_playerSlideSource == null || !_playerSlideSource.isPlaying)
            {
                _playerSlideFadeCurrent = 0f;
                _playerSlideFadeRate = 0f;
                return;
            }

            if (fadeSeconds <= 0.005f)
            {
                _playerSlideSource.Stop();
                _playerSlideFadeCurrent = 0f;
                _playerSlideFadeRate = 0f;
                return;
            }

            _playerSlideFadeRate = Mathf.Max(_playerSlideFadeRate, 1f / fadeSeconds);
        }

        /// <summary>
        /// Returns the escalating multi-kill harmonic pitch multiplier:
        /// 1x = 1.00, 2x = 1.08, 3x = 1.16, 4x = 1.25, 5x+ = 1.35.
        /// </summary>
        public static float GetMultiKillPitch(int multiKillCount)
        {
            int idx = Mathf.Clamp(multiKillCount - 1, 0, MultiKillPitchLadder.Length - 1);
            return MultiKillPitchLadder[idx];
        }

        // =====================================================================
        // V13 Spatial Foley & Defensive Player Armor Feedback API
        // =====================================================================

        /// <summary>
        /// Plays the tactical vault / obstacle mantle foley (gloved hand-slap + nylon gear shift + boot hoist).
        /// 100% null/unbound-safe and falls back gently to SoundEventId.Jump if V13 clips are unbound.
        /// </summary>
        public void PlayVaultFoley(Vector3 worldPos)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastVaultFoleyUnscaledTime < 0.12f)
            {
                return;
            }
            _lastVaultFoleyUnscaledTime = now;

            if (library.VaultMantleV13 != null && library.VaultMantleV13.HasClips)
            {
                PlayEntry(library.VaultMantleV13, worldPos, 1f, 1f);
                return;
            }

            PlayOneShot(SoundEventId.Jump, worldPos, 0.62f, 0.88f);
        }

        /// <summary>
        /// Plays the defensive dull ceramic/ballistic-composite helmet THWACK-RING when the local player's
        /// own helmet absorbs incoming fire. Spectrally distinct from outgoing offensive headshot chimes,
        /// routed on a dedicated non-starved 2D defensive feedback pool.
        /// </summary>
        public void PlayPlayerHelmetAbsorb()
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastPlayerHelmetAbsorbUnscaledTime < 0.045f)
            {
                return;
            }
            _lastPlayerHelmetAbsorbUnscaledTime = now;

            if (library.PlayerHelmetAbsorbV13 != null && library.PlayerHelmetAbsorbV13.HasClips)
            {
                PlayEntryOn2DPool(
                    library.PlayerHelmetAbsorbV13,
                    _feedbackDefensiveSources,
                    ref _feedbackDefensiveCursor,
                    1.0f,
                    0f,
                    1.0f);
                if (library.PlayerHelmetAbsorbV13.DuckStrength > 0.01f)
                {
                    TriggerDuck(library.PlayerHelmetAbsorbV13.DuckStrength, library.PlayerHelmetAbsorbV13.DuckDuration);
                }
                return;
            }

            // Never reuse outgoing offensive HitmarkerHeadshot as a defensive fallback.
            PlayEventOn2DPool(SoundEventId.PlayerHurt, _feedbackDefensiveSources, ref _feedbackDefensiveCursor, 0.85f, 0f, 0.82f);
        }

        /// <summary>
        /// Plays the punchy muffled ballistic chest-plate THUD when the local player's body armor
        /// absorbs enemy fire. Routed on a dedicated non-starved 2D defensive feedback pool.
        /// </summary>
        public void PlayPlayerBodyArmorHit()
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastPlayerBodyArmorHitUnscaledTime < 0.040f)
            {
                return;
            }
            _lastPlayerBodyArmorHitUnscaledTime = now;

            if (library.PlayerBodyArmorHitV13 != null && library.PlayerBodyArmorHitV13.HasClips)
            {
                PlayEntryOn2DPool(
                    library.PlayerBodyArmorHitV13,
                    _feedbackDefensiveSources,
                    ref _feedbackDefensiveCursor,
                    1.0f,
                    0f,
                    1.0f);
                if (library.PlayerBodyArmorHitV13.DuckStrength > 0.01f)
                {
                    TriggerDuck(library.PlayerBodyArmorHitV13.DuckStrength, library.PlayerBodyArmorHitV13.DuckDuration);
                }
                return;
            }

            PlayEventOn2DPool(SoundEventId.PlayerHurt, _feedbackDefensiveSources, ref _feedbackDefensiveCursor, 0.78f, 0f, 0.90f);
        }

        /// <summary>
        /// Plays subtle metallic swivel / cloth handling rattle for first-person weapon inspect.
        /// Safely no-ops if V13 inspect clip is not yet bound.
        /// </summary>
        public void PlayWeaponInspectFoley(Vector3 worldPos)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastInspectFoleyUnscaledTime < 0.25f)
            {
                return;
            }
            _lastInspectFoleyUnscaledTime = now;

            if (library.WeaponInspectV13 != null && library.WeaponInspectV13.HasClips)
            {
                PlayEntry(library.WeaponInspectV13, worldPos, 1f, 1f);
            }
        }

        private void PlayPlayerWeaponSubThump(string normalizedWeaponCode, float volumeScale)
        {
            if (!enablePlayerWeaponSubThump || weaponSubThumpMasterScale <= 0.001f || library == null)
            {
                return;
            }

            AudioClip thumpClip = library.WeaponThumpSubV10;
            if (thumpClip == null || _playerSubThumpSources == null || _playerSubThumpSources.Length == 0)
            {
                return;
            }

            GetCaliberSubThumpProfile(normalizedWeaponCode, out float caliberGain, out float caliberPitch);
            if (caliberGain <= 0.001f)
            {
                return;
            }

            float now = Time.unscaledTime;
            float sinceLast = now - _lastPlayerSubThumpUnscaledTime;
            _lastPlayerSubThumpUnscaledTime = now;

            // Gentle headroom trim during rapid full-auto sprays so sub-bass stays tight & punchy (zero mud/clipping)
            float rapidTrim = sinceLast < 0.14f ? 0.76f : 1.0f;
            float stateFactor = DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb);
            float baseVol = Mathf.Clamp01(caliberGain * weaponSubThumpMasterScale * Mathf.Clamp(volumeScale, 0f, 1.3f) * rapidTrim * stateFactor);
            float pitch = Mathf.Clamp(caliberPitch + UnityEngine.Random.Range(-0.025f, 0.025f), 0.70f, 1.35f);

            PlayClipOn2DPool(_playerSubThumpSources, ref _playerSubThumpCursor, thumpClip, AudioBusGroup.SFX, baseVol, pitch, 0f);
        }

        private static void GetCaliberSubThumpProfile(string normalizedCode, out float gain, out float pitch)
        {
            if (string.Equals(normalizedCode, "SR7", StringComparison.Ordinal))
            {
                gain = 0.98f;
                pitch = 0.86f;
                return;
            }
            if (string.Equals(normalizedCode, "B12", StringComparison.Ordinal))
            {
                gain = 0.96f;
                pitch = 0.90f;
                return;
            }
            if (string.Equals(normalizedCode, "HC50", StringComparison.Ordinal))
            {
                gain = 0.90f;
                pitch = 0.94f;
                return;
            }
            if (string.Equals(normalizedCode, "KR76", StringComparison.Ordinal))
            {
                gain = 0.68f;
                pitch = 0.98f;
                return;
            }
            if (string.Equals(normalizedCode, "MG55", StringComparison.Ordinal))
            {
                gain = 0.64f;
                pitch = 0.95f;
                return;
            }
            if (string.Equals(normalizedCode, "VX4", StringComparison.Ordinal))
            {
                gain = 0.50f;
                pitch = 1.05f;
                return;
            }
            if (string.Equals(normalizedCode, "PDW7", StringComparison.Ordinal))
            {
                gain = 0.34f;
                pitch = 1.14f;
                return;
            }
            if (string.Equals(normalizedCode, "P45", StringComparison.Ordinal))
            {
                gain = 0.40f;
                pitch = 1.10f;
                return;
            }

            gain = 0.44f;
            pitch = 1.00f;
        }

        private float ComputePlayerSlideVolume()
        {
            float busGain = GetSoftwareBusGain(AudioBusGroup.SFX);
            float stateFactor = DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb);
            return Mathf.Clamp01(_playerSlideBaseVolume * _playerSlideFadeCurrent * busGain * stateFactor);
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
                if (slotIndex == 0)
                {
                    PlayPlayerIndoorTailSlap(worldPos, "B12", Mathf.Clamp(volumeScale, 0f, 1.5f));
                }
            }
            else
            {
                float loPitch = Mathf.Min(pitchMin, pitchMax);
                float hiPitch = Mathf.Max(pitchMin, pitchMax);
                float pitch = Mathf.Approximately(loPitch, hiPitch) ? loPitch : UnityEngine.Random.Range(loPitch, hiPitch);

                if (enableSpatialAcoustics && slotIndex == 9)
                {
                    bool isOccluded = EvaluateWallOcclusion(worldPos, out float distToListener, out float occGain);
                    float occCutoff = 22000f;
#if !UNITY_WEBGL
                    occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener) : normalLowPassHz;
#endif
                    PlayClipOnSpatialPoolOccluded(
                        clip,
                        AudioBusGroup.SFX,
                        worldPos,
                        scaledVolume,
                        Mathf.Clamp(pitch, 0.5f, 2.0f),
                        spatialBlend,
                        minDistance,
                        maxDistance,
                        priority,
                        occGain,
                        occCutoff);
                }
                else
                {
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
                }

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
            UpdateIndoorAcousticProbe(dt);
            ProcessScheduledQueue();
            UpdateContinuousLoopsAndVoices(dt);
        }

        private void PlayEventOn2DPool(SoundEventId id, AudioSource[] pool, ref int cursor, float volumeScale, float delaySeconds, float pitchScale = 1f)
        {
            if (library == null || id == SoundEventId.None)
            {
                return;
            }

            if (!library.TryGetEvent(id, out SoundEventEntry entry))
            {
                return;
            }

            PlayEntryOn2DPool(entry, pool, ref cursor, volumeScale, delaySeconds, pitchScale);
        }

        private void PlayEntryOn2DPool(SoundEventEntry entry, AudioSource[] pool, ref int cursor, float volumeScale, float delaySeconds, float pitchScale = 1f)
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

            PlayClipOn2DPool(pool, ref cursor, clip, entry.Bus, entry.Volume * volumeScale, pitch * pitchScale, delaySeconds);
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
            float defaultCutoff = 22000f;
#if !UNITY_WEBGL
            defaultCutoff = normalLowPassHz;
#endif
            PlayEntryWithOcclusion(entry, worldPosition, volumeScale, pitchScale, 1f, defaultCutoff);
        }

        private void PlayEntryWithOcclusion(
            SoundEventEntry entry,
            Vector3 worldPosition,
            float volumeScale,
            float pitchScale,
            float occlusionGain,
            float occlusionLowPassHz)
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
                PlayClipOnSpatialPoolOccluded(
                    clip,
                    entry.Bus,
                    worldPosition,
                    entry.Volume * volumeScale,
                    finalPitch,
                    entry.SpatialBlend,
                    entry.MinDistance,
                    entry.MaxDistance,
                    entry.Priority,
                    occlusionGain,
                    occlusionLowPassHz);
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
            float defaultCutoff = 22000f;
#if !UNITY_WEBGL
            defaultCutoff = normalLowPassHz;
#endif
            PlayClipOnSpatialPoolOccluded(
                clip,
                bus,
                worldPosition,
                baseVolume,
                pitch,
                spatialBlend,
                minDist,
                maxDist,
                priority,
                1f,
                defaultCutoff);
        }

        private void PlayClipOnSpatialPoolOccluded(
            AudioClip clip,
            AudioBusGroup bus,
            Vector3 worldPosition,
            float baseVolume,
            float pitch,
            float spatialBlend,
            float minDist,
            float maxDist,
            int priority,
            float occlusionGain,
            float occlusionLowPassHz)
        {
            SpatialVoice voice = AcquireVoice(priority);
            if (voice == null)
            {
                return;
            }

            voice.Transform.position = worldPosition;
            voice.Bus = bus;
            voice.BaseVolume = Mathf.Clamp(baseVolume, 0f, 1.5f);
            voice.OcclusionGain = Mathf.Clamp01(occlusionGain);
            voice.Priority = priority;
            voice.StartUnscaledTime = Time.unscaledTime;
            voice.Active = true;
#if !UNITY_WEBGL
            voice.OcclusionLowPassHz = Mathf.Clamp(occlusionLowPassHz, 250f, normalLowPassHz);
#endif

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
                float effectiveCutoff = Mathf.Min(_currentLowPassHz, voice.OcclusionLowPassHz);
                bool shouldMuffle = effectiveCutoff < 19500f && bus == AudioBusGroup.SFX;
                ApplyLowPass(voice.LowPass, shouldMuffle, effectiveCutoff);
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
            float dist = TryGetListenerPosition(out Vector3 listenerPos)
                ? Vector3.Distance(listenerPos, explosionPos)
                : 8f;
            float proximity = Mathf.Clamp01(1f - (dist / 16f));
            if (proximity > 0.1f)
            {
                _shellshockCurrent = Mathf.Max(_shellshockCurrent, proximity * maxStrength);
            }
        }

        // =====================================================================
        // V13 Real-Time Spatial Acoustics Helpers (Zero GC Allocation)
        // =====================================================================

        private bool TryGetListenerPosition(out Vector3 listenerPos)
        {
            if (_cachedListenerCamera == null || !_cachedListenerCamera.isActiveAndEnabled)
            {
                float now = Time.unscaledTime;
                if (now >= _nextCameraResolveUnscaledTime)
                {
                    _cachedListenerCamera = Camera.main;
                    _cachedListenerTransform = _cachedListenerCamera != null ? _cachedListenerCamera.transform : null;
                    _nextCameraResolveUnscaledTime = now + 0.5f;
                }
            }

            if (_cachedListenerTransform != null)
            {
                listenerPos = _cachedListenerTransform.position;
                return true;
            }

            listenerPos = transform.position;
            return false;
        }

        private int ResolveAcousticMask()
        {
            int mask = acousticGeometryMask.value;
            return mask != 0 ? mask : TacOpsLayers.WorldGeometryMask;
        }

        private void UpdateIndoorAcousticProbe(float dt)
        {
            if (!enableSpatialAcoustics)
            {
                _indoorTarget = 0f;
                _indoorFactor = dt > 0f
                    ? Mathf.MoveTowards(_indoorFactor, 0f, dt * indoorBlendSpeed)
                    : 0f;
                return;
            }

            if (!_isPaused)
            {
                float now = Time.unscaledTime;
                if (now >= _nextIndoorProbeUnscaledTime)
                {
                    _nextIndoorProbeUnscaledTime = now + Mathf.Max(0.08f, indoorProbeIntervalSeconds);
                    if (TryGetListenerPosition(out Vector3 origin))
                    {
                        int mask = ResolveAcousticMask();
                        float ceilDist = Mathf.Max(2.5f, indoorCeilingCheckDistance);
                        float sideDist = Mathf.Max(2.5f, indoorLateralCheckDistance);

                        float enclosure = 0f;

                        // Overhead rays carry majority weight (0.62) so outdoor walls alone stay open-air.
                        for (int i = 0; i < OverheadProbeDirs.Length; i++)
                        {
                            float w = i == 0 ? 0.30f : 0.08f;
                            if (Physics.Raycast(origin, OverheadProbeDirs[i], out RaycastHit hit, ceilDist, mask, QueryTriggerInteraction.Ignore))
                            {
                                float tightness = Mathf.Lerp(1.0f, 0.45f, hit.distance / ceilDist);
                                enclosure += w * tightness;
                            }
                        }

                        // Lateral horizontal cardinal rays (0.38 total) detect enclosed rooms vs open canopies.
                        for (int i = 0; i < LateralProbeDirs.Length; i++)
                        {
                            if (Physics.Raycast(origin, LateralProbeDirs[i], out RaycastHit hit, sideDist, mask, QueryTriggerInteraction.Ignore))
                            {
                                float tightness = Mathf.Lerp(1.0f, 0.25f, hit.distance / sideDist);
                                enclosure += 0.095f * tightness;
                            }
                        }

                        _indoorTarget = Mathf.Clamp01(enclosure);
                    }
                }
            }

            _indoorFactor = dt > 0f
                ? Mathf.Lerp(_indoorFactor, _indoorTarget, 1f - Mathf.Exp(-dt * indoorBlendSpeed))
                : _indoorTarget;
        }

        private bool EvaluateWallOcclusion(Vector3 sourcePos, out float distToListener, out float occlusionGain)
        {
            if (!TryGetListenerPosition(out Vector3 listenerPos))
            {
                distToListener = Vector3.Distance(transform.position, sourcePos);
                occlusionGain = 1f;
                return false;
            }

            Vector3 delta = sourcePos - listenerPos;
            distToListener = delta.magnitude;

            if (!enableSpatialAcoustics || distToListener < 1.35f)
            {
                occlusionGain = 1f;
                return false;
            }

            Vector3 dir = delta / distToListener;
            // Small inward endpoint clearances prevent false self-occlusion when hugging a doorway/ledge.
            Vector3 start = listenerPos + dir * 0.22f;
            Vector3 end = sourcePos - dir * 0.25f;
            if (Vector3.Dot(end - start, dir) <= 0.1f)
            {
                occlusionGain = 1f;
                return false;
            }

            bool hitWall = Physics.Linecast(start, end, ResolveAcousticMask(), QueryTriggerInteraction.Ignore);
            occlusionGain = hitWall ? DbToLinear(wallOcclusionAttenuationDb) : 1f;
            return hitWall;
        }

#if !UNITY_WEBGL
        private float ComputeOcclusionCutoffHz(float distToListener)
        {
            float lo = Mathf.Min(wallOcclusionCutoffMinHz, wallOcclusionCutoffMaxHz);
            float hi = Mathf.Max(wallOcclusionCutoffMinHz, wallOcclusionCutoffMaxHz);
            float distT = Mathf.InverseLerp(3f, 42f, distToListener);
            return Mathf.Lerp(hi, lo, distT);
        }
#endif

        private static bool IsHeavyDistantCaliber(string normalizedCode)
        {
            return string.Equals(normalizedCode, "SR7", StringComparison.Ordinal)
                || string.Equals(normalizedCode, "B12", StringComparison.Ordinal)
                || string.Equals(normalizedCode, "HC50", StringComparison.Ordinal)
                || string.Equals(normalizedCode, "MG55", StringComparison.Ordinal);
        }

        private static float GetIndoorSlapCaliberScale(string normalizedCode)
        {
            if (string.Equals(normalizedCode, "SR7", StringComparison.Ordinal)) return 1.18f;
            if (string.Equals(normalizedCode, "B12", StringComparison.Ordinal)) return 1.15f;
            if (string.Equals(normalizedCode, "HC50", StringComparison.Ordinal)) return 1.10f;
            if (string.Equals(normalizedCode, "MG55", StringComparison.Ordinal)) return 1.00f;
            if (string.Equals(normalizedCode, "KR76", StringComparison.Ordinal)) return 0.96f;
            if (string.Equals(normalizedCode, "VX4", StringComparison.Ordinal)) return 0.88f;
            if (string.Equals(normalizedCode, "P45", StringComparison.Ordinal)) return 0.78f;
            if (string.Equals(normalizedCode, "PDW7", StringComparison.Ordinal)) return 0.72f;
            return 0.86f;
        }

        private void PlayPlayerIndoorTailSlap(Vector3 worldPosition, string normalizedWeaponCode, float volumeScale)
        {
            if (!enableSpatialAcoustics || _indoorFactor <= 0.08f || indoorTailSlapMaxScale <= 0.001f || library == null)
            {
                return;
            }

            SoundEventEntry entry = library.IndoorTailSlapV13;
            if (entry == null || !entry.HasClips)
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            float indoorWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.85f, _indoorFactor));
            if (indoorWeight <= 0.01f)
            {
                return;
            }

            float now = Time.unscaledTime;
            float sincePrev = now - _lastIndoorTailUnscaledTime;
            _lastIndoorTailUnscaledTime = now;
            float rapidTrim = sincePrev < 0.16f ? 0.68f : 1.0f;

            float caliberScale = GetIndoorSlapCaliberScale(normalizedWeaponCode);
            float nominalVol = Mathf.Clamp(
                entry.Volume * indoorTailSlapMaxScale * indoorWeight * caliberScale * Mathf.Clamp(volumeScale, 0f, 1.4f) * rapidTrim,
                0f,
                1.15f);
            if (nominalVol <= 0.005f)
            {
                return;
            }

            PlayerGunVoice voice = AcquireFromPlayerPool(_playerIndoorTailPool);
            if (voice == null)
            {
                PlayClipOnSpatialPool(
                    clip,
                    AudioBusGroup.SFX,
                    worldPosition,
                    nominalVol,
                    Mathf.Clamp(pitch, 0.5f, 2.0f),
                    entry.SpatialBlend,
                    entry.MinDistance,
                    entry.MaxDistance,
                    entry.Priority);
                return;
            }

            for (int i = 0; i < _playerIndoorTailPool.Length; i++)
            {
                PlayerGunVoice other = _playerIndoorTailPool[i];
                if (other != null && other != voice && other.Active && other.Source.isPlaying)
                {
                    other.TailDuckTarget = Mathf.Max(0.18f, other.TailDuckTarget * 0.45f);
                }
            }

            voice.Transform.position = worldPosition;
            voice.BaseVolume = nominalVol;
            voice.TailDuckCurrent = 1f;
            voice.TailDuckTarget = 1f;
            voice.StartUnscaledTime = now;
            voice.Active = true;

            AudioSource src = voice.Source;
            src.Stop();
            src.outputAudioMixerGroup = ResolveMixerGroup(AudioBusGroup.SFX);
            src.clip = clip;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.spatialBlend = Mathf.Clamp01(entry.SpatialBlend);
            src.minDistance = Mathf.Max(1.0f, entry.MinDistance);
            src.maxDistance = Mathf.Max(src.minDistance + 1f, entry.MaxDistance);
            src.priority = Mathf.Clamp(entry.Priority, 0, 256);
            src.volume = ComputePlayerWeaponVoiceVolume(voice);

#if !UNITY_WEBGL
            if (voice.LowPass != null)
            {
                bool shouldMuffle = _currentLowPassHz < 19500f;
                ApplyLowPass(voice.LowPass, shouldMuffle, _currentLowPassHz);
            }
            if (voice.Reverb != null)
            {
                bool enableReverb = _indoorFactor > 0.20f;
                voice.Reverb.enabled = enableReverb;
                if (enableReverb)
                {
                    voice.Reverb.room = Mathf.Lerp(-2200f, -850f, indoorWeight);
                    voice.Reverb.reflectionsLevel = Mathf.Lerp(-1200f, -340f, indoorWeight);
                    voice.Reverb.decayTime = Mathf.Lerp(0.30f, 0.48f, indoorWeight);
                }
            }
#endif

            src.Play();
        }

        private void TryPlayDistantGunfireTail(
            string normalizedWeaponCode,
            Vector3 worldPosition,
            float distToListener,
            bool isOccluded,
            float volumeScale)
        {
            if (!enableSpatialAcoustics || library == null || distantTailVolumeScale <= 0.001f || distToListener < distantTailStartMeters)
            {
                return;
            }

            bool isHeavy = IsHeavyDistantCaliber(normalizedWeaponCode);
            SoundEventEntry entry = isHeavy ? library.DistantHeavyBoomV13 : library.DistantRifleCrackV13;
            if (entry == null || !entry.HasClips)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (isHeavy)
            {
                if (now - _lastDistantHeavyTailUnscaledTime < distantTailMinIntervalSeconds)
                {
                    return;
                }
                _lastDistantHeavyTailUnscaledTime = now;
            }
            else
            {
                if (now - _lastDistantRifleTailUnscaledTime < distantTailMinIntervalSeconds)
                {
                    return;
                }
                _lastDistantRifleTailUnscaledTime = now;
            }

            float distNorm = Mathf.InverseLerp(distantTailStartMeters, Mathf.Max(distantTailStartMeters + 5f, distantTailFullMeters), distToListener);
            float distBlend = Mathf.Pow(Mathf.SmoothStep(0f, 1f, distNorm), 0.72f);
            if (distBlend <= 0.015f)
            {
                return;
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            // Distant echoes diffract slightly over rooftops when line-of-sight is blocked,
            // so apply a gentler partial occlusion than the direct dry muzzle transient.
            float tailOccGain = isOccluded ? DbToLinear(wallOcclusionAttenuationDb * 0.55f) : 1f;
            float tailOccCutoff = 22000f;
#if !UNITY_WEBGL
            tailOccCutoff = isOccluded ? distantTailOccludedCutoffHz : normalLowPassHz;
#endif
            float listenerIndoorTrim = Mathf.Lerp(1.0f, 0.62f, _indoorFactor);
            float baseVol = entry.Volume * distantTailVolumeScale * distBlend * listenerIndoorTrim * Mathf.Clamp(volumeScale, 0f, 1.4f);

            // Slight pitch darkening with extreme range simulates atmospheric dispersion.
            float farPitch = Mathf.Clamp(pitch * Mathf.Lerp(1.01f, 0.94f, distNorm), 0.5f, 2.0f);

            PlayClipOnSpatialPoolOccluded(
                clip,
                AudioBusGroup.SFX,
                worldPosition,
                baseVol,
                farPitch,
                entry.SpatialBlend,
                Mathf.Max(18f, entry.MinDistance),
                Mathf.Max(140f, entry.MaxDistance),
                entry.Priority,
                tailOccGain,
                tailOccCutoff);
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
                float indoorAtten = enableSpatialAcoustics ? Mathf.Lerp(1.0f, indoorAmbienceVolumeScale, _indoorFactor) : 1.0f;
                _ambienceSource.volume = Mathf.Clamp01(library.AmbienceBaseVolume * combatAtten * indoorAtten * duckGain * ambBus);
#if !UNITY_WEBGL
                float ambCutoff = _currentLowPassHz;
                if (enableSpatialAcoustics && _indoorFactor > 0.05f)
                {
                    ambCutoff = Mathf.Min(ambCutoff, Mathf.Lerp(normalLowPassHz, indoorAmbienceCutoffHz, _indoorFactor));
                }
                ApplyLowPass(_ambienceLowPass, ambCutoff < 19500f, ambCutoff);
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
            RefreshPlayerGunPool(_playerIndoorTailPool, dt
#if !UNITY_WEBGL
                , lpfActive
#endif
            );

            // 7b. Refresh dedicated V10 player slide whoosh voice (smooth cancel fade + pause/dead muffle)
            if (_playerSlideSource != null && _playerSlideSource.isPlaying)
            {
                if (_playerSlideFadeRate > 0f && dt > 0f)
                {
                    _playerSlideFadeCurrent = Mathf.MoveTowards(_playerSlideFadeCurrent, 0f, dt * _playerSlideFadeRate);
                    if (_playerSlideFadeCurrent <= 0.001f)
                    {
                        _playerSlideSource.Stop();
                        _playerSlideFadeRate = 0f;
                    }
                }

                if (_playerSlideSource.isPlaying)
                {
                    _playerSlideSource.volume = ComputePlayerSlideVolume();
#if !UNITY_WEBGL
                    ApplyLowPass(_playerSlideLowPass, lpfActive, _currentLowPassHz);
#endif
                }
            }
#if !UNITY_WEBGL
            else if (_playerSlideLowPass != null && _playerSlideLowPass.enabled)
            {
                _playerSlideLowPass.enabled = false;
            }
#endif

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
                        v.OcclusionGain = 1f;
#if !UNITY_WEBGL
                        v.OcclusionLowPassHz = normalLowPassHz;
                        if (v.LowPass != null && v.LowPass.enabled)
                        {
                            v.LowPass.enabled = false;
                        }
#endif
                        continue;
                    }

                    v.Source.volume = ComputeSpatialVoiceVolume(v);
#if !UNITY_WEBGL
                    float effectiveCutoff = Mathf.Min(_currentLowPassHz, v.OcclusionLowPassHz);
                    bool muffleVoice = effectiveCutoff < 19500f && v.Bus == AudioBusGroup.SFX;
                    ApplyLowPass(v.LowPass, muffleVoice, effectiveCutoff);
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
                    if (v.Reverb != null && v.Reverb.enabled)
                    {
                        v.Reverb.enabled = false;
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
            return AcquireFromPlayerPool(_playerTailPool);
        }

        private static PlayerGunVoice AcquireFromPlayerPool(PlayerGunVoice[] pool)
        {
            if (pool == null || pool.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < pool.Length; i++)
            {
                PlayerGunVoice v = pool[i];
                if (!v.Source.isPlaying)
                {
                    v.Active = false;
                    return v;
                }
            }

            PlayerGunVoice oldest = pool[0];
            for (int i = 1; i < pool.Length; i++)
            {
                if (pool[i].StartUnscaledTime < oldest.StartUnscaledTime)
                {
                    oldest = pool[i];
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
                if (isPlayer)
                {
                    PlayPlayerWeaponSubThump("B12", volumeScale);
                }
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
                if (isPlayer) PlayPlayerWeaponSubThump("MG55", volumeScale);
            }
            else if (string.Equals(normalizedCode, "SR7", StringComparison.Ordinal)
                || string.Equals(normalizedCode, "KR76", StringComparison.Ordinal))
            {
                PlayOneShot(isPlayer ? SoundEventId.ShotM4A1 : SoundEventId.ShotEnemyRifle, worldPosition, volumeScale, 0.88f);
                if (isPlayer) PlayPlayerWeaponSubThump(normalizedCode, volumeScale);
            }
            else if (string.Equals(normalizedCode, "HC50", StringComparison.Ordinal))
            {
                PlayOneShot(SoundEventId.ShotM1911, worldPosition, volumeScale, 0.84f);
                if (isPlayer) PlayPlayerWeaponSubThump("HC50", volumeScale);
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
            return Mathf.Clamp01(voice.BaseVolume * voice.OcclusionGain * busGain * stateFactor);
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
