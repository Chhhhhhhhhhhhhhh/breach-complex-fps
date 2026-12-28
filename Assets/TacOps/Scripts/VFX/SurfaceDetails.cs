using UnityEngine;
using TacOps.Contracts;

namespace TacOps.VFX
{
    public sealed partial class TacOpsVfxManager
    {
        // Two lights for the whole view, including shotgun volleys. No lights on individual fragments.
        private struct Bounce
        {
            private Light _lamp;
            private float _born, _life, _peak;
            private int _frame;

            public Bounce(Transform parent, string label) : this()
            {
                _lamp = new GameObject(label).AddComponent<Light>();
                _lamp.transform.SetParent(parent, false);
                _lamp.type = LightType.Point;
                _lamp.shadows = LightShadows.None;
                _lamp.cullingMask = ~(1 << TacOpsLayers.Viewmodel);
                _lamp.enabled = false;
            }

            public void Fire(Vector3 at, Color tint, float peak, float radius, float lifetime)
            {
                if (!_lamp || (_lamp.enabled && _frame == Time.frameCount && _peak >= peak)) return;
                _lamp.transform.position = at;
                _lamp.color = tint;
                _lamp.range = radius;
                _lamp.intensity = _peak = peak;
                _lamp.enabled = true;
                _born = 0f;
                _life = lifetime;
                _frame = Time.frameCount;
            }

            public void Step(float dt)
            {
                if (!_lamp || !_lamp.enabled || _frame == Time.frameCount) return;
                _born += dt;
                float k = 1f - Mathf.Clamp01(_born / _life);
                _lamp.intensity = k * k * _peak;
                if (k <= 0f) Clear();
            }

            public void Clear() { if (_lamp) _lamp.enabled = false; }
        }

        private Bounce _wallLight, _strikeLight;
        private ParticleSystem _splinters, _grit, _shards;
        private int _detailFrame = -1, _detailCount;

        private void BuildSurfaceDetails()
        {
            _wallLight = new Bounce(_poolRoot, "Muzzle reflection");
            _strikeLight = new Bounce(_poolRoot, "Impact reflection");
            _splinters = MakeChips("Oak slivers", new Color(.73f, .46f, .22f), .13f, .0f);
            _grit = MakeChips("Stone grit", new Color(.55f, .53f, .49f), .22f, .0f);
            _shards = MakeChips("Glass facets", new Color(.65f, .9f, 1f), .96f, .36f);
        }

        private ParticleSystem MakeChips(string label, Color color, float polish, float metal)
        {
            var ps = Instantiate(_plateChips, _poolRoot, false);
            ps.name = label;
            var main = ps.main;
            main.maxParticles = 48;
            main.startSize3D = true;
            var collision = ps.collision;
            collision.collidesWith = TacOpsLayers.WorldGeometryMask;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            var material = new Material(renderer.sharedMaterial) { name = label };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", polish);
            _ownedAssets.Add(material);
            renderer.sharedMaterial = material;
            return ps;
        }

        private void LightNearCover(Vector3 muzzle, Vector3 forward, float power, float ads)
        {
            if (!Physics.Raycast(muzzle, forward, out RaycastHit hit, 4.6f, TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore)) return;
            float incidence = Mathf.Clamp01(-Vector3.Dot(forward, hit.normal));
            float reflected = power * Mathf.Lerp(.18f, .67f, incidence) *
                (1f - Mathf.InverseLerp(.68f, 4.6f, hit.distance)) * (1f - .52f * ads);
            if (reflected < .05f) return;
            _wallLight.Fire(hit.point + hit.normal * .64f, new Color(1f, .615f, .28f),
                reflected, 2.45f, .062f);
        }

        private void SurfaceDetails(SurfaceType surface, Vector3 point, Vector3 n, Vector3 incoming,
            float read, ParticleSystem mist)
        {
            if (_detailFrame != Time.frameCount)
            {
                _detailFrame = Time.frameCount;
                _detailCount = 0;
            }
            if (_detailCount >= 3) return;
            Vector3 flow = Vector3.ProjectOnPlane(incoming, n);
            ParticleSystem chips;
            Vector3 size;
            int count;
            switch (surface)
            {
                case SurfaceType.Metal:
                case SurfaceType.Explosive:
                    _strikeLight.Fire(point + n * .39f, new Color(1f, .54f, .18f), 1.23f, 1.5f, .049f);
                    return;
                case SurfaceType.Wood:
                    chips = _splinters;
                    size = new Vector3(.133f, .027f, .045f);
                    count = 6;
                    break;
                case SurfaceType.Glass:
                    chips = _shards;
                    size = new Vector3(.108f, .096f, .018f);
                    count = 11;
                    _strikeLight.Fire(point + n * .34f, new Color(.59f, .85f, 1f), .69f, 1.14f, .034f);
                    break;
                case SurfaceType.Dirt:
                    _detailCount++;
                    EmitHitMist(mist, point, (n * .57f + flow + Vector3.up * .85f).normalized, 3,
                        new Color(.56f, .385f, .21f, .68f), new Color(.32f, .22f, .14f, .30f),
                        1.1f, 2.5f, .24f * Mathf.Sqrt(read), .48f);
                    return;
                case SurfaceType.Drywall:
                case SurfaceType.Concrete:
                    chips = _grit;
                    size = new Vector3(.062f, .073f, .112f);
                    count = 5;
                    break;
                default: return;
            }
            _detailCount++;
            // Deterministic fan, independent of the weapon's simulation RNG.
            Vector3 tangent = Vector3.Cross(n, Mathf.Abs(n.y) < .92f ? Vector3.up : Vector3.forward).normalized;
            Vector3 bitangent = Vector3.Cross(n, tangent);
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.4f + (Time.frameCount % 47) * .26f;
                Vector3 fan = tangent * Mathf.Cos(a) + bitangent * Mathf.Sin(a);
                float k = (i + .5f) / count;
                var p = new ParticleSystem.EmitParams {
                    position = point + n * .038f,
                    velocity = n * (1.2f + 2.3f * k) + fan * (1.12f + 1.45f * k)
                        + flow * 3.2f + Vector3.up * .93f,
                    startLifetime = .27f + k * .24f,
                    startSize3D = size * ((1.16f - k * .55f) * Mathf.Sqrt(read)),
                    rotation3D = fan * 160f
                };
                chips.Emit(p, 1);
            }
        }
    }
}
