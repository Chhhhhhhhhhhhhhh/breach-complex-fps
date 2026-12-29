using TacOps.Contracts;
using TacOps.Core;
using TacOps.Weapons;
using UnityEngine;

namespace TacOps.VFX
{
    public sealed partial class TacOpsVfxManager
    {
        private PackBallistics _ballistics;

        private sealed class Plume
        {
            public ParticleSystem Emitter;
            public ParticleSystem[] Parts;
            public Vector2[] Sizes;
            public bool[] Gas;
        }

        private Plume[] _plumes;
        private Plume _lastPlume;
        private Transform _plumeAnchor;
        private float _followTime;
        private float _caseDue;
        private Vector3 _boltLocal, _boltVelocity, _boltSpin;
        private Quaternion _boltRoll;

        private void BuildPackEffects()
        {
            _ballistics = Resources.Load<PackBallistics>("TacticalFPS/Ballistics");
            if (!_ballistics || _ballistics.flashes == null || _ballistics.flashes.Length != 9) return;
            _plumes = new Plume[_ballistics.flashes.Length];
            for (int slot = 0; slot < _plumes.Length; ++slot)
            {
                GameObject source = _ballistics.flashes[slot];
                if (!source) continue;
                GameObject instance = Instantiate(source, _poolRoot, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.SetActive(true);
                var root = instance.GetComponent<ParticleSystem>();
                var parts = instance.GetComponentsInChildren<ParticleSystem>(true);
                var plume = new Plume
                {
                    Emitter = root, Parts = parts, Sizes = new Vector2[parts.Length], Gas = new bool[parts.Length]
                };
                root.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                for (int i = 0; i < parts.Length; ++i)
                {
                    var system = parts[i];
                    bool spark = system.name == "Sparks";
                    bool smoke = system.name == "Smoke";
                    var renderer = system.GetComponent<ParticleSystemRenderer>();
                    // The donor spark uses a built-in renderer. Use the game's
                    // URP spark material on the original cone and burst instead.
                    if (spark) renderer.sharedMaterial = _additiveSparkMat;
                    if (!renderer.sharedMaterial || !renderer.sharedMaterial.shader.isSupported)
                    {
                        renderer.enabled = false;
                        continue;
                    }
                    system.gameObject.layer = TacOpsLayers.Viewmodel;
                    system.useAutoRandomSeed = false;
                    system.randomSeed = (uint)(2107 + 37 * slot + i);
                    var main = system.main;
                    main.playOnAwake = false;
                    main.loop = false;
                    main.stopAction = ParticleSystemStopAction.None;
                    main.maxParticles = spark ? 12 : 5;
                    // The authored effects are long exposures. Let gases
                    // leave the brake quickly, but keep the smoke in world space.
                    main.simulationSpeed = spark ? 1.2f : smoke ? 2f : 4.6f;
                    main.simulationSpace = smoke || spark ? ParticleSystemSimulationSpace.World
                        : ParticleSystemSimulationSpace.Local;
                    plume.Gas[i] = !smoke && !spark;
                    var size = main.startSize;
                    plume.Sizes[i] = new Vector2(size.constantMin, size.constantMax) *
                        (spark ? .85f : smoke ? .30f : slot == 2 || slot == 7 ? .17f : .255f);
                }
                _plumes[slot] = plume;
            }
        }

        // A single warmed local emitter per pattern. Keep the distant players
        // on the pooled single-draw flash cards to bound high-count firefights.
        private bool EmitPackFlash(WeaponId weapon, Transform anchor, Vector3 position,
            Quaternion rotation, float ads, bool muted)
        {
            if (_plumes == null || TacOpsGraphicsSettings.CurrentPreset == UserSettingsData.GraphicsPresetLow)
                return false;
            int slot = weapon switch
            {
                WeaponId.M1911 or WeaponId.HC50 => 1,
                WeaponId.M870 or WeaponId.Chigurh => 2,
                WeaponId.SR7 or WeaponId.Oryx => 3,
                WeaponId.KR76 when !muted => 4,
                _ => 0
            };
            var plume = _plumes[slot + (muted ? 5 : 0)];
            if (plume == null || !plume.Emitter) return false;
            if (_lastPlume != null && _lastPlume != plume)
                _lastPlume.Emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _lastPlume = plume;
            _plumeAnchor = anchor;
            _followTime = .067f;
            var root = plume.Emitter;
            root.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            root.transform.SetPositionAndRotation(position, rotation);
            float mask = Mathf.Lerp(1f, .32f, ads);
            for (int i = 0; i < plume.Parts.Length; ++i)
            {
                var part = plume.Parts[i];
                var main = part.main;
                float quiet = !muted ? 1f : plume.Gas[i] ? .27f : .62f;
                Vector2 size = plume.Sizes[i] * mask * quiet;
                main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
                part.randomSeed = (uint)(3059 + 37 * _playerShotCounter + i);
            }
            root.Play(true);
            return true;
        }

        private void FollowBrake()
        {
            if (_followTime <= 0f || _lastPlume == null || !_plumeAnchor) return;
            _followTime -= Time.deltaTime;
            if (_plumeAnchor.gameObject.activeInHierarchy)
                _lastPlume.Emitter.transform.SetPositionAndRotation(_plumeAnchor.position, _plumeAnchor.rotation);
            else
                ClearPackEffects();
        }

        private void ClearPackEffects()
        {
            if (_lastPlume != null && _lastPlume.Emitter)
                _lastPlume.Emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _lastPlume = null;
            _plumeAnchor = null;
            _followTime = _caseDue = 0f;
        }

        private bool BindPackCase(ShellCasingItem shell, WeaponId weapon, bool link)
        {
            if (!_ballistics || _ballistics.cases == null || _ballistics.cases.Length != 5) return false;
            int index = link ? 4 : weapon switch
            {
                WeaponId.M1911 or WeaponId.MP7 => 1,
                WeaponId.M870 or WeaponId.Chigurh => 2,
                WeaponId.Oryx => 3,
                _ => 0
            };
            Mesh mesh = _ballistics.cases[index];
            var finish = _ballistics.finishes[index];
            if (!mesh || !finish || !finish.shader.isSupported) return false;
            shell.Mesh.sharedMesh = mesh;
            shell.Renderer.sharedMaterial = finish;
            return true;
        }

        private void ThrowOrScheduleCase(Vector3 position, Quaternion rotation, Vector3 velocity, WeaponId weapon)
        {
            // Take the same three randoms as the legacy ejection. A link or
            // delayed bolt must not change the sequence used by ballistics.
            var spin = new Vector3(Random.Range(880f,1520f), Random.Range(-860f,860f), Random.Range(680f,1320f));
            // R08 stores the spent rounds until reload. Its authored cylinder
            // tracks animate the actual cases out of the drum at extraction.
            if (weapon == WeaponId.HC50) return;
            if (weapon == WeaponId.Oryx && ResolveMainCamera() is Camera camera)
            {
                // The Oryx bolt reaches the back of its travel on frame 40 of
                // the 100-frame take. Follow the eye until that point.
                var eye = camera.transform;
                _caseDue = .4f * (60f / 43f);
                _boltLocal = eye.InverseTransformPoint(position);
                _boltRoll = Quaternion.Inverse(eye.rotation) * rotation;
                _boltVelocity = eye.InverseTransformDirection(velocity);
                _boltSpin = spin;
                return;
            }
            SpawnSpentCase(position, rotation, velocity, weapon, false, spin);
            if (weapon != WeaponId.MG55 || !_ballistics ||
                TacOpsGraphicsSettings.CurrentPreset == UserSettingsData.GraphicsPresetLow) return;
            Vector3 kick = velocity * .5f + Vector3.down * .64f + rotation * Vector3.back * .45f;
            SpawnSpentCase(position + rotation * Vector3.up * .026f, rotation, kick, weapon, true, -spin * .81f);
        }

        private void TickBoltCase(float dt)
        {
            if (_caseDue <= 0f) return;
            var weapon = TacOpsWeaponController.Instance;
            var camera = ResolveMainCamera();
            if (!camera || (weapon && (weapon.ActiveWeaponId != WeaponId.Oryx || weapon.IsSwapping ||
                                        weapon.IsReloading || weapon.IsMeleeActive || weapon.IsGrenadeActive)))
            {
                _caseDue = 0f;
                return;
            }
            _caseDue -= dt;
            if (_caseDue > 0f) return;
            var eye = camera.transform;
            SpawnSpentCase(eye.TransformPoint(_boltLocal), eye.rotation * _boltRoll,
                eye.TransformDirection(_boltVelocity), WeaponId.Oryx, false, _boltSpin);
        }
    }
}
