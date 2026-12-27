using System;
using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;
using TacOps.UI;
using TacOps.VFX;

namespace TacOps.Destruction
{
    /// <summary>
    /// Pressurized CO2 / dry-powder Fire Extinguisher (Prop_FireExtinguisher.fbx) implementing
    /// IDamageable, ITacOpsGrabbable, and ITacOpsKickable.
    /// When shot or breached: pops valve with ExtinguisherHiss SFX, spins across the floor with
    /// pressurized thrust, spawns a dense 4.4m volumetric white smoke cloud for 10s via
    /// TacOpsVfxManager.SpawnTacticalSmokeCloud, AND registers the cloud in TacOpsSmokeVolumeRegistry
    /// so enemy AI genuinely loses line-of-sight through the smoke!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsFireExtinguisher : MonoBehaviour, IDamageable, ITacOpsGrabbable, ITacOpsKickable
    {
        private static readonly List<TacOpsFireExtinguisher> ActiveExtinguishers = new List<TacOpsFireExtinguisher>(16);
        private static Material s_SharedSprayMat;
        private static Texture2D s_SharedSprayTex;

        [Header("Physics & Smoke Tuning")]
        [SerializeField] private float massKg = 7.0f;
        [Min(5f)] [SerializeField] private float maxHealth = 18f;
        [SerializeField] private float smokeRadius = 4.4f;
        [SerializeField] private float smokeDuration = 10.0f;
        [SerializeField] private float sprayThrustDuration = 0.95f;
        [SerializeField] private float sprayThrustAcceleration = 22f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private Transform spraySocket;

        private float _currentHealth;
        private bool _isTriggered;
        private bool _isHeld;
        private float _sprayElapsed;
        private bool _spawnedSecondaryCloud;
        private Vector3 _initialCloudOrigin;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private ParticleSystem _sprayVfx;

        // IDamageable
        public bool IsAlive => !_isTriggered && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;

        // ITacOpsGrabbable
        public bool CanGrab => !_isTriggered && !_isHeld;
        public float MassKg => massKg;
        public string GrabPromptLabel => TacOpsLoc.Get(LocKey.PropNameExtinguisher);
        public Rigidbody Body => body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveExtinguishers.Clear();
            s_SharedSprayMat = null;
            s_SharedSprayTex = null;
        }

        public static void ResetAllExtinguishers()
        {
            for (int i = 0; i < ActiveExtinguishers.Count; i++)
            {
                if (ActiveExtinguishers[i] != null)
                {
                    ActiveExtinguishers[i].ResetExtinguisher();
                }
            }
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            SetupComponents();
            _currentHealth = maxHealth;
            _isTriggered = false;
        }

        private void OnEnable()
        {
            if (!ActiveExtinguishers.Contains(this))
            {
                ActiveExtinguishers.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveExtinguishers.Remove(this);
        }

        public void OnGrabbed(GameObject holder)
        {
            _isHeld = true;
        }

        public void OnReleased(Vector3 releaseVelocity, bool wasThrown)
        {
            _isHeld = false;
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (body == null) return;
            Vector3 dir = kickDirection.sqrMagnitude > 0.001f ? kickDirection.normalized : transform.forward;
            body.isKinematic = false;
            body.WakeUp();
            body.linearVelocity = dir * 16.5f + Vector3.up * 2.6f;
            body.angularVelocity = Vector3.Cross(Vector3.up, dir) * 9.0f;
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_isTriggered)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Metal,
                    TargetName = "FIRE EXTINGUISHER",
                    HitPoint = info.Point
                };
            }

            float dmg = Mathf.Max(0f, info.Amount);
            _currentHealth = Mathf.Max(0f, _currentHealth - dmg);
            bool popNow = _currentHealth <= 0.001f || dmg >= 12f || info.IsExplosive || (info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh);

            if (popNow)
            {
                TriggerPressurizedRelease(info.Direction);
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = popNow,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Metal,
                TargetName = "FIRE EXTINGUISHER",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        private void Update()
        {
            if (!_isTriggered || _sprayElapsed >= sprayThrustDuration)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            _sprayElapsed += Time.deltaTime;

            // If canister spiraled across the floor, lay a second smoke cloud where it finishes spraying!
            if (!_spawnedSecondaryCloud && _sprayElapsed >= sprayThrustDuration * 0.72f)
            {
                _spawnedSecondaryCloud = true;
                if (Vector3.Distance(transform.position, _initialCloudOrigin) >= 2.2f)
                {
                    SpawnAndRegisterSmoke(transform.position + Vector3.up * 0.8f, smokeRadius * 0.90f, smokeDuration);
                }
            }

            if (_sprayElapsed >= sprayThrustDuration && _sprayVfx != null && _sprayVfx.isPlaying)
            {
                _sprayVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void FixedUpdate()
        {
            if (!_isTriggered || _sprayElapsed >= sprayThrustDuration || body == null || body.isKinematic)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            Vector3 nozzleDir = spraySocket != null ? spraySocket.forward : transform.forward;
            body.WakeUp();
            body.AddForce(-nozzleDir * sprayThrustAcceleration, ForceMode.Acceleration);
            body.AddTorque(new Vector3(14f, 22f, -12f), ForceMode.Acceleration);
        }

        public void ResetExtinguisher()
        {
            _isTriggered = false;
            _isHeld = false;
            _currentHealth = maxHealth;
            _sprayElapsed = 0f;
            _spawnedSecondaryCloud = false;

            if (_sprayVfx != null)
            {
                _sprayVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);

            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        internal void TriggerPressurizedRelease(Vector3 shotDirection)
        {
            if (_isTriggered)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, shotDirection);
            _isTriggered = true;
            _currentHealth = 0f;
            _sprayElapsed = 0f;
            _spawnedSecondaryCloud = false;
            _initialCloudOrigin = transform.position + Vector3.up * 0.85f;

            // 1. Spawn dense white tactical smoke cloud & register LOS occlusion sphere for 10 seconds!
            SpawnAndRegisterSmoke(_initialCloudOrigin, smokeRadius, smokeDuration);

            // 2. Pressurized valve pop + CO2 hiss SFX
            TacOpsBreachAudio.Play(TacOpsBreachAudio.ExtinguisherHiss, transform.position, 1.0f);

            // 3. Spin and launch cylinder slightly with pressurized recoil
            if (body != null)
            {
                body.isKinematic = false;
                body.WakeUp();
                Vector3 kick = shotDirection;
                kick.y = 0f;
                if (kick.sqrMagnitude < 0.01f) kick = transform.forward;
                kick.Normalize();
                body.linearVelocity += kick * 5.2f + Vector3.up * 2.2f;
                body.angularVelocity = new Vector3(
                    UnityEngine.Random.Range(-14f, 14f),
                    UnityEngine.Random.Range(-18f, 18f),
                    UnityEngine.Random.Range(-14f, 14f));
            }

            StartSprayVfx();
        }

        private static void SpawnAndRegisterSmoke(Vector3 worldPos, float radius, float duration)
        {
            TacOpsSmokeVolumeRegistry.RegisterSmoke(worldPos, radius, duration);
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SpawnTacticalSmokeCloud(worldPos, radius, duration);
            }
        }

        private void StartSprayVfx()
        {
            Transform anchor = spraySocket != null ? spraySocket : transform;
            Vector3 localOffset = spraySocket != null ? Vector3.zero : new Vector3(0f, 0.56f, 0.09f);

            if (_sprayVfx == null)
            {
                GameObject go = new GameObject("ExtinguisherCO2Jet");
                go.transform.SetParent(anchor, false);
                go.transform.localPosition = localOffset;

                _sprayVfx = go.AddComponent<ParticleSystem>();
                _sprayVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule main = _sprayVfx.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 11.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.95f, 0.97f, 1.0f, 0.72f),
                    new Color(0.84f, 0.88f, 0.94f, 0.52f));
                main.maxParticles = 96;

                ParticleSystem.EmissionModule em = _sprayVfx.emission;
                em.rateOverTime = 95f;

                ParticleSystem.ShapeModule sh = _sprayVfx.shape;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 18f;
                sh.radius = 0.04f;

                ParticleSystemRenderer psr = _sprayVfx.GetComponent<ParticleSystemRenderer>();
                if (s_SharedSprayTex == null)
                {
                    s_SharedSprayTex = CreateSoftSprayTexture("Tex_TacOps_CO2Spray", 64);
                }
                if (s_SharedSprayMat == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (shader != null)
                    {
                        s_SharedSprayMat = new Material(shader) { name = "TacOps_CO2Spray_Mat" };
                        s_SharedSprayMat.SetTexture("_BaseMap", s_SharedSprayTex);
                        s_SharedSprayMat.mainTexture = s_SharedSprayTex;
                        s_SharedSprayMat.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1.0f, 0.72f));
                        s_SharedSprayMat.SetFloat("_Surface", 1f);
                        s_SharedSprayMat.SetFloat("_ZWrite", 0f);
                        s_SharedSprayMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        s_SharedSprayMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        s_SharedSprayMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        s_SharedSprayMat.renderQueue = 3000;
                    }
                }
                if (psr != null && s_SharedSprayMat != null)
                {
                    psr.sharedMaterial = s_SharedSprayMat;
                    psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            _sprayVfx.Play();
        }

        private static Texture2D CreateSoftSprayTexture(string texName, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = texName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float radial = Mathf.Clamp01(1f - r);
                    radial = radial * radial * (3f - 2f * radial);
                    float n = Mathf.PerlinNoise((nx + 1f) * 2.5f + 2.1f, (ny + 1f) * 2.5f + 4.7f);
                    float a = Mathf.Clamp01(radial * Mathf.Lerp(0.55f, 1.1f, n));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void SetupComponents()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            gameObject.tag = TacOpsLayers.TagDestructible;

            if (body == null)
            {
                body = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            }
            body.mass = massKg;
            body.linearDamping = 0.30f;
            body.angularDamping = 0.50f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.useGravity = true;
            body.isKinematic = false;

            if (spraySocket == null)
            {
                Transform[] children = GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i].name.IndexOf("Spray", StringComparison.OrdinalIgnoreCase) >= 0
                        || children[i].name.IndexOf("Nozzle", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        spraySocket = children[i];
                        break;
                    }
                }
            }

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            if (cols.Length == 0)
            {
                CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 0.31f, 0f);
                cap.radius = 0.105f;
                cap.height = 0.62f;
            }
            else
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] is MeshCollider mc) mc.convex = true;
                }
            }
        }
    }
}
