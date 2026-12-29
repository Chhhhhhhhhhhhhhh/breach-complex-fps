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
    public sealed partial class TacOpsAudioManager : MonoBehaviour, ITacOpsAudio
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
            public float VoiceLowPassHz = 22000f;
#endif
            public float BaseVolume;
            public bool IsDirectShot;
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
        [SerializeField, Range(0f, 1f)] private float autoShellCasingVolume = 0.20f;

        [Header("Gunfeel & Tactile Feedback Dynamics")]
        [SerializeField, Range(0.85f, 1.0f)] private float playerShotPitchMin = 0.96f;
        [SerializeField, Range(1.0f, 1.15f)] private float playerShotPitchMax = 1.04f;
        [SerializeField, Range(0.85f, 1.0f)] private float playerShotVolumeMin = 0.95f;
        [SerializeField, Range(1.0f, 1.12f)] private float playerShotVolumeMax = 1.03f;
        [SerializeField, Range(0.35f, 0.95f)] private float fullAutoTailDuckFactor = 0.62f;
        [SerializeField, Range(0f, 0.06f)] private float bodyHitMinIntervalSeconds = 0.018f;
        [SerializeField, Range(0f, 1f)] private float headshotArmorLayerScale = 0.52f;

        [Header("V10 Tactile Impact, Multi-Kill, Low-Ammo & Sub-Thump")]
        [SerializeField, Range(0f, 0.08f)] private float burstHitPitchStep = 0.025f;
        [SerializeField, Range(0f, 0.35f)] private float burstHitPitchMaxBonus = 0.15f;
        [SerializeField, Range(0.1f, 1.2f)] private float burstHitResetWindowSeconds = 0.45f;
        [SerializeField, Range(0f, 0.08f)] private float armorBreakMinIntervalSeconds = 0.025f;
        [SerializeField, Range(0.05f, 0.5f)] private float lowAmmoThresholdRatio = 0.25f;
        [SerializeField, Range(0f, 0.12f)] private float lowAmmoMinIntervalSeconds = 0.035f;
        [SerializeField] private bool enablePlayerWeaponSubThump = true;
        [SerializeField, Range(0f, 1f)] private float weaponSubThumpMasterScale = 0.42f;

        // Both the initial impact and the ringing steel are in the same clip.
        // The pitch ladder keeps them in sync even during rapid eliminations.
        private enum MarkerMix { Default, Contact, Elimination, Shatter }
        private const float MarkerAttackSeconds = .016f;
        private int _contactFrame = -1, _contactPriority;
        private AudioSource _scheduledContact;
        private float _contactTime = -10f;
        private readonly AudioClip[] _actionClicks = new AudioClip[4];
        private readonly AudioSource[] _cycleVoices = new AudioSource[3];
        private int _cycleVariant, _cycleCursor;
        private static readonly float[] MultiKillPitchLadder = { 1f, 1.052f, 1.106f, 1.158f, 1.206f, 1.248f, 1.284f, 1.315f };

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
            Vector3.back,
            new Vector3(.7071068f, 0f, .7071068f),
            new Vector3(-.7071068f, 0f, .7071068f),
            new Vector3(.7071068f, 0f, -.7071068f),
            new Vector3(-.7071068f, 0f, -.7071068f)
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
        [SerializeField] private string ambienceVolumeParam = "AmbienceVol";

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
        private int _lastEliminationFrame = -1;
        private float _lastEliminationTime = -10f;
        private int _eliminationChain;
        private int _lifeKills;
        private float _lastBurstHitUnscaledTime = -10f;
        private int _autoBurstHitCount;
        private float _lastArmorBreakUnscaledTime = -10f;
        private float _lastLowAmmoTickUnscaledTime = -10f;
        private AudioSource _ambienceSource;
        private AudioSource _musicMenuSource;
        private AudioSource _musicTensionSource;
        private AudioSource _musicCombatSource;
        private AudioSource _musicStingerSource;
        private AudioSource _heartbeatSource;
#if !UNITY_WEBGL
        private AudioLowPassFilter _ambienceLowPass;
        private AudioLowPassFilter _musicMenuLowPass;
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
        private bool _mixerControlsAmbience;

        // Multi-layer music state machine & stinger ducking
        private MusicState _musicState = MusicState.Menu;
        private float _menuMusicWeight = 1f;
        private float _tensionMusicWeight;
        private float _combatMusicWeight;
        private float _stingerBaseVolume = 0.78f;
        private float _stingerDuckRemaining;
        private float _stingerDuckBlend;
        private float _lastStingerUnscaledTime = -10f;
        private MusicState _lastStingerState = MusicState.Silent;

        // Explosion stacking, respawn transition dedup & zero-gap listener limiter guard
        private float _lastExplosionUnscaledTime = -10f;
        private int _recentExplosionCount;
        private float _lastPlayerRespawnUnscaledTime = -10f;
        private float _nextLimiterAuditUnscaledTime = -10f;
        private AudioListener _cachedActiveListener;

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
            TacOpsAudioLimiter.EnsureAttachedToAllListeners();
            _nextCameraResolveUnscaledTime = -10f;
            _nextIndoorProbeUnscaledTime = -10f;
            _nextLimiterAuditUnscaledTime = -10f;
        }

        private void OnDisable()
        {
            StopPlayerAction();
            StopFootfalls();
            UnsubscribeEvents();
            _cachedListenerCamera = null;
            _cachedListenerTransform = null;
            _cachedActiveListener = null;
            _hasRoom = false;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            UnsubscribeEvents();
            TacOpsServices.Unregister<ITacOpsAudio>(this);
            foreach (AudioClip clip in _actionClicks)
                if (clip) Destroy(clip);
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
            PrepareFootfalls();
            BuildPlayerWeaponPool();
            BuildSpatialPool();
            BindLoopClipsAndStart();
            ApplySettings(_settings);
            TacOpsAudioLimiter.EnsureAttachedToAllListeners();
            _initialized = true;
        }

        private void ProbeOptionalMixer()
        {
            _mixerControlsMaster = false;
            _mixerControlsSfx = false;
            _mixerControlsMusic = false;
            _mixerControlsAmbience = false;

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

            if (!string.IsNullOrEmpty(ambienceVolumeParam) && optionalMixer.GetFloat(ambienceVolumeParam, out _))
            {
                _mixerControlsAmbience = true;
            }
        }

        private void BuildDedicatedSources()
        {
            _uiSource = Create2DSource("UI_2D", uiMixerGroup, priority: 32, ignoreListenerPause: true, out _);
            _feedbackSource = Create2DSource("Feedback_2D", feedbackMixerGroup, priority: 8, ignoreListenerPause: false, out _);
            _deathFeedbackSource = Create2DSource("DeathFeedback_2D", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);

            // Dedicated non-starved polyphonic 2D UI & combat feedback pools (priority 1-6)
            // so hit ticks, armor breaks, headshot dinks, single and successive kill confirms,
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

            // A 520 ms clip can overlap three more kills at 150 ms intervals.
            _feedbackMultiKillSources = new AudioSource[4];
            for (int i = 0; i < _feedbackMultiKillSources.Length; i++)
            {
                _feedbackMultiKillSources[i] = Create2DSource($"FeedbackMultiKill_2D_{i:00}", feedbackMixerGroup, priority: 1, ignoreListenerPause: false, out _);
            }

            _lowAmmoTickSources = new AudioSource[2];
            for (int i = 0; i < _lowAmmoTickSources.Length; i++)
            {
                _lowAmmoTickSources[i] = Create2DSource($"LowAmmoTick_2D_{i:00}", feedbackMixerGroup, priority: 6, ignoreListenerPause: false, out _);
            }

            for (int i = 0; i < _cycleVoices.Length; i++)
                _cycleVoices[i] = Create2DSource($"ActionCycle_{i}", sfxMixerGroup, priority: 8, ignoreListenerPause: false, out _);
            for (int i = 0; i < _actionClicks.Length; i++)
                _actionClicks[i] = CreateActionClick(i);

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

            _musicMenuSource = Create2DSource("MusicMenu_Loop", musicMixerGroup, priority: 116, ignoreListenerPause: true, out _musicMenuLowPass, attachLowPass: true);
            _musicMenuSource.loop = true;

            _musicTensionSource = Create2DSource("MusicTension_Loop", musicMixerGroup, priority: 120, ignoreListenerPause: true, out _musicTensionLowPass, attachLowPass: true);
            _musicTensionSource.loop = true;

            _musicCombatSource = Create2DSource("MusicCombat_Loop", musicMixerGroup, priority: 118, ignoreListenerPause: true, out _musicCombatLowPass, attachLowPass: true);
            _musicCombatSource.loop = true;
#else
            _ambienceSource = Create2DSource("Ambience_Loop", ambienceMixerGroup, priority: 128, ignoreListenerPause: true, out _, attachLowPass: false);
            _ambienceSource.loop = true;

            _musicMenuSource = Create2DSource("MusicMenu_Loop", musicMixerGroup, priority: 116, ignoreListenerPause: true, out _, attachLowPass: false);
            _musicMenuSource.loop = true;

            _musicTensionSource = Create2DSource("MusicTension_Loop", musicMixerGroup, priority: 120, ignoreListenerPause: true, out _, attachLowPass: false);
            _musicTensionSource.loop = true;

            _musicCombatSource = Create2DSource("MusicCombat_Loop", musicMixerGroup, priority: 118, ignoreListenerPause: true, out _, attachLowPass: false);
            _musicCombatSource.loop = true;
#endif

            _musicStingerSource = Create2DSource("MusicStinger_2D", musicMixerGroup, priority: 10, ignoreListenerPause: true, out _);
            _musicStingerSource.loop = false;

            _heartbeatSource = Create2DSource("Heartbeat_Loop", feedbackMixerGroup, priority: 24, ignoreListenerPause: false, out _);
            _heartbeatSource.loop = true;
        }

        // Each first-person track has the same name as its weapon animation.
        // One local source keeps a cancelled action from ringing through a swap.
        private readonly Dictionary<string, AudioClip> _actionTracks = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private AudioSource _actionSource;
        private float ActionGain => Mathf.Clamp01(.96f * PlayerEffectsGain);

        internal bool PlayPlayerAction(string key, float duration = 0f, float start = 0f)
        {
            StopPlayerAction();
            if (!_initialized || !_actionSource || string.IsNullOrEmpty(key) ||
                !_actionTracks.TryGetValue(key, out AudioClip clip) || !clip)
                return false;

            StopKitAction();
            _actionSource.clip = clip;
            _actionSource.volume = ActionGain;
            _actionSource.pitch = duration > .05f ? Mathf.Clamp(clip.length / duration, .5f, 2f) : 1f;
            if (start > 0f && clip.samples > 1)
                _actionSource.timeSamples = Mathf.Clamp(Mathf.RoundToInt(start * clip.samples), 0, clip.samples - 1);
            _actionSource.Play();
            if (_isPaused) _actionSource.Pause();
            return true;
        }

        internal void StopPlayerAction()
        {
            if (!_actionSource || !_actionSource.clip) return;
            _actionSource.Stop();
            _actionSource.clip = null;
        }

        // Two dry contacts, from the carrier and the return stroke. Pre-bake once
        // without consuming the random stream used by ballistics.
        private static AudioClip CreateActionClick(int variant)
        {
            const int sampleRate = 48000, frames = 3072;
            var pcm = new float[frames];
            var random = new System.Random(473 + variant);
            float previous = 0f;
            for (int i = 0; i < frames; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                float edge = noise - previous;
                previous = noise;
                float y = 0f;
                for (int hit = 0; hit < 2; hit++)
                {
                    float age = t - hit * (.016f + variant * .0011f);
                    if (age < 0f) continue;
                    float phase = age * 2f * Mathf.PI * (hit == 0 ? 830f : 1290f) * (.97f + variant * .02f);
                    float snap = (.34f * edge + .24f * noise) * Mathf.Exp(-age * 570f);
                    float ring = (.34f * Mathf.Sin(phase) + .21f * Mathf.Sin(phase * 3.21f)) * Mathf.Exp(-age * 205f);
                    y += (snap + ring) * Mathf.Min(age * 4200f, 1f) * (hit == 0 ? 1f : .66f);
                }
                pcm[i] = Mathf.Clamp(y, -1f, 1f) * Mathf.Min(1f, (frames - 1 - i) / 144f);
            }
            var clip = AudioClip.Create("Action contact " + variant, frames, 1, sampleRate, false);
            clip.SetData(pcm, 0);
            return clip;
        }

        internal void PlayActionCycle(WeaponId weapon, float interval, bool suppressed)
        {
            // Pump and bolt guns already have timed racking tracks.
            if (!_initialized || weapon == WeaponId.M870 || weapon == WeaponId.Chigurh ||
                weapon == WeaponId.Oryx || weapon == WeaponId.SR7) return;
            float pitch = weapon switch
            {
                WeaponId.MP7 => 1.20f, WeaponId.MG55 => .81f, WeaponId.KR76 => .90f,
                WeaponId.M1911 => 1.09f, WeaponId.HC50 => .84f, _ => 1f
            };
            float gain = (suppressed ? .50f : .395f) * (_lastEliminationFrame == Time.frameCount ? .48f : 1f);
            PlayClipOn2DPool(_cycleVoices, ref _cycleCursor, _actionClicks[_cycleVariant], AudioBusGroup.SFX,
                gain, pitch, Mathf.Clamp(interval * .34f, .020f, .044f));
            _cycleVariant = (_cycleVariant + 1) % _actionClicks.Length;
        }

        private AudioClip _oryxReport;
        private AudioClip[] _oryxQuiet, _chigurhQuiet;
        private int _quietIndex;
        public bool TryPlayOryx(Vector3 muzzle)
        {
            if (!_initialized || !_oryxReport) return false;
            // The original report contains the synchronized bolt and outdoor tail.
            return PlayPlayerWeaponClip(_oryxReport,muzzle,.87f,1.5f,150f,.22f,.14f,
                AudioBusGroup.SFX,.065f,4,pitchOverride: UnityEngine.Random.Range(.99f,1.01f));
        }

        private void BuildPlayerWeaponPool()
        {
            LoadFieldReports();
            LoadKitCues();
            _actionSource = Create2DSource("PlayerAction_2D", sfxMixerGroup, priority: 7, ignoreListenerPause: false, out _);
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>("FieldActions"))
                _actionTracks[clip.name] = clip;
            _oryxReport = Resources.Load<AudioClip>("FieldShots/S_SRM-12_ShotWithBolt");
            _oryxQuiet = new AudioClip[3]; _chigurhQuiet = new AudioClip[3];
            for (int i=0;i<3;i++)
            {
                _oryxQuiet[i]=Resources.Load<AudioClip>($"FieldShots/S_SRM-12_Fire_Suppressed_0{i+1}");
                _chigurhQuiet[i]=Resources.Load<AudioClip>($"FieldShots/S_Herrington_11-87_Suppressed_{i}");
            }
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

            if (_musicMenuSource != null && library.MenuMusicLoop != null && _musicMenuSource.clip != library.MenuMusicLoop)
            {
                _musicMenuSource.clip = library.MenuMusicLoop;
                _musicMenuSource.volume = 0f;
                if (_musicState == MusicState.Menu)
                {
                    _musicMenuSource.Play();
                }
            }

            // Start both gameplay music stems synchronized on the exact same DSP frame so crossfades stay 100% phase-locked
            bool startGameplayMusic = false;
            if (_musicTensionSource != null && library.TensionMusicLoop != null && _musicTensionSource.clip != library.TensionMusicLoop)
            {
                _musicTensionSource.clip = library.TensionMusicLoop;
                _musicTensionSource.volume = 0f;
                startGameplayMusic = true;
            }

            if (_musicCombatSource != null && library.CombatMusicLoop != null && _musicCombatSource.clip != library.CombatMusicLoop)
            {
                _musicCombatSource.clip = library.CombatMusicLoop;
                _musicCombatSource.volume = 0f;
                startGameplayMusic = true;
            }

            if (startGameplayMusic)
            {
                EnsureGameplayMusicStemsPhaseLocked();
            }

            if (_heartbeatSource != null && library.HeartbeatLoop != null && _heartbeatSource.clip != library.HeartbeatLoop)
            {
                _heartbeatSource.clip = library.HeartbeatLoop;
                _heartbeatSource.volume = 0f;
            }
        }

        private void EnsureGameplayMusicStemsPhaseLocked()
        {
            bool tensionReady = _musicTensionSource != null && _musicTensionSource.clip != null;
            bool combatReady = _musicCombatSource != null && _musicCombatSource.clip != null;
            if (!tensionReady && !combatReady)
            {
                return;
            }

            bool tensionPlaying = tensionReady && _musicTensionSource.isPlaying;
            bool combatPlaying = combatReady && _musicCombatSource.isPlaying;
            if (tensionPlaying == tensionReady && combatPlaying == combatReady)
            {
                return;
            }

            double dspStart = AudioSettings.dspTime + 0.05;
            if (tensionReady)
            {
                _musicTensionSource.Stop();
                _musicTensionSource.PlayScheduled(dspStart);
            }
            if (combatReady)
            {
                _musicCombatSource.Stop();
                _musicCombatSource.PlayScheduled(dspStart);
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
            TacOpsEvents.OnEnemyKilled += OnElimination;
            TacOpsEvents.OnPlayerDeathDetailed += ResetEliminationChain;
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
            TacOpsEvents.OnEnemyKilled -= OnElimination;
            TacOpsEvents.OnPlayerDeathDetailed -= ResetEliminationChain;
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
            if (next != GameState.Playing && next != GameState.Paused)
                StopPlayerAction();
            SetPaused(next == GameState.Paused);
            if (next == GameState.Playing && previous != GameState.Paused)
                ResetEliminationChain(default);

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
                    SetMusicState(MusicState.Menu);
                    break;
                case GameState.Playing:
                    if (previous != GameState.Paused)
                    {
                        SetCombatIntensity(Mathf.Max(_explicitCombatIntensity, 0.28f));
                        SetMusicState(MusicState.Tension);
                    }
                    break;
                case GameState.Victory:
                    _autoCombatHeat = 0f;
                    _autoBurstHitCount = 0;
                    StopSlideWhooshV10(0.08f);
                    SetCombatIntensity(0.05f);
                    SetLowHealthFactor(0f);
                    SetPlayerDeadMuffle(false);
                    SetMusicState(MusicState.Victory);
                    break;
                case GameState.Defeat:
                    _autoCombatHeat = 0f;
                    _autoBurstHitCount = 0;
                    StopSlideWhooshV10(0.08f);
                    SetCombatIntensity(0.05f);
                    SetLowHealthFactor(0f);
                    SetPlayerDeadMuffle(false);
                    SetMusicState(MusicState.Defeat);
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
            if (isExplosion)
            {
                float explosionStackScale = EvaluateExplosionStackingScale();
                if (explosionStackScale <= 0.001f)
                {
                    return;
                }
                volumeScale *= explosionStackScale * 0.78f;
            }

            if (enableSpatialAcoustics && (isEnemyShot || isFootstep || isExplosion) && entry.SpatialBlend > 0.001f)
            {
                bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain, out float occlusion, isEnemyShot);
                if (isFootstep && distToListener <= remoteFootstepMinDistance)
                {
                    isOccluded = false;
                    occGain = 1f;
                }

                float occCutoff = 22000f;
#if !UNITY_WEBGL
                occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener, occlusion) : normalLowPassHz;
#endif
                float effectivePitch = pitchScale;

                // Vertical (above/below floor) acoustic signature for remote footsteps so players can tell 2F vs 1F!
                if (isFootstep && distToListener > remoteFootstepMinDistance && TryGetListenerPosition(out Vector3 listenerPos))
                {
                    float deltaY = worldPosition.y - listenerPos.y;
                    if (deltaY > 2.0f)
                    {
                        // Overhead footsteps on 2F slab/catwalk: deep ceiling thump + muffled highs
                        occCutoff = Mathf.Min(occCutoff, 920f);
                        effectivePitch *= 0.87f;
                        occGain *= 0.90f;
                    }
                    else if (deltaY < -2.0f)
                    {
                        // Lower-floor footsteps below catwalk: slightly hollower muted tone
                        occCutoff = Mathf.Min(occCutoff, 1480f);
                        effectivePitch *= 1.04f;
                        occGain *= 0.84f;
                    }
                }

                PlayEntryWithOcclusion(entry, worldPosition, volumeScale, effectivePitch, occGain, occCutoff);

                if (isEnemyShot)
                {
                    string distCode = id == SoundEventId.ShotEnemyLMG
                        ? "MG55"
                        : (id == SoundEventId.ShotEnemyRifle ? "VX4" : "PDW7");
                    TryPlayDistantGunfireTail(distCode, worldPosition, distToListener, isOccluded, volumeScale);
                    PlayRemoteRoomReturn(worldPosition, distToListener, isOccluded, volumeScale);
                }
            }
            else
            {
                float foleyCutoff = ResolveMechanicalFoleyCutoffHz(id);
                float foleyPitch = pitchScale * ResolveMechanicalFoleyPitchScale(id);
                float foleyVol = volumeScale * ResolveMechanicalFoleyVolumeScale(id);
                if (foleyCutoff < 20000f)
                {
                    PlayEntryWithOcclusion(entry, worldPosition, foleyVol, foleyPitch, 1f, foleyCutoff);
                }
                else
                {
                    PlayEntry(entry, worldPosition, foleyVol, foleyPitch);
                }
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

            if (id == SoundEventId.KillConfirm)
            {
                PlayElimination(false, 0, volumeScale);
                return;
            }

            // Route musical match-end stingers through the unified stinger bus & dedup guard
            if (id == SoundEventId.VictorySting || id == SoundEventId.DefeatSting || id == SoundEventId.DrawSting)
            {
                MusicState mappedState = id == SoundEventId.VictorySting
                    ? MusicState.Victory
                    : (id == SoundEventId.DefeatSting ? MusicState.Defeat : MusicState.Silent);
                AudioClip dedicatedStinger = ResolveStingerClip(mappedState);
                if (dedicatedStinger != null)
                {
                    PlayMusicStinger(mappedState, volumeScale);
                    return;
                }
            }

            if (!library.TryGetEvent(id, out SoundEventEntry entry))
            {
                return;
            }

            // Prevent respawn double-stacking (PlayerRespawn + UiDeploy) and hot transition swells
            // from overdriving OEM SFX/MFX APOs on match start / respawn transitions.
            float effectiveUiVolume = entry.Volume * volumeScale;
            if (id == SoundEventId.UiDeploy)
            {
                if (Time.unscaledTime - _lastPlayerRespawnUnscaledTime < 0.30f)
                {
                    effectiveUiVolume *= 0.48f;
                }
                effectiveUiVolume = Mathf.Min(effectiveUiVolume, 0.56f);
            }
            else if (id == SoundEventId.WaveStart || id == SoundEventId.WaveClear)
            {
                effectiveUiVolume = Mathf.Min(effectiveUiVolume, 0.58f);
            }

            AudioClip clip = entry.PickClip(out float pitch);
            if (clip == null)
            {
                return;
            }

            // Keep ordinary contacts on the hit pool, independent of elimination feedback.
            if (id == SoundEventId.HitmarkerBody || id == SoundEventId.HitmarkerHeadshot)
            {
                PlayClipOn2DPool(_feedbackHitSources, ref _feedbackHitCursor, clip, entry.Bus, effectiveUiVolume, pitch, 0f);
            }
            else if (id == SoundEventId.HostagePenalty || id == SoundEventId.SplitCheckpoint)
            {
                PlayClipOn2DPool(_feedbackDefensiveSources, ref _feedbackDefensiveCursor, clip, AudioBusGroup.Feedback, effectiveUiVolume, pitch, 0f);
            }
            else if (entry.Bus == AudioBusGroup.UI && _uiOneShotSources != null && _uiOneShotSources.Length > 0)
            {
                PlayClipOn2DPool(_uiOneShotSources, ref _uiOneShotCursor, clip, entry.Bus, effectiveUiVolume, pitch, 0f);
            }
            else
            {
                AudioSource target = entry.Bus == AudioBusGroup.Feedback ? _feedbackSource : _uiSource;
                if (target == null)
                {
                    return;
                }

                float finalVol = Mathf.Clamp01(effectiveUiVolume * GetSoftwareBusGain(entry.Bus));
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

            if (_reports.TryGetValue(weapon, out var reports))
            {
                if (isPlayer && TryPlayFieldShot(weapon, worldPosition, WeaponAttachmentConfig.DefaultFor(weapon).IsSuppressed)) return;
                if (!isPlayer && library.TryGetWeaponBank(reports.Code, out var entry) && entry.HasFireClips)
                {
                    PlayWeaponFireByCode(reports.Code, worldPosition, false, 1f, weapon);
                    return;
                }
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

        /// <summary>
        /// Plays an authentic tactical suppressed gunshot with caliber-tuned pneumatic baffle thwp,
        /// tight low-pass damping, reduced spatial audible radius, and crisp mechanical bolt snap.
        /// Works cleanly across all 8 arsenal weapons (VX4, PDW7, B12, P45, KR76, MG55, SR7, HC50).
        /// </summary>
        public void PlayWeaponShotSuppressed(WeaponId weapon, Vector3 worldPosition, bool isPlayer)
        {
            if (!_initialized || library == null || weapon == WeaponId.None)
            {
                return;
            }

            string normalized = TacOpsAudioLibrarySO.NormalizeWeaponCode(GetCachedWeaponIdName(weapon));
            GetSuppressedCaliberProfile(
                normalized,
                out float pitchMin,
                out float pitchMax,
                out float caliberVol,
                out float cutoffHz,
                out float subThumpScale,
                out float maxDist,
                out float shellDelay,
                out bool emitShell);

            AudioClip supClip = null;
            float basePitch = 1f;
            float entryVolume = 0.78f;

            if (isPlayer && TryPlayFieldShot(weapon, worldPosition, true)) return;
            var dedicated = weapon == WeaponId.Oryx ? _oryxQuiet : weapon == WeaponId.Chigurh ? _chigurhQuiet : null;
            if (!isPlayer && _reports.TryGetValue(weapon, out var remote))
                supClip = remote.Draw(true, _reportRandom, true);
            else if (dedicated != null) supClip = dedicated[_quietIndex++ % dedicated.Length];
            if (supClip)
            {
                entryVolume = .64f;
                caliberVol = 1f;
                cutoffHz = 15500f; // These recordings already contain the suppressor filtering.
                pitchMin = .98f; pitchMax = 1.02f;
            }
            else if (library.SuppressedShot != null && library.SuppressedShot.HasClips)
            {
                supClip = library.SuppressedShot.PickClip(out basePitch);
                entryVolume = library.SuppressedShot.Volume;
            }
            else if (library.TryGetEvent(SoundEventId.ShotSuppressed, out SoundEventEntry supEntry) && supEntry.HasClips)
            {
                supClip = supEntry.PickClip(out basePitch);
                entryVolume = supEntry.Volume;
            }
            else if (library.TryGetWeaponBank(normalized, out WeaponAudioBankEntry fallbackBank) && fallbackBank.HasFireClips)
            {
                // Graceful fallback if suppressed clips are unbound: heavily low-passed, damped dry shot
                supClip = fallbackBank.PickFireClip(out basePitch);
                entryVolume = 0.50f;
                cutoffHz = Mathf.Min(cutoffHz, 1550f);
            }

            if (supClip == null)
            {
                PlayWeaponShot(weapon, worldPosition, isPlayer);
                return;
            }

            float finalPitch = Mathf.Clamp(basePitch * UnityEngine.Random.Range(pitchMin, pitchMax), 0.55f, 1.65f);

            if (isPlayer)
            {
                PlayPlayerWeaponClip(
                    supClip,
                    worldPosition,
                    entryVolume * caliberVol,
                    minDistance: 1.5f,
                    maxDistance: maxDist,
                    duckStrength: 0.16f,
                    duckDuration: 0.12f,
                    bus: AudioBusGroup.SFX,
                    spatialBlendOverride: 0.10f,
                    priorityOverride: 6,
                    pitchOverride: finalPitch,
                    voiceLowPassCutoffHz: cutoffHz);

                // Only the unsuppressed Oryx recording already contains its bolt cycle.
                if (weapon == WeaponId.Oryx)
                    PlayPlayerAction("A_W_SRM-12_Bolt");

                // Tight muted subsonic chest thump (gentle so suppressed fire stays sleek, not booming)
                if (subThumpScale > 0.01f)
                {
                    PlayPlayerWeaponSubThump(normalized, subThumpScale * 0.55f);
                }

                // Subtle dry indoor wall reflection only (no booming outdoor canyon fire tail!)
                if (_indoorFactor > 0.25f)
                {
                    PlayPlayerIndoorTailSlap(worldPosition, normalized, 0.26f);
                }

                _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.09f);

                if (enableAutomaticPlayerShellCasingEcho && emitShell)
                {
                    float delay = Mathf.Max(0.14f, shellDelay + UnityEngine.Random.Range(-0.03f, 0.04f));
                    Vector3 casingPos = worldPosition + Vector3.down * 1.15f + UnityEngine.Random.insideUnitSphere * 0.22f;
                    ScheduleShellCasing(casingPos, delay, autoShellCasingVolume * 0.85f);
                }
            }
            else
            {
                bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain, out float occlusion, true);
                float occCutoff = cutoffHz;
#if !UNITY_WEBGL
                if (isOccluded)
                {
                    occCutoff = Mathf.Min(cutoffHz, ComputeOcclusionCutoffHz(distToListener, occlusion));
                }
#endif
                float enemyVol = entryVolume * caliberVol * 0.78f;
                PlayClipOnSpatialPoolOccluded(
                    supClip,
                    AudioBusGroup.SFX,
                    worldPosition,
                    enemyVol,
                    finalPitch,
                    spatialBlend: 1f,
                    minDist: 1.8f,
                    maxDist: maxDist,
                    priority: 36,
                    occlusionGain: occGain,
                    occlusionLowPassHz: occCutoff);

                _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + 0.05f);
            }
        }

        /// <summary>
        /// Smoothly transitions the multi-layer tactical music soundtrack between Menu, Tension,
        /// Combat, Victory, Defeat, and Silent states.
        /// </summary>
        public void SetMusicState(MusicState state)
        {
            MusicState previous = _musicState;
            _musicState = state;

            if (!_initialized || library == null)
            {
                return;
            }

            if (state == MusicState.Menu)
            {
                if (_musicMenuSource != null && library.MenuMusicLoop != null)
                {
                    if (_musicMenuSource.clip != library.MenuMusicLoop)
                    {
                        _musicMenuSource.clip = library.MenuMusicLoop;
                    }
                    if (!_musicMenuSource.isPlaying)
                    {
                        _musicMenuSource.volume = 0f;
                        _musicMenuSource.Play();
                    }
                }
            }
            else if (state == MusicState.Tension || state == MusicState.Combat)
            {
                EnsureGameplayMusicStemsPhaseLocked();
                if (state == MusicState.Combat)
                {
                    _explicitCombatIntensity = Mathf.Max(_explicitCombatIntensity, 0.78f);
                }
                else if (previous == MusicState.Combat)
                {
                    _explicitCombatIntensity = Mathf.Min(_explicitCombatIntensity, 0.28f);
                }
            }
        }

        /// <summary>
        /// Plays a dedicated mastered musical stinger (Victory, Defeat, or Draw via Silent/Menu/Tension)
        /// while smoothly dipping looping music beds underneath so the cadence reads cleanly.
        /// </summary>
        public void PlayMusicStinger(MusicState stingerState, float volumeScale = 1f)
        {
            if (!_initialized || library == null || volumeScale <= 0.0001f)
            {
                return;
            }

            MusicState normalizedState = stingerState == MusicState.Victory
                ? MusicState.Victory
                : (stingerState == MusicState.Defeat ? MusicState.Defeat : MusicState.Silent);

            float now = Time.unscaledTime;
            if (normalizedState == _lastStingerState && (now - _lastStingerUnscaledTime) < 0.45f)
            {
                return;
            }

            AudioClip clip = ResolveStingerClip(normalizedState);
            if (clip == null || _musicStingerSource == null)
            {
                return;
            }

            _lastStingerState = normalizedState;
            _lastStingerUnscaledTime = now;
            _stingerBaseVolume = Mathf.Clamp01(Mathf.Min(library.MusicStingerBaseVolume, 0.66f) * Mathf.Clamp(volumeScale, 0f, 1.0f));
            _stingerDuckRemaining = Mathf.Clamp(clip.length * 0.92f, 1.2f, 5.5f);

            float musBus = GetSoftwareBusGain(AudioBusGroup.Music);
            _musicStingerSource.Stop();
            _musicStingerSource.outputAudioMixerGroup = ResolveMixerGroup(AudioBusGroup.Music);
            _musicStingerSource.clip = clip;
            _musicStingerSource.pitch = 1f;
            _musicStingerSource.volume = Mathf.Clamp01(_stingerBaseVolume * musBus);
            _musicStingerSource.Play();
        }

        private AudioClip ResolveStingerClip(MusicState state)
        {
            if (library == null)
            {
                return null;
            }

            if (state == MusicState.Victory)
            {
                if (library.VictoryStingerClip != null) return library.VictoryStingerClip;
                if (library.TryGetEvent(SoundEventId.VictorySting, out SoundEventEntry e) && e.HasClips) return e.PickClip(out _);
                return null;
            }

            if (state == MusicState.Defeat)
            {
                if (library.DefeatStingerClip != null) return library.DefeatStingerClip;
                if (library.TryGetEvent(SoundEventId.DefeatSting, out SoundEventEntry e) && e.HasClips) return e.PickClip(out _);
                return null;
            }

            if (library.DrawStingerClip != null) return library.DrawStingerClip;
            if (library.TryGetEvent(SoundEventId.DrawSting, out SoundEventEntry drawEntry) && drawEntry.HasClips) return drawEntry.PickClip(out _);
            return null;
        }

        private static void GetSuppressedCaliberProfile(
            string normalizedCode,
            out float pitchMin,
            out float pitchMax,
            out float volScale,
            out float cutoffHz,
            out float subThumpScale,
            out float maxDist,
            out float shellDelay,
            out bool emitShell)
        {
            if (string.Equals(normalizedCode, "PDW7", StringComparison.Ordinal))
            {
                pitchMin = 1.08f; pitchMax = 1.15f; volScale = 0.72f; cutoffHz = 3400f;
                subThumpScale = 0.24f; maxDist = 28f; shellDelay = 0.28f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "P45", StringComparison.Ordinal))
            {
                pitchMin = 1.02f; pitchMax = 1.09f; volScale = 0.74f; cutoffHz = 3200f;
                subThumpScale = 0.28f; maxDist = 30f; shellDelay = 0.35f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "VX4", StringComparison.Ordinal))
            {
                pitchMin = 0.96f; pitchMax = 1.03f; volScale = 0.78f; cutoffHz = 3000f;
                subThumpScale = 0.34f; maxDist = 36f; shellDelay = 0.31f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "KR76", StringComparison.Ordinal))
            {
                pitchMin = 0.90f; pitchMax = 0.96f; volScale = 0.82f; cutoffHz = 2800f;
                subThumpScale = 0.40f; maxDist = 40f; shellDelay = 0.33f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "MG55", StringComparison.Ordinal))
            {
                pitchMin = 0.87f; pitchMax = 0.94f; volScale = 0.80f; cutoffHz = 2700f;
                subThumpScale = 0.38f; maxDist = 42f; shellDelay = 0.27f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "HC50", StringComparison.Ordinal))
            {
                pitchMin = 0.83f; pitchMax = 0.89f; volScale = 0.84f; cutoffHz = 2600f;
                subThumpScale = 0.46f; maxDist = 44f; shellDelay = 0.39f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "SR7", StringComparison.Ordinal))
            {
                pitchMin = 0.78f; pitchMax = 0.84f; volScale = 0.86f; cutoffHz = 2450f;
                subThumpScale = 0.50f; maxDist = 48f; shellDelay = 0.44f; emitShell = true;
                return;
            }
            if (string.Equals(normalizedCode, "B12", StringComparison.Ordinal))
            {
                pitchMin = 0.74f; pitchMax = 0.80f; volScale = 0.88f; cutoffHz = 2200f;
                subThumpScale = 0.54f; maxDist = 44f; shellDelay = 0.38f; emitShell = false;
                return;
            }

            pitchMin = 0.96f; pitchMax = 1.03f; volScale = 0.78f; cutoffHz = 3000f;
            subThumpScale = 0.32f; maxDist = 36f; shellDelay = 0.32f; emitShell = true;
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
        public void PlayWeaponFireByCode(string weaponCode, Vector3 worldPosition, bool isPlayer = true,
            float volumeScale = 1f, WeaponId receiver = WeaponId.None, bool? suppressed = null)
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
                // Keep the bank's distance, room and wall parameters, while
                // selecting the actual model even for shared B12/SR7 profiles.
                if (receiver == WeaponId.None)
                    receiver = normalized switch
                    {
                        "P45" => WeaponId.M1911, "HC50" => WeaponId.HC50, "PDW7" => WeaponId.MP7,
                        "B12" => WeaponId.M870, "VX4" => WeaponId.M4A1, "KR76" => WeaponId.KR76,
                        "MG55" => WeaponId.MG55, "SR7" => WeaponId.SR7, _ => WeaponId.None
                    };
                AudioClip fireClip;
                float clipPitch;
                if (!isPlayer && _reports.TryGetValue(receiver, out var reports))
                {
                    if (suppressed ?? WeaponAttachmentConfig.DefaultFor(receiver).IsSuppressed)
                    {
                        PlayWeaponShotSuppressed(receiver, worldPosition, false);
                        return;
                    }
                    fireClip = reports.Draw(false, _reportRandom, true);
                    clipPitch = .98f + .04f * (float)_reportRandom.NextDouble();
                }
                else fireClip = bank.PickFireClip(out clipPitch);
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
                    bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain, out float occlusion, true);
                    float occCutoff = 22000f;
#if !UNITY_WEBGL
                    occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener, occlusion) : normalLowPassHz;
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
                    PlayRemoteRoomReturn(worldPosition, distToListener, isOccluded, clampedScale);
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
                bool isOccluded = EvaluateWallOcclusion(worldPosition, out float distToListener, out float occGain, out float occlusion, true);
                float occCutoff = 22000f;
#if !UNITY_WEBGL
                occCutoff = isOccluded ? ComputeOcclusionCutoffHz(distToListener, occlusion) : normalLowPassHz;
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
                    float vol = Mathf.Min(bank.ReloadVolume, 0.84f) * clampedScale * (isPlayer ? 0.92f : 0.52f);
                    float warmPitch = Mathf.Clamp(pitch * (phaseKind == 2 ? 0.96f : 0.98f), 0.5f, 2.0f);
                    float foleyCutoff = phaseKind == 2 ? 6200f : 6800f;
                    PlayClipOnSpatialPoolOccluded(
                        clip,
                        AudioBusGroup.SFX,
                        worldPosition,
                        vol,
                        warmPitch,
                        spatialBlend: isPlayer ? 0.14f : 0.95f,
                        minDist: isPlayer ? 1.2f : 2.0f,
                        maxDist: isPlayer ? 18f : 28f,
                        priority: isPlayer ? 22 : 76,
                        occlusionGain: 1f,
                        occlusionLowPassHz: foleyCutoff);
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
            if (paused == _isPaused) return;
            _isPaused = paused;
            SetKitPaused(_kitHands, paused);
            SetKitPaused(_kitSwitch, paused);
            if (paused) StopFootfalls();
            if (_actionSource && _actionSource.clip)
            {
                if (paused) _actionSource.Pause();
                else _actionSource.UnPause();
            }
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
            if (isDead) StopPlayerAction();
            if (!isDead)
            {
                // Release _playerDeadBlend smoothly over ~285 ms in UpdateContinuousLoopsAndVoices
                // instead of snapping +8.5 dB instantaneously on the exact frame PlayerRespawn + UiDeploy fire.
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
            _settings.AmbienceVolume = Mathf.Clamp01(settings.AmbienceVolume);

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
                if (_mixerControlsAmbience)
                {
                    optionalMixer.SetFloat(ambienceVolumeParam, LinearToMixerDb(_settings.AmbienceVolume));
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

            bool powder = surface == SurfaceType.Snow;
            bool wet = surface == SurfaceType.WetRoad;
            bool plaster = surface == SurfaceType.Drywall;
            if (powder) surface = SurfaceType.Dirt;
            if (wet) surface = SurfaceType.Concrete;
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
                entry.Volume * volumeScale * (powder ? .67f : wet ? .82f : plaster ? .80f : 1f),
                pitch * (powder ? .83f : wet ? 1.08f : plaster ? 1.21f : 1f),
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

            // Warm de-harshing on brass shell casings (eliminates shrill >6kHz metallic zing)
            PlayEntryWithOcclusion(library.ShellCasing, worldPosition, volumeScale * 0.85f, 0.92f, 1f, 5200f);
        }

        public void PlaySlideRelease(Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!_initialized || library == null || library.ReloadSlideRelease == null || volumeScale <= 0.0001f)
            {
                return;
            }

            PlayEntryWithOcclusion(library.ReloadSlideRelease, worldPosition, volumeScale * 0.92f, 0.95f, 1f, 6000f);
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

        private void ResetEliminationChain(PlayerDeathEvent _)
        {
            _eliminationChain = _lifeKills = 0;
            _lastEliminationTime = -10f;
        }

        private void OnElimination(KillFeedEntry entry)
        {
            if (entry.ScoreAwarded <= 0) return; // Exclude other combatants' eliminations.
            float now = Time.unscaledTime;
            _eliminationChain = now - _lastEliminationTime <= 5f ? _eliminationChain + 1 : 1;
            _lastEliminationTime = now;
            // Closely spaced kills hit the next step immediately. A slower streak retains some lift.
            _lifeKills++;
            int step = Mathf.Max(_eliminationChain, 1 + Mathf.Min(5, _lifeKills / 2));
            // Hitscan damage resolves just before the weapon plays in the same frame.
            // Separate their attack peaks while leaving melee and grenade confirms immediate.
            PlayElimination(entry.IsHeadshot, step, 1f,
                entry.IsMelee || entry.IsExplosive ? 0f : MarkerAttackSeconds);
        }

        // The death event, weapon hit and grenade summary may all arrive in one frame.
        // Count each victim above, but play only one complete transient for the impact.
        private void PlayElimination(bool precision, int chain, float gain, float delay = 0f)
        {
            if (!_initialized || library == null || _lastEliminationFrame == Time.frameCount) return;
            _lastEliminationFrame = Time.frameCount;
            _autoBurstHitCount = 0;
            if (_contactFrame == Time.frameCount && _scheduledContact) _scheduledContact.Stop();
            CancelContactTail();
            var entry = precision && library.KillHeadshotV10 != null && library.KillHeadshotV10.HasClips
                ? library.KillHeadshotV10 : library.KillConfirmV10;
            if (entry == null || !entry.HasClips)
                PlayEventOn2DPool(SoundEventId.KillConfirm, _feedbackKillSources, ref _feedbackKillCursor, gain, delay);
            else if (chain >= 2)
                PlayEntryOn2DPool(entry, _feedbackMultiKillSources, ref _feedbackMultiKillCursor,
                    gain, delay, GetMultiKillPitch(chain));
            else
                PlayEntryOn2DPool(entry, _feedbackKillSources, ref _feedbackKillCursor, gain, delay);
            TriggerDuck(precision ? .28f : .22f, .14f);
        }

        /// <summary>Play nonfatal contacts, or confirm a standalone kill without a death event.</summary>
        public void PlayHitFeedbackV10(bool isHeadshot, bool isArmor, bool isKill, int burstHitIndex = 0, int multiKillCount = 0)
        {
            if (!_initialized || library == null)
            {
                return;
            }

            if (isKill)
            {
                PlayElimination(isHeadshot, multiKillCount, 1f);
                return;
            }
            if (_lastEliminationFrame == Time.frameCount) return;

            float now = Time.unscaledTime;

            if (!isHeadshot && !isArmor)
            {
                if (now - _lastBodyHitUnscaledTime < bodyHitMinIntervalSeconds)
                {
                    return;
                }

                _lastBodyHitUnscaledTime = now;
            }

            // A shotgun or a network snapshot can report many pellets together.
            // Let a more informative hit replace the pending click before its DSP start.
            int priority = isHeadshot ? 3 : isArmor ? 2 : 1;
            bool replacing = _contactFrame == Time.frameCount;
            if (replacing && priority <= _contactPriority) return;
            if (replacing && _scheduledContact) _scheduledContact.Stop();
            if (replacing) CancelContactTail();
            _scheduledContact = null;
            _contactPriority = priority;
            _contactFrame = Time.frameCount;
            _contactTime = now;
            PlayContactTail(priority);
            if (replacing) burstHitIndex = _autoBurstHitCount;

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

            float burstPitchBonus = Mathf.Min(Mathf.Max(0, effectiveBurstIndex) * burstHitPitchStep, burstHitPitchMaxBonus);

            // 1. Primary hit / armor / headshot layer (prefer V10 banks, seamless fallback to legacy)
            if (isHeadshot)
            {
                float headPitchScale = 1f + burstPitchBonus * 0.60f;
                const float headVolScale = 1f;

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
                const float armorVolScale = 1f;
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
                const float bodyVolScale = 1f;
                if (library.HitBodyV10 != null && library.HitBodyV10.HasClips)
                {
                    PlayEntryOn2DPool(library.HitBodyV10, _feedbackHitSources, ref _feedbackHitCursor, bodyVolScale, 0f, bodyPitchScale);
                }
                else
                {
                    PlayEventOn2DPool(SoundEventId.HitmarkerBody, _feedbackHitSources, ref _feedbackHitCursor, bodyVolScale, 0f, bodyPitchScale);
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
            CancelContactTail();

            // When the fatal hit also shatters a plate, put its crack behind the leading kill click.
            bool fatal = _lastEliminationFrame == Time.frameCount;
            float pitchScale = isHelmet ? 1.10f : 1.0f;
            if (library.ArmorBreakV10 != null && library.ArmorBreakV10.HasClips)
            {
                PlayEntryOn2DPool(library.ArmorBreakV10, _feedbackArmorBreakSources, ref _feedbackArmorBreakCursor,
                    fatal ? .51f : 1.06f, fatal ? .073f : .014f, pitchScale);
                if (fatal) return;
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

        // A bot's scrape has a world position and must never steal or stop the player's slide.
        internal void PlayBotSlide(Vector3 position, float duration)
        {
            if (!_initialized || !library) return;
            SoundEventEntry entry = library.SlideBoostV10;
            if ((entry == null || !entry.HasClips) && !library.TryGetEvent(SoundEventId.Slide, out entry)) return;
            if (entry == null || !entry.HasClips) return;
            bool blocked = EvaluateWallOcclusion(position, out float distance, out float gain, out _);
            if (distance > 22f) return;
            AudioClip clip = entry.PickClip(out float pitch);
            if (!clip) return;
            pitch *= Mathf.Clamp(clip.length / (duration + .08f), .94f, 1.21f);
            float cutoff = 22000f;
#if !UNITY_WEBGL
            cutoff = blocked ? ComputeOcclusionCutoffHz(distance) : normalLowPassHz;
#endif
            PlayClipOnSpatialPoolOccluded(clip, AudioBusGroup.SFX, position, entry.Volume * .74f,
                pitch, 1f, 3.4f, 23f, 76, gain, cutoff);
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
        /// A bounded rise keeps the impact weight on long chains.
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
            float rapidTrim = Mathf.Lerp(.44f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.055f, .195f, sinceLast)));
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

            if (slotIndex == 9)
            {
                float stackScale = EvaluateExplosionStackingScale();
                if (stackScale <= 0.001f)
                {
                    return;
                }
                volumeScale *= stackScale;
            }
            else if (slotIndex == 14)
            {
                _lastPlayerRespawnUnscaledTime = now;
            }

            _breachLastTriggerTime[slotIndex] = now;
            float scaledVolume = baseVolume * Mathf.Clamp(volumeScale, 0f, 1.05f);

            if (route2DDramatic)
            {
                float loPitch = Mathf.Min(pitchMin, pitchMax);
                float hiPitch = Mathf.Max(pitchMin, pitchMax);
                float pitch = Mathf.Approximately(loPitch, hiPitch) ? loPitch : UnityEngine.Random.Range(loPitch, hiPitch);

                AudioSource target = _deathFeedbackSource != null ? _deathFeedbackSource : _feedbackSource;
                if (target != null)
                {
                    _deathFeedbackBaseVolume = Mathf.Clamp(scaledVolume, 0f, 0.72f);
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
                    bool isOccluded = EvaluateWallOcclusion(worldPos, out float distToListener, out float occGain, out _);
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
                baseVolume = 0.78f;
                pitchMin = 0.97f;
                pitchMax = 1.03f;
                spatialBlend = 0.10f;
                minDistance = 2.5f;
                maxDistance = 95f;
                priority = 2;
                duckStrength = 0.72f;
                duckDuration = 0.30f;
                combatHeatDelta = 0.22f;
                return true;
            }

            if (string.Equals(sfxKey, "PumpRack", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 1;
                clips = breachPumpRackClips;
                baseVolume = 0.80f;
                pitchMin = 0.96f;
                pitchMax = 1.02f;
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
                baseVolume = 0.76f;
                pitchMin = 0.95f;
                pitchMax = 1.03f;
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
                baseVolume = 0.84f;
                pitchMin = 0.91f;
                pitchMax = 1.09f;
                spatialBlend = 0.95f;
                minDistance = 2.5f;
                maxDistance = 54f;
                priority = 36;
                duckStrength = 0.18f;
                duckDuration = 0.14f;
                minIntervalSeconds = 0.035f;
                return true;
            }

            if (string.Equals(sfxKey, "DrywallBreak", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 4;
                clips = breachDrywallBreakClips;
                baseVolume = 0.82f;
                pitchMin = 0.90f;
                pitchMax = 1.10f;
                spatialBlend = 0.95f;
                minDistance = 2.5f;
                maxDistance = 50f;
                priority = 38;
                duckStrength = 0.18f;
                duckDuration = 0.14f;
                minIntervalSeconds = 0.035f;
                return true;
            }

            if (string.Equals(sfxKey, "GlassShatter", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 5;
                clips = breachGlassShatterClips;
                baseVolume = 0.80f;
                pitchMin = 0.92f;
                pitchMax = 1.05f;
                spatialBlend = 0.94f;
                minDistance = 2.5f;
                maxDistance = 55f;
                priority = 30;
                duckStrength = 0.22f;
                duckDuration = 0.16f;
                minIntervalSeconds = 0.035f;
                return true;
            }

            if (string.Equals(sfxKey, "DoorKick", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 6;
                clips = breachDoorKickClips;
                baseVolume = 0.74f;
                pitchMin = 0.95f;
                pitchMax = 1.05f;
                spatialBlend = 0.55f;
                minDistance = 2.5f;
                maxDistance = 58f;
                priority = 12;
                duckStrength = 0.50f;
                duckDuration = 0.24f;
                combatHeatDelta = 0.16f;
                return true;
            }

            if (string.Equals(sfxKey, "PropaneHiss", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 7;
                clips = breachPropaneHissClips;
                baseVolume = 0.80f;
                pitchMin = 0.94f;
                pitchMax = 1.02f;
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
                baseVolume = 0.78f;
                pitchMin = 0.94f;
                pitchMax = 1.02f;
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
                baseVolume = 0.68f;
                pitchMin = 0.94f;
                pitchMax = 1.04f;
                spatialBlend = 0.72f;
                minDistance = 6.0f;
                maxDistance = 115f;
                priority = 2;
                duckStrength = 0.88f;
                duckDuration = 0.45f;
                minIntervalSeconds = 0.060f;
                combatHeatDelta = 0.35f;
                triggerShellshock = true;
                return true;
            }

            if (string.Equals(sfxKey, "PlayerKick", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 10;
                clips = breachPlayerKickClips;
                baseVolume = 0.82f;
                pitchMin = 0.95f;
                pitchMax = 1.05f;
                spatialBlend = 0.18f;
                minDistance = 1.5f;
                maxDistance = 24f;
                priority = 16;
                duckStrength = 0.22f;
                duckDuration = 0.14f;
                return true;
            }

            if (string.Equals(sfxKey, "PropGrab", StringComparison.OrdinalIgnoreCase))
            {
                slotIndex = 11;
                clips = breachPropGrabClips;
                baseVolume = 0.76f;
                pitchMin = 0.94f;
                pitchMax = 1.04f;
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
                baseVolume = 0.80f;
                pitchMin = 0.94f;
                pitchMax = 1.04f;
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
                baseVolume = 0.60f;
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
                baseVolume = 0.50f;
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

            float now = Time.unscaledTime;
            if (now >= _nextLimiterAuditUnscaledTime)
            {
                _nextLimiterAuditUnscaledTime = now + 1.0f;
                Camera activeCam = Camera.main;
                if (activeCam != _cachedListenerCamera)
                {
                    _cachedListenerCamera = activeCam;
                    _cachedListenerTransform = activeCam != null ? activeCam.transform : null;
                    TacOpsAudioLimiter.EnsureAttachedToAllListeners();
                }
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            UpdateIndoorAcousticProbe(dt);
            ProcessScheduledQueue();
            UpdateContinuousLoopsAndVoices(dt);
            UpdateFootfalls();
        }

        private void LateUpdate()
        {
            if (!_initialized)
            {
                return;
            }

#if !UNITY_WEBGL
            // Zero-GC fast path: if active AudioListener changed or became disabled/destroyed during
            // a scene or camera transition, immediately attach TacOpsAudioLimiter on the exact same frame.
            if (_cachedActiveListener == null || !_cachedActiveListener.isActiveAndEnabled)
            {
                TacOpsAudioLimiter.EnsureAttachedToAllListeners();
                Camera cam = Camera.main;
                if (cam != null)
                {
                    _cachedActiveListener = cam.GetComponent<AudioListener>();
                }
                if (_cachedActiveListener == null || !_cachedActiveListener.isActiveAndEnabled)
                {
                    _cachedActiveListener = FindAnyObjectByType<AudioListener>();
                }
            }
#endif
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

            // Only the offensive hit markers get the short contact accent. Keep
            // defensive armor, low-ammo and UI sounds on their normal mix.
            MarkerMix mix = MarkerMix.Default;
            if (entry.EventId == SoundEventId.KillConfirm)
                mix = MarkerMix.Elimination;
            else if (library != null && entry == library.ArmorBreakV10)
                mix = MarkerMix.Shatter;
            else if (library != null && (entry == library.HitBodyV10 ||
                     entry == library.HitArmorV10 || entry == library.HitHeadshotV10))
                mix = MarkerMix.Contact;
            PlayClipOn2DPool(pool, ref cursor, clip, entry.Bus, entry.Volume * volumeScale,
                pitch * pitchScale, mix == MarkerMix.Contact ? MarkerAttackSeconds : delaySeconds, mix);
        }

        private void PlayClipOn2DPool(
            AudioSource[] pool,
            ref int cursor,
            AudioClip clip,
            AudioBusGroup bus,
            float baseVolume,
            float pitch,
            float delaySeconds,
            MarkerMix mix = MarkerMix.Default)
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

            // A kill must cut through the body/armor ticks that immediately precede it.
            // Use the same user-controlled gain as the direct shot. Keep the master limiter.
            float finalVol;
            if (mix == MarkerMix.Elimination)
            {
                finalVol = Mathf.Clamp01(baseVolume * 1.58f * PlayerEffectsGain);
            }
            else if (mix == MarkerMix.Shatter)
            {
                finalVol = Mathf.Clamp01(baseVolume * 1.22f * PlayerEffectsGain);
            }
            else if (mix == MarkerMix.Contact)
            {
                _scheduledContact = src;
                finalVol = Mathf.Clamp01(baseVolume * 1.04f * PlayerEffectsGain * ComputeFeedback2DPolyphonyScale());
            }
            else
            {
                bool feedback = bus == AudioBusGroup.Feedback;
                float capped = Mathf.Min(baseVolume, feedback ? .76f : .78f);
                float polyTrim = feedback ? ComputeFeedback2DPolyphonyScale() : 1f;
                finalVol = Mathf.Clamp01(capped * polyTrim * GetSoftwareBusGain(bus));
            }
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
            int priorityOverride = 4,
            float pitchOverride = -1f,
            float voiceLowPassCutoffHz = 22000f)
        {
            if (clip == null)
            {
                return false;
            }

            PlayerGunVoice voice = AcquirePlayerWeaponVoice();
            if (voice == null)
            {
                float fallbackPitch = pitchOverride > 0f
                    ? Mathf.Clamp(pitchOverride, 0.5f, 2.0f)
                    : UnityEngine.Random.Range(playerShotPitchMin, playerShotPitchMax);
                PlayClipOnSpatialPoolOccluded(
                    clip,
                    bus,
                    worldPosition,
                    Mathf.Min(nominalVolume, 0.90f),
                    fallbackPitch,
                    spatialBlendOverride,
                    Mathf.Max(1.0f, minDistance),
                    Mathf.Max(minDistance + 1f, maxDistance),
                    priorityOverride,
                    1f,
                    voiceLowPassCutoffHz);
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

            float pitch;
            if (pitchOverride > 0f)
            {
                pitch = Mathf.Clamp(pitchOverride, 0.5f, 2.0f);
            }
            else
            {
                // Organic micro-pitch (0.96..1.04) with anti-repeat spread so rapid shots never phase
                float loPitch = Mathf.Clamp(Mathf.Min(playerShotPitchMin, playerShotPitchMax), .98f, 1f);
                float hiPitch = Mathf.Clamp(Mathf.Max(playerShotPitchMin, playerShotPitchMax), 1f, 1.02f);
                pitch = UnityEngine.Random.Range(loPitch, hiPitch);
                if (Mathf.Abs(pitch - _lastPlayerShotPitch) < 0.015f)
                {
                    float mid = 0.5f * (loPitch + hiPitch);
                    pitch = _lastPlayerShotPitch > mid
                        ? UnityEngine.Random.Range(loPitch, mid)
                        : UnityEngine.Random.Range(mid, hiPitch);
                }
            }
            _lastPlayerShotPitch = pitch;

            // Prioritize the direct shot. The distant reflections retain the combat mix headroom.
            float loVol = Mathf.Min(playerShotVolumeMin, playerShotVolumeMax);
            float hiVol = Mathf.Max(playerShotVolumeMin, playerShotVolumeMax);
            float burstAccent = sinceLastShot > 0.22f ? 1.03f : 1.0f;
            float baseVol = Mathf.Clamp(nominalVolume * UnityEngine.Random.Range(loVol, hiVol) * burstAccent * 1.46f, 0f, 1.20f);
            voice.IsDirectShot = true;

            voice.Transform.position = worldPosition;
            voice.BaseVolume = baseVol;
            voice.TailDuckCurrent = 1f;
            voice.TailDuckTarget = 1f;
            voice.StartUnscaledTime = now;
            voice.Active = true;
#if !UNITY_WEBGL
            voice.VoiceLowPassHz = Mathf.Clamp(voiceLowPassCutoffHz, 250f, normalLowPassHz);
#endif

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
                float effectiveCutoff = Mathf.Min(_currentLowPassHz, voice.VoiceLowPassHz);
                bool shouldMuffle = effectiveCutoff < 19500f;
                ApplyLowPass(voice.LowPass, shouldMuffle, effectiveCutoff);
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
            float occlusionLowPassHz,
            float delay = 0f)
        {
            SpatialVoice voice = AcquireVoice(priority);
            if (voice == null)
            {
                return;
            }

            voice.Transform.position = worldPosition;
            voice.Bus = bus;
            voice.BaseVolume = Mathf.Clamp(baseVolume, 0f, 0.82f);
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

            if (delay > 0f) src.PlayDelayed(delay);
            else src.Play();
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

        private bool EvaluateWallOcclusion(Vector3 sourcePos, out float distToListener, out float occlusionGain,
            out float coverage, bool shot = false)
        {
            coverage = 0f;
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

            int mask = ResolveAcousticMask();
            coverage = shot ? ShotCoverage(start, end, mask) :
                (Physics.Linecast(start, end, mask, QueryTriggerInteraction.Ignore) ? 1f : 0f);
            occlusionGain = coverage > 0f ? DbToLinear(wallOcclusionAttenuationDb * coverage) : 1f;
            return coverage > 0f;
        }

#if !UNITY_WEBGL
        private float ComputeOcclusionCutoffHz(float distToListener, float coverage = 1f)
        {
            float lo = Mathf.Min(wallOcclusionCutoffMinHz, wallOcclusionCutoffMaxHz);
            float hi = Mathf.Max(wallOcclusionCutoffMinHz, wallOcclusionCutoffMaxHz);
            float distT = Mathf.InverseLerp(3f, 42f, distToListener);
            return Mathf.Lerp(10200f, Mathf.Lerp(hi, lo, distT), Mathf.Clamp01(coverage));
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
            if (!enableSpatialAcoustics || !_hasRoom || _room.Return < .02f || indoorTailSlapMaxScale <= 0.001f || library == null)
            {
                return;
            }

            SoundEventEntry entry = library.IndoorTailSlapV13;
            if (entry == null || !entry.HasClips)
            {
                return;
            }

            AudioClip clip = PickSlap(entry, out float pitch);
            if (clip == null)
            {
                return;
            }

            float indoorWeight = _room.Return;
            if (indoorWeight <= 0.01f)
            {
                return;
            }

            float now = Time.unscaledTime;
            float sincePrev = now - _lastIndoorTailUnscaledTime;
            _lastIndoorTailUnscaledTime = now;
            float rapidTrim = Mathf.Lerp(.46f, 1f, Mathf.InverseLerp(.060f, .19f, sincePrev));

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

            // Reflect from the wall side even when the player turns their back on it.
            Vector3 ear = _cachedListenerTransform ? _cachedListenerTransform.position : worldPosition;
            voice.Transform.position = ear + Vector3.Lerp(worldPosition - ear, _room.Bearing * 1.75f, .91f);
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
            src.spatialBlend = Mathf.Clamp01(entry.SpatialBlend + .54f * _room.Bearing.magnitude);
            src.minDistance = Mathf.Max(1.0f, entry.MinDistance);
            src.maxDistance = Mathf.Max(src.minDistance + 1f, entry.MaxDistance);
            src.priority = Mathf.Clamp(entry.Priority, 0, 256);
            src.volume = ComputePlayerWeaponVoiceVolume(voice);

#if !UNITY_WEBGL
            voice.VoiceLowPassHz = _room.Cutoff;
            float cutoff = Mathf.Min(_currentLowPassHz, voice.VoiceLowPassHz);
            ApplyLowPass(voice.LowPass, cutoff < 19500f, cutoff);
            if (voice.Reverb != null)
            {
                bool enableReverb = _indoorFactor > 0.20f;
                voice.Reverb.enabled = enableReverb;
                if (enableReverb)
                {
                    voice.Reverb.room = Mathf.Lerp(-2200f, -850f, indoorWeight);
                    voice.Reverb.reflectionsLevel = Mathf.Lerp(-1200f, -340f, indoorWeight);
                    voice.Reverb.reflectionsDelay = .004f + .48f * _room.Delay;
                    voice.Reverb.reverbDelay = Mathf.Lerp(.009f, .042f, _room.Size);
                    voice.Reverb.decayTime = Mathf.Lerp(.24f, .94f, _room.Size) * Mathf.Lerp(.65f, 1f, rapidTrim);
                    voice.Reverb.roomHF = Mathf.Lerp(-360f, -960f, _room.Size);
                }
            }
#endif

            src.PlayDelayed(_room.Delay);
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

            // 2. Update pause, player-dead muffle (smooth ~285ms un-muffle prevents +8.5 dB respawn pop), low-health, shellshock & adaptive combat intensity blends
            _pauseBlend = Mathf.MoveTowards(_pauseBlend, _isPaused ? 1f : 0f, dt * 6.5f);
            _playerDeadBlend = _isPlayerDeadMuffled
                ? Mathf.MoveTowards(_playerDeadBlend, 1f, dt * 4.5f)
                : Mathf.MoveTowards(_playerDeadBlend, 0f, dt * 3.5f);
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

            // 5. Update Ambience (independent AmbienceVolume bus) & Multi-Layer Adaptive Music (Menu / Tension / Combat / Stingers)
            float ambBus = GetSoftwareBusGain(AudioBusGroup.Ambience);
            float musBus = GetSoftwareBusGain(AudioBusGroup.Music);
            float fbBus = GetSoftwareBusGain(AudioBusGroup.Feedback);

            UpdateKitGains();
            if (_actionSource && _actionSource.isPlaying)
                _actionSource.volume = ActionGain;

            if (_deathFeedbackSource != null && _deathFeedbackSource.isPlaying)
            {
                float pauseFactor = DbToLinear(_pauseBlend * pauseDuckDb);
                _deathFeedbackSource.volume = Mathf.Clamp01(_deathFeedbackBaseVolume * fbBus * pauseFactor);
            }

            // Smooth stinger ducking envelope so Victory/Defeat/Draw stingers shine cleanly over looping BGM
            if (_stingerDuckRemaining > 0f && dt > 0f)
            {
                _stingerDuckRemaining = Mathf.Max(0f, _stingerDuckRemaining - dt);
            }
            bool stingerActive = _stingerDuckRemaining > 0.01f || (_musicStingerSource != null && _musicStingerSource.isPlaying);
            _stingerDuckBlend = dt > 0f
                ? Mathf.MoveTowards(_stingerDuckBlend, stingerActive ? 1f : 0f, dt * (stingerActive ? 9f : 1.6f))
                : (stingerActive ? 1f : 0f);
            float stingerLoopDuckGain = DbToLinear(_stingerDuckBlend * -14f);

            if (_musicStingerSource != null && _musicStingerSource.isPlaying)
            {
                _musicStingerSource.volume = Mathf.Clamp01(_stingerBaseVolume * musBus);
            }

            if (_ambienceSource != null && library != null && library.AmbienceLoop != null)
            {
                float combatAtten = Mathf.Lerp(1.0f, 0.72f, _currentCombatIntensity);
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

            // Compute target stem weights for Menu, Tension, and Combat loops
            float targetMenuWeight = 0f;
            float targetTensionWeight = 0f;
            float targetCombatWeight = 0f;

            switch (_musicState)
            {
                case MusicState.Menu:
                    targetMenuWeight = 1f;
                    break;
                case MusicState.Tension:
                {
                    float combatT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.84f, _currentCombatIntensity));
                    targetTensionWeight = Mathf.Lerp(0.92f, 0.26f, combatT);
                    targetCombatWeight = combatT;
                    break;
                }
                case MusicState.Combat:
                {
                    float highIntensity = Mathf.Max(_currentCombatIntensity, 0.82f);
                    float combatT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.82f, highIntensity));
                    targetTensionWeight = Mathf.Lerp(0.60f, 0.24f, combatT);
                    targetCombatWeight = combatT;
                    break;
                }
                case MusicState.Victory:
                case MusicState.Defeat:
                case MusicState.Silent:
                default:
                    break;
            }

            float musicBlendStep = dt > 0f ? (1f - Mathf.Exp(-dt * 2.4f)) : 1f;
            _menuMusicWeight = Mathf.Lerp(_menuMusicWeight, targetMenuWeight, musicBlendStep);
            _tensionMusicWeight = Mathf.Lerp(_tensionMusicWeight, targetTensionWeight, musicBlendStep);
            _combatMusicWeight = Mathf.Lerp(_combatMusicWeight, targetCombatWeight, musicBlendStep);

            float musicEnvelopeGain = duckGain * stingerLoopDuckGain * musBus;

            bool hasMenu = _musicMenuSource != null && library != null && library.MenuMusicLoop != null;
            bool hasTension = _musicTensionSource != null && library != null && library.TensionMusicLoop != null;
            bool hasCombat = _musicCombatSource != null && library != null && library.CombatMusicLoop != null;

            if (hasMenu)
            {
                float menuVol = Mathf.Clamp01(library.MenuMusicBaseVolume * _menuMusicWeight * musicEnvelopeGain);
                _musicMenuSource.volume = menuVol;
                if (_menuMusicWeight > 0.005f && !_musicMenuSource.isPlaying && musBus > 0.001f)
                {
                    _musicMenuSource.Play();
                }
                else if (_menuMusicWeight <= 0.002f && _musicMenuSource.isPlaying)
                {
                    _musicMenuSource.Stop();
                }
#if !UNITY_WEBGL
                ApplyLowPass(_musicMenuLowPass, lpfActive, _currentLowPassHz);
#endif
            }

            if (hasTension)
            {
                // Graceful fallback to TensionBed on Menu only if MenuMusicLoop is missing
                float effectiveTension = (!hasMenu && _musicState == MusicState.Menu)
                    ? Mathf.Max(_tensionMusicWeight, _menuMusicWeight * 0.72f)
                    : _tensionMusicWeight;
                _musicTensionSource.volume = Mathf.Clamp01(library.TensionMusicBaseVolume * effectiveTension * musicEnvelopeGain);
#if !UNITY_WEBGL
                ApplyLowPass(_musicTensionLowPass, lpfActive, _currentLowPassHz);
#endif
            }

            if (hasCombat)
            {
                _musicCombatSource.volume = Mathf.Clamp01(library.CombatMusicBaseVolume * _combatMusicWeight * musicEnvelopeGain);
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
                    v.VoiceLowPassHz = normalLowPassHz;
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
                float effectiveCutoff = Mathf.Min(_currentLowPassHz, v.VoiceLowPassHz);
                bool shouldMuffle = lpfActive || effectiveCutoff < 19500f;
                ApplyLowPass(v.LowPass, shouldMuffle, effectiveCutoff);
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

            float rapidAtten = Mathf.Lerp(.47f, 1f, Mathf.InverseLerp(.065f, .25f, sincePrevTail));
            voice.Transform.position = worldPosition;
            voice.BaseVolume = Mathf.Clamp(nominalVolume * rapidAtten, 0f, 0.72f);
            voice.TailDuckCurrent = 1f;
            voice.TailDuckTarget = 1f;
            voice.StartUnscaledTime = now;
            voice.Active = true;
#if !UNITY_WEBGL
            voice.VoiceLowPassHz = normalLowPassHz;
#endif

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
            if (weapon == WeaponId.Chigurh) return "B12";
            if (weapon == WeaponId.Oryx) return "SR7";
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

        private float PlayerEffectsGain => (_mixerControlsMaster ? 1f : _settings.MasterVolume)
                                        * (_mixerControlsSfx ? 1f : _settings.SfxVolume);

        // Leave room for the impact and the start of the metallic ring.
        // Restore the direct shot for the next rounds of an automatic burst.
        private float EliminationShotGain()
        {
            float age = Time.unscaledTime - _lastEliminationTime;
            if (age < 0f || age >= .144f) return 1f;
            if (age < .028f) return Mathf.SmoothStep(.88f, .43f, age / .028f);
            return Mathf.SmoothStep(.43f, 1f, (age - .066f) / .078f);
        }

        private float ComputePlayerWeaponVoiceVolume(PlayerGunVoice voice)
        {
            float busGain = GetSoftwareBusGain(AudioBusGroup.SFX);
            float stateFactor = DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb);
            // The main transient has a dedicated budget. Do not let unrelated gunfire
            // and impacts reduce it again. Keep the user's mixer and mute controls.
            if (voice.IsDirectShot)
            {
                // Leave the muzzle transient intact, then make a short gap in its
                // sustain for confirmed hits. A miss never ducks the local shot.
                float age = Time.unscaledTime - _contactTime;
                float contact = age >= 0f && age < .075f
                    ? Mathf.Min(Mathf.Clamp01(age / .016f), Mathf.Clamp01((.075f - age) / .033f)) : 0f;
                float gain = Mathf.Min(EliminationShotGain(), 1f - contact * .23f);
                busGain = PlayerEffectsGain * .96f * gain;
            }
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

        private float ComputeDynamicHeadroomScale()
        {
            int activeVoices = 0;
            if (_spatialPool != null)
            {
                for (int i = 0; i < _spatialPool.Length; i++)
                {
                    if (_spatialPool[i] != null && _spatialPool[i].Active) activeVoices++;
                }
            }
            if (_playerWeaponPool != null)
            {
                for (int i = 0; i < _playerWeaponPool.Length; i++)
                {
                    if (_playerWeaponPool[i] != null && _playerWeaponPool[i].Active) activeVoices++;
                }
            }
            if (_playerTailPool != null)
            {
                for (int i = 0; i < _playerTailPool.Length; i++)
                {
                    if (_playerTailPool[i] != null && _playerTailPool[i].Active) activeVoices++;
                }
            }
            if (_playerIndoorTailPool != null)
            {
                for (int i = 0; i < _playerIndoorTailPool.Length; i++)
                {
                    if (_playerIndoorTailPool[i] != null && _playerIndoorTailPool[i].Active) activeVoices++;
                }
            }

            // -2.4 dB nominal headroom (0.76) tapering smoothly down to 0.48 under intense 14+ voice combat
            float crowdT = Mathf.Clamp01((activeVoices - 3f) / 11f);
            return Mathf.Lerp(0.76f, 0.48f, crowdT);
        }

        private float ComputeFeedback2DPolyphonyScale()
        {
            int active = CountPlaying(_feedbackHitSources)
                + CountPlaying(_feedbackArmorSources)
                + CountPlaying(_feedbackDefensiveSources)
                + CountPlaying(_feedbackArmorBreakSources)
                + CountPlaying(_feedbackKillSources)
                + CountPlaying(_feedbackMultiKillSources);

            if (active <= 1)
            {
                return 1f;
            }

            return Mathf.Max(0.58f, 1f / Mathf.Sqrt(1f + 0.38f * (active - 1)));
        }

        private static int CountPlaying(AudioSource[] pool)
        {
            if (pool == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] != null && pool[i].isPlaying)
                {
                    count++;
                }
            }
            return count;
        }

        private float EvaluateExplosionStackingScale()
        {
            float now = Time.unscaledTime;
            float elapsed = now - _lastExplosionUnscaledTime;
            if (elapsed > 0.24f)
            {
                _recentExplosionCount = 1;
                _lastExplosionUnscaledTime = now;
                return 1.0f;
            }

            // Prevent >3 simultaneous frame-stacked explosions from slamming the limiter
            if (_recentExplosionCount >= 3 && elapsed < 0.065f)
            {
                return 0f;
            }

            _recentExplosionCount++;
            _lastExplosionUnscaledTime = now;
            if (_recentExplosionCount == 2) return 0.68f;
            if (_recentExplosionCount == 3) return 0.48f;
            return 0.36f;
        }

        private static float ResolveMechanicalFoleyCutoffHz(SoundEventId id)
        {
            switch (id)
            {
                case SoundEventId.LaserToggle:
                    return 5400f;
                case SoundEventId.DryFire:
                case SoundEventId.ReloadBoltRack:
                    return 6200f;
                case SoundEventId.ReloadMagOut:
                case SoundEventId.ReloadMagIn:
                case SoundEventId.AdsToggle:
                    return 6800f;
                default:
                    return 22000f;
            }
        }

        private static float ResolveMechanicalFoleyPitchScale(SoundEventId id)
        {
            switch (id)
            {
                case SoundEventId.LaserToggle:
                    return 0.92f;
                case SoundEventId.DryFire:
                case SoundEventId.ReloadBoltRack:
                    return 0.96f;
                default:
                    return 1.0f;
            }
        }

        private static float ResolveMechanicalFoleyVolumeScale(SoundEventId id)
        {
            switch (id)
            {
                case SoundEventId.LaserToggle:
                    return 0.72f;
                default:
                    return 1.0f;
            }
        }

        private float GetSoftwareBusGain(AudioBusGroup bus)
        {
            float master = _mixerControlsMaster ? 1f : _settings.MasterVolume;
            switch (bus)
            {
                case AudioBusGroup.Music:
                    return master * (_mixerControlsMusic ? 1f : _settings.MusicVolume);
                case AudioBusGroup.Ambience:
                    return master * (_mixerControlsAmbience ? 1f : _settings.AmbienceVolume);
                case AudioBusGroup.UI:
                    return master * (_mixerControlsSfx ? 1f : _settings.SfxVolume) * 0.78f;
                case AudioBusGroup.Feedback:
                    return master * (_mixerControlsSfx ? 1f : _settings.SfxVolume) * 0.72f;
                case AudioBusGroup.SFX:
                default:
                    return master * (_mixerControlsSfx ? 1f : _settings.SfxVolume) * ComputeDynamicHeadroomScale();
            }
        }

        private AudioMixerGroup ResolveMixerGroup(AudioBusGroup bus)
        {
            switch (bus)
            {
                case AudioBusGroup.Feedback: return feedbackMixerGroup != null ? feedbackMixerGroup : sfxMixerGroup;
                case AudioBusGroup.UI:       return uiMixerGroup != null ? uiMixerGroup : sfxMixerGroup;
                case AudioBusGroup.Ambience: return ambienceMixerGroup;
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
