using UnityEngine;

namespace TacOps.VFX
{
    public sealed partial class TacOpsVfxManager
    {
        // Separate from concrete dust. All hits share this world-space emitter and
        // its fixed budget, even when several pellets arrive in one network tick.
        private ParticleSystem _bloodVeil;
        private readonly Vector3[] _mistCenters = new Vector3[8];
        private readonly float[] _mistUntil = new float[8];
        private int _nextMist;
        private float _mistPhase;

        private void BuildBloodVeil()
        {
            const int size = 96;
            var mask = CreateTextureShell("Flesh aerosol", size);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                float x = (i % size + .5f) * (2f / size) - 1f;
                float y = (i / size + .5f) * (2f / size) - 1f;
                float folds = Mathf.PerlinNoise(7.3f + 2.4f * x, 5.7f + 2.4f * y);
                float wisps = Mathf.PerlinNoise(12f + 9f * x, 11f + 9f * y);
                float radius = Mathf.Sqrt(x * x + y * y);
                float density = 1f - SmoothStepEdge(.04f, .98f, radius + (.5f - folds) * .48f);
                float edge = 1f - SmoothStepEdge(.72f, 1f, radius);
                float alpha = density * edge * Mathf.Clamp01(.33f + .57f * folds + .49f * wisps);
                pixels[i] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            mask.SetPixels32(pixels);
            mask.Apply(false, true);
            _ownedAssets.Add(mask);

            var mat = CreateUrpParticleMaterial("Blood veil", _crimsonMistMat.shader, mask, false, Color.white);
            _bloodVeil = CreateConfiguredParticleSystem(_poolRoot, "Blood veil", mat, false,
                .24f, 3.2f, 0f, new Color(.42f, .017f, .026f, .68f));
            var main = _bloodVeil.main;
            main.startSize3D = true;
            main.maxParticles = 96;
            var sizeOverLife = _bloodVeil.sizeOverLifetime;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .48f), new Keyframe(.22f, 1f), new Keyframe(.69f, 1.28f), new Keyframe(1f, 0f)));
            var colorOverLife = _bloodVeil.colorOverLifetime;
            var tint = new Gradient();
            tint.SetKeys(new[] { new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(.55f, .57f, .62f), .78f) },
                new[] { new GradientAlphaKey(.95f, 0f), new GradientAlphaKey(1f, .16f),
                    new GradientAlphaKey(.46f, .51f), new GradientAlphaKey(0f, .88f) });
            colorOverLife.color = new ParticleSystem.MinMaxGradient(tint);
        }

        private void EmitBloodVeil(Vector3 point, Vector3 normal, bool head, bool lethal, bool primary)
        {
            var cam = ResolveMainCamera();
            if (!_bloodVeil || !cam) return;
            Vector3 eye = cam.transform.position - point;
            float range = eye.magnitude;
            if (range < .62f || Vector3.Dot(cam.transform.forward, eye) >= 0f) return;
            float now = Time.time;
            for (int i = 0; i < _mistUntil.Length; ++i)
                if (_mistUntil[i] > now && (_mistCenters[i] - point).sqrMagnitude < .18f) return;
            _mistCenters[_nextMist] = point;
            _mistUntil[_nextMist] = now + .032f;
            _nextMist = (_nextMist + 1) % _mistUntil.Length;

            // Scale gently with apparent distance. An optic or point-blank shot
            // should keep the target visible behind the short, asymmetric fan.
            float apparent = range * Mathf.Tan(.5f * Mathf.Deg2Rad * cam.fieldOfView);
            float scale = Mathf.Lerp(.52f, 1f, Mathf.InverseLerp(.45f, 4f, apparent))
                        + .46f * Mathf.InverseLerp(9f, 36f, apparent);
            scale *= (head ? 1.08f : 1f) * (lethal ? 1.12f : 1f) * (primary ? 1f : .82f);

            Vector3 axis = primary ? (normal + eye * (.58f / range)).normalized : normal;
            Vector3 across = Vector3.Cross(Mathf.Abs(axis.y) < .93f ? Vector3.up : Vector3.forward, axis).normalized;
            Vector3 lift = Vector3.Cross(axis, across);
            _mistPhase = Mathf.Repeat(_mistPhase + 2.4f, 2f * Mathf.PI);
            int count = primary ? (head || lethal ? 7 : 6) : 4;
            for (int i = 0; i < count; ++i)
            {
                float t = i / (count - 1f);
                float angle = _mistPhase + i * 2.4f;
                Vector3 radial = Mathf.Cos(angle) * across + Mathf.Sin(angle) * lift;
                float size = (.42f - .21f * t) * scale;
                var particle = new ParticleSystem.EmitParams
                {
                    position = point + axis * .048f + radial * (.046f * t * scale),
                    velocity = axis * (.72f + .68f * t) + radial * ((.21f + 1.75f * t) * scale)
                        + Vector3.up * (.34f * scale),
                    startSize3D = new Vector3(size, size * (.93f - .28f * t), size),
                    rotation = -angle * Mathf.Rad2Deg,
                    angularVelocity = Mathf.Sin(angle) * 84f,
                    startLifetime = .27f + .084f * t,
                    startColor = Color.Lerp(new Color(.49f, .015f, .021f, .77f),
                        new Color(.24f, .008f, .015f, .48f), t)
                };
                _bloodVeil.Emit(particle, 1);
            }
        }
    }
}
