using TacOps.Contracts;
using TacOps.Weapons;
using UnityEngine;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    public sealed partial class TacOpsHudController
    {
        static readonly Color PrecisionTint = RGB(0xFFCB62);
        EliminationCrest _killSkull;
        bool _precisionKill;
        bool _repeatKill;
        const float NormalLifetime = 1.50f, PrecisionLifetime = 1.72f, ReleaseTime = .20f;
        int _confirmationFrame = -1;

        void MountElimination(Transform parent)
        {
            if (_killPopRoot) return;
            _killPopRoot = Center(parent, "KillConfirmPopBadge", 82, 82);
            // The face uses local hinge coordinates. Scale the whole assembly,
            // keeping the centre and the scoped anchor independent of the effect.
            _killPopRoot.localScale = new Vector3(1.17f, 1.17f, 1);
            _killPopRoot.gameObject.layer = TacOpsLayers.UI;
            _killPopGroup = EnsureNonBlockingCanvasGroup(_killPopRoot.gameObject);
            _killPopGroup.alpha = 0;
            _killSkull = _killPopRoot.gameObject.AddComponent<EliminationCrest>();
            _killSkull.raycastTarget = false;
            _killSkull.Prepare();
        }

        void ClearElimination()
        {
            _killPopTimer = _killPopElapsed = 0;
            _confirmationFrame = -1;
            _repeatKill = false;
            if (_killPopGroup) _killPopGroup.alpha = 0;
        }

        void ConfirmElimination(bool headshot, WeaponId weapon)
        {
            EnsureKineticFeedbackElements();
            if (!_killSkull) return;

            // Multiple victims of one blast share a single lock, with precision taking priority.
            bool sameFrame = _confirmationFrame == Time.frameCount && _killPopTimer > 0;
            if (sameFrame && (_precisionKill || !headshot))
            {
                // One blast may advance multiple tiers without replaying the stroke.
                TickElimination(0);
                return;
            }
            if (!sameFrame)
                _repeatKill = _killPopTimer > .125f && _killPopElapsed >= .04f;

            _confirmationFrame = Time.frameCount;
            _precisionKill = headshot;

            // The death event can arrive after the bolt has already dropped ADS.
            // Resolve the anchor once, with the firing weapon as the source of truth.
            bool sniper = TacOpsWeaponPresets.GetCategory(weapon) == WeaponCategory.Sniper;
            float y = sniper || _scopeOverlayAlpha > .05f ? .19f : .34f;
            _killPopRoot.anchorMin = _killPopRoot.anchorMax = new Vector2(.5f, y);
            _killPopTimer = headshot ? PrecisionLifetime : NormalLifetime;
            _killPopElapsed = 0;
            TickElimination(0);
        }

        void TickElimination(float dt)
        {
            if (_killPopTimer <= 0 || !_killPopGroup || !_killSkull) return;
            _killPopElapsed += dt;
            _killPopTimer = Mathf.Max(0, _killPopTimer - dt);
            float fade = Mathf.SmoothStep(0, 1, 1 - _killPopTimer / ReleaseTime);
            _killPopGroup.alpha = 1 - fade;
            if (_killPopTimer>0) _killSkull.Relight(ResolveMainCamera(),dt);
            int tier = _lifeEliminations >= 5 ? 3 : _lifeEliminations >= 3 ? 2 : _lifeEliminations >= 2 ? 1 : 0;
            _killSkull.Present(_killPopElapsed, fade, _precisionKill, _repeatKill, tier);
        }
    }
}
