using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TacOps.Contracts;
using TacOps.Weapons;

namespace TacOps.UI
{
    /// <summary>
    /// Isolated 3D weapon turntable studio for the Loadout Workshop.
    /// Renders any of the 10 firearms with live 3D attachments (Optic / Muzzle / Grip / Side rail)
    /// into a dedicated RenderTexture on Layer 7 (Viewmodel) with 3-point rim lighting,
    /// drag-to-orbit rotation, scroll zoom, and automatic bounds framing.
    /// Disables its camera whenever the Loadout screen is hidden (zero GPU cost outside Loadout).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsLoadoutPreviewStage : MonoBehaviour
    {
        private static readonly Vector3 IsolatedStudioOrigin = new Vector3(0f, -240f, 0f);

        private const int TextureWidth = 2048;
        private const int TextureHeight = 768;
        private const float DefaultHeroYaw = 77f;
        private const float DefaultHeroPitch = 9f;
        readonly Transform[] fittings = new Transform[4];
        Transform displayedMuzzleTip;

        private GameObject _stageRoot;
        private Transform _turntablePivot;
        private Transform _weaponHolder;
        private Camera _previewCamera;
        private RenderTexture _renderTexture;
        private GameObject _activeWeaponRoot;
        private Light[] _studioLights = Array.Empty<Light>();
        readonly WorkshopFinish finish = new WorkshopFinish();

        private WeaponId _currentWeaponId = WeaponId.None;
        private WeaponAttachmentConfig _currentConfig;
        private ReticleColorOption _currentReticle = ReticleColorOption.Crimson;

        private bool _stageVisible;
        private float _yawDeg = DefaultHeroYaw;
        private float _pitchDeg = DefaultHeroPitch;
        private float _targetYawDeg = DefaultHeroYaw;
        private float _targetPitchDeg = DefaultHeroPitch;
        private float _baseDistance = 1.15f;
        private float _zoomFactor = 1.0f;
        private float _targetZoomFactor = 1.0f;
        private bool framed;

        public RenderTexture PreviewTexture => _renderTexture;
        public bool HasActive3DModel => _activeWeaponRoot != null;
        public WeaponId CurrentWeaponId => _currentWeaponId;
        public WeaponAttachmentConfig CurrentConfig => _currentConfig;
        public ReticleColorOption CurrentReticle => _currentReticle;
        public int StudioLightCount => _studioLights != null ? _studioLights.Length : 0;

        public void EnsureInitialized()
        {
            if (_stageRoot != null && _renderTexture != null && _previewCamera != null)
            {
                return;
            }

            _renderTexture = new RenderTexture(TextureWidth, TextureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "RT_LoadoutPreview3D",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false
            };
            _renderTexture.Create();

            _stageRoot = new GameObject("TacOps_LoadoutPreviewStage3D");
            _stageRoot.transform.position = IsolatedStudioOrigin;
            _stageRoot.transform.rotation = Quaternion.identity;

            // Turntable pivot centered at origin of isolated studio
            GameObject pivotGo = new GameObject("TurntablePivot");
            pivotGo.transform.SetParent(_stageRoot.transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            _turntablePivot = pivotGo.transform;

            GameObject holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(_turntablePivot, false);
            holderGo.transform.localPosition = Vector3.zero;
            _weaponHolder = holderGo.transform;

            // Keep the display clear beneath long magazines at every zoom level.
            BuildStudioLights(_stageRoot.transform);

            // Dedicated isolated preview camera (URP Base camera rendering Viewmodel layer only)
            GameObject camGo = new GameObject("PreviewCamera", typeof(Camera));
            camGo.transform.SetParent(_stageRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.08f, _baseDistance);
            camGo.transform.LookAt(_stageRoot.transform.position, Vector3.up);

            _previewCamera = camGo.GetComponent<Camera>();
            _previewCamera.cullingMask = TacOpsLayers.ViewmodelMask;
            _previewCamera.clearFlags = CameraClearFlags.SolidColor;
            _previewCamera.backgroundColor = Color.clear;
            _previewCamera.fieldOfView = 18f;
            _previewCamera.nearClipPlane = 0.04f;
            _previewCamera.farClipPlane = 12f;
            _previewCamera.depth = -50f;
            _previewCamera.allowHDR = false;
            _previewCamera.allowMSAA = true;
            _previewCamera.targetTexture = _renderTexture;
            _previewCamera.enabled = false;

            UniversalAdditionalCameraData urpData = camGo.GetComponent<UniversalAdditionalCameraData>()
                ?? camGo.AddComponent<UniversalAdditionalCameraData>();
            urpData.renderType = CameraRenderType.Base;
            urpData.renderPostProcessing = false;
            urpData.requiresColorOption = CameraOverrideOption.Off;
            urpData.requiresDepthOption = CameraOverrideOption.Off;
            urpData.antialiasing = AntialiasingMode.None;

            TacOpsLayers.SetLayerRecursively(_stageRoot, TacOpsLayers.Viewmodel);
        }

        public void SetStageActive(bool active)
        {
            if (active)
            {
                EnsureInitialized();
            }

            _stageVisible = active;
            if (_previewCamera != null)
            {
                _previewCamera.enabled = active;
            }
            if (_stageRoot != null)
            {
                _stageRoot.SetActive(active);
                if (active && !framed && _activeWeaponRoot) FrameActiveWeaponBounds();
            }
        }

        public bool ShowWeapon(WeaponId weaponId, in WeaponAttachmentConfig config, ReticleColorOption reticleColor)
        {
            EnsureInitialized();

            bool weaponChanged = weaponId != _currentWeaponId || _activeWeaponRoot == null;
            if (!weaponChanged && _currentConfig.Optic == config.Optic && _currentConfig.Muzzle == config.Muzzle
                && _currentConfig.Underbarrel == config.Underbarrel && _currentConfig.SideRail == config.SideRail
                && reticleColor == _currentReticle) return true;
            _currentWeaponId = weaponId;
            _currentConfig = config;
            _currentReticle = reticleColor;

            if (weaponChanged)
            {
                DestroyActiveWeapon();
                GameObject template = ResolveWeaponTemplate(weaponId);
                if (template != null)
                {
                    _activeWeaponRoot = Instantiate(template, _weaponHolder, false);
                    _activeWeaponRoot.name = $"Preview_{weaponId}";
                    _activeWeaponRoot.SetActive(true);
                    _activeWeaponRoot.transform.localPosition = Vector3.zero;
                    _activeWeaponRoot.transform.localRotation = Quaternion.identity;
                    _activeWeaponRoot.transform.localScale = Vector3.one;
                    SanitizePreviewModel(_activeWeaponRoot);
                    SeatPreviewMuzzle(_activeWeaponRoot.transform);

                }

                _yawDeg=DefaultHeroYaw; _pitchDeg=DefaultHeroPitch; _zoomFactor=1f;
                _targetYawDeg = DefaultHeroYaw;
                _targetPitchDeg = DefaultHeroPitch;
                _targetZoomFactor = 1.0f;
            }

            if (_activeWeaponRoot == null)
            {
                return false;
            }

            // Apply live 3D attachments (Optic / Muzzle / Grip / Side rail) & reticle tint
            TacOpsLayers.SetLayerRecursively(_activeWeaponRoot, TacOpsLayers.Viewmodel);
            ProceduralWeaponRig.ApplyAttachmentsToPreviewModel(_activeWeaponRoot, weaponId, in config, reticleColor);
            SanitizePostAttachmentRenderers(_activeWeaponRoot);
            finish.Apply(_activeWeaponRoot);
            TacOpsLayers.SetLayerRecursively(_activeWeaponRoot, TacOpsLayers.Viewmodel);

            var receiver = _activeWeaponRoot.transform.Find("Receiver") ?? _activeWeaponRoot.transform;
            fittings[0] = receiver.Find("TacticalRail") ?? receiver.Find("OpticSightAnchor");
            fittings[1] = receiver.Find("MuzzleSocket");
            displayedMuzzleTip=null;
            if(fittings[1] && config.Muzzle!=MuzzleAttachment.Standard)
                foreach(var node in fittings[1].GetComponentsInChildren<Transform>())
                    if(node.name=="TacOps_MuzzleTip"){displayedMuzzleTip=node;break;}
            fittings[2] = receiver.Find("TacOps_Attach_Underbarrel") ?? receiver.Find("TacticalGrip");
            fittings[3] = receiver.Find("TacOps_Attach_SideRail") ?? receiver.Find("TacticalLaser");
            FrameActiveWeaponBounds();
            ApplyTurntableTransformImmediate();
            return true;
        }

        // The flash socket on some rifles sits beyond the baked barrel. On
        // this isolated display copy, seat accessories against the bare model
        // before installing anything. Never move the live firing socket.
        static void SeatPreviewMuzzle(Transform model)
        {
            var socket=model.Find("Receiver/MuzzleSocket");
            if(!socket)return;
            float tip=float.NegativeInfinity;
            foreach(var mesh in socket.parent.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(!mesh.name.StartsWith("Tactical_",StringComparison.Ordinal))continue;
                var toSocket=socket.worldToLocalMatrix*mesh.localToWorldMatrix;
                var b=mesh.localBounds;
                var e=b.extents;
                float depth=Mathf.Abs(toSocket.m20)*e.x+Mathf.Abs(toSocket.m21)*e.y+Mathf.Abs(toSocket.m22)*e.z;
                tip=Mathf.Max(tip,toSocket.MultiplyPoint3x4(b.center).z+depth);
            }
            if(tip<.001f && tip>-.085f)
                socket.position=socket.TransformPoint(Vector3.forward*(tip-.002f));
        }

        public void HandleDragDelta(Vector2 deltaPixels)
        {
            _targetYawDeg -= deltaPixels.x * 0.48f;
            _targetPitchDeg = Mathf.Clamp(_targetPitchDeg + deltaPixels.y * 0.34f, -26f, 30f);
        }

        public void HandleScrollZoom(float scrollDeltaY)
        {
            if (Mathf.Abs(scrollDeltaY) < 0.001f) return;
            _targetZoomFactor = Mathf.Clamp(_targetZoomFactor - scrollDeltaY * 0.08f, 0.76f, 1.32f);
        }

        public void ResetOrbitView()
        {
            _targetYawDeg = _yawDeg + Mathf.DeltaAngle(_yawDeg, DefaultHeroYaw);
            _targetPitchDeg = DefaultHeroPitch;
            _targetZoomFactor = 1.0f;
        }

        private void Update()
        {
            if (!_stageVisible || _turntablePivot == null || _previewCamera == null)
            {
                return;
            }

            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float smooth = 1f - Mathf.Exp(-11f * udt);
            _yawDeg = Mathf.Lerp(_yawDeg, _targetYawDeg, smooth);
            _pitchDeg = Mathf.Lerp(_pitchDeg, _targetPitchDeg, smooth);
            _zoomFactor = Mathf.Lerp(_zoomFactor, _targetZoomFactor, smooth);

            ApplyTurntableTransformImmediate();
        }

        private void ApplyTurntableTransformImmediate()
        {
            if (_turntablePivot != null)
            {
                _turntablePivot.localRotation = Quaternion.AngleAxis(_pitchDeg,Vector3.right) * Quaternion.AngleAxis(_yawDeg, Vector3.up);
            }
            if (_previewCamera != null && _stageRoot != null)
            {
                float dist = Mathf.Clamp(_baseDistance * _zoomFactor, .34f, 5.8f);
                _previewCamera.transform.localPosition = new Vector3(0f, 0f, dist);
                _previewCamera.transform.LookAt(_stageRoot.transform.position, Vector3.up);
            }
        }

        private void FrameActiveWeaponBounds()
        {
            if (_activeWeaponRoot == null || _weaponHolder == null)
            {
                return;
            }

            framed = false;
            _activeWeaponRoot.transform.localPosition = Vector3.zero;
            if (!TryComputeLocalMeshBounds(_weaponHolder, _activeWeaponRoot, out Bounds b))
            {
                _baseDistance = 1.05f;
                return;
            }

            // Center weapon mass right on turntable pivot
            _activeWeaponRoot.transform.localPosition = -b.center;

            float aspect = (float)TextureWidth / TextureHeight;
            float fovRad = (_previewCamera != null ? _previewCamera.fieldOfView : 30f) * Mathf.Deg2Rad;
            float tanHalfV = Mathf.Tan(fovRad * 0.5f);
            float tanHalfH = tanHalfV * aspect;

            // Reserve air above the rail and below extended magazines for the attachment pins.
            float distForWidth = Mathf.Max(b.extents.z,b.extents.x) / (tanHalfH * .674f);
            float distForHeight = b.extents.y / (tanHalfV * .53f);
            _baseDistance = Mathf.Clamp(Mathf.Max(distForWidth, distForHeight) + b.extents.x*.65f,.49f,4.3f);
            framed = true;
        }

        internal bool ProjectFitting(int slot,out Vector2 uv)
        {
            uv=Vector2.zero;
            var t=fittings[slot];
            if(!t || !_previewCamera || !framed)return false;
            var p=t.position;
            if(slot==0){
                bool low=_currentConfig.Optic==OpticAttachment.IronSights ||
                    (_currentConfig.Optic==OpticAttachment.Default && (_currentWeaponId is WeaponId.M1911 or WeaponId.HC50 or WeaponId.M870 or WeaponId.Chigurh));
                if(!low)p+=t.up*(_currentConfig.Magnified?.035f:.018f);
                else if(_currentWeaponId==WeaponId.M1911)p+=t.forward*.028f-t.up*.003f;
            }
            if(slot==1){
                if(displayedMuzzleTip)p=Vector3.Lerp(p,displayedMuzzleTip.position,.5f);
                else p-=t.forward*(_currentWeaponId==WeaponId.Chigurh?.045f:.008f);
            }
            var v=_previewCamera.WorldToViewportPoint(p);
            uv=new Vector2(v.x,1-v.y);
            return v.z>0 && v.x>.02f && v.x<.98f && v.y>.04f && v.y<.96f;
        }

        private void BuildStudioLights(Transform parent)
        {
            Light key = CreateStudioLight(parent, "KeyLight", new Vector3(-1.25f, 1.35f, 1.65f), new Color(0.90f, 0.95f, 1.00f, 1f), 6.2f, 8.5f);
            Light rimWarm = CreateStudioLight(parent, "RimLightAmber", new Vector3(1.55f, 0.85f, -1.35f), new Color(1.00f, 0.72f, 0.34f, 1f), 7.2f, 8.5f);
            Light fillCyan = CreateStudioLight(parent, "FillLightCyan", new Vector3(-1.35f, -0.45f, -1.10f), new Color(0.32f, 0.78f, 1.00f, 1f), 3.6f, 8.0f);
            Light topFill = CreateStudioLight(parent, "TopFill", new Vector3(0.35f, 1.60f, 0.35f), new Color(0.84f, 0.90f, 0.98f, 1f), 2.8f, 7.5f);
            _studioLights = new[] { key, rimWarm, fillCyan, topFill };
        }

        private static Light CreateStudioLight(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name, typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            Light l = go.GetComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.cullingMask = TacOpsLayers.ViewmodelMask;
            return l;
        }

        private static GameObject ResolveWeaponTemplate(WeaponId weaponId)
        {
            TacOpsWeaponController ctrl = TacOpsWeaponController.Instance ?? FindAnyObjectByType<TacOpsWeaponController>();
            if (ctrl != null)
            {
                GameObject tpl = ctrl.GetPickupVisualTemplate(weaponId);
                if (tpl != null) return tpl;
            }
            return null;
        }

        private static void SanitizePreviewModel(GameObject root)
        {
            if (root == null) return;

            foreach (Animator a in root.GetComponentsInChildren<Animator>(true)) if (a != null) Destroy(a);
            foreach (Animation a in root.GetComponentsInChildren<Animation>(true)) if (a != null) Destroy(a);
            foreach (Camera c in root.GetComponentsInChildren<Camera>(true)) if (c != null) Destroy(c);
            foreach (Light l in root.GetComponentsInChildren<Light>(true)) if (l != null) Destroy(l);
            foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true)) if (a != null) Destroy(a);
            foreach (AudioListener a in root.GetComponentsInChildren<AudioListener>(true)) if (a != null) Destroy(a);
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) if (c != null) Destroy(c);
            foreach (Rigidbody r in root.GetComponentsInChildren<Rigidbody>(true)) if (r != null) Destroy(r);
            foreach (ParticleSystem p in root.GetComponentsInChildren<ParticleSystem>(true)) if (p != null) Destroy(p);
            foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) Destroy(mb);

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform tf = transforms[i];
                if (tf == null || tf == root.transform) continue;
                if (IsPreviewExcludedNodeName(tf.name))
                {
                    tf.gameObject.SetActive(false);
                    Destroy(tf.gameObject);
                }
            }
        }

        private static void SanitizePostAttachmentRenderers(GameObject root)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
            }
        }

        private static bool IsPreviewExcludedNodeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("FPSArm", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Arms_Anchor", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Arms", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Glove", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Sleeve", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hand_", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hands", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Magazine_Extra", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Shell_Live", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Camera_Anim", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool BelongsToPreview(Transform t,Transform root)
        {
            while(t && t!=root) {
                if(!t.gameObject.activeSelf)return false;
                t=t.parent;
            }
            return t==root;
        }
        private static bool TryComputeLocalMeshBounds(Transform spaceRoot, GameObject modelRoot, out Bounds bounds)
        {
            bounds = default;
            bool hasAny = false;
            Matrix4x4 rootInv = spaceRoot.worldToLocalMatrix;

            MeshFilter[] filters = modelRoot.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeSelf || !BelongsToPreview(mf.transform,modelRoot.transform)) continue;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                EncapsulateTransformedBounds(ref bounds, ref hasAny, mf.sharedMesh.bounds, rootInv * mf.transform.localToWorldMatrix);
            }

            SkinnedMeshRenderer[] skinned = modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy) continue;
                EncapsulateTransformedBounds(ref bounds, ref hasAny, smr.localBounds, rootInv * smr.transform.localToWorldMatrix);
            }

            return hasAny && bounds.size.sqrMagnitude > 0.0001f;
        }

        private static void EncapsulateTransformedBounds(ref Bounds accum, ref bool hasAny, in Bounds localBounds, in Matrix4x4 matrix)
        {
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = matrix.MultiplyPoint3x4(new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz));
                        if (!hasAny)
                        {
                            accum = new Bounds(pt, Vector3.zero);
                            hasAny = true;
                        }
                        else
                        {
                            accum.Encapsulate(pt);
                        }
                    }
                }
            }
        }

        private void DestroyActiveWeapon()
        {
            if (_activeWeaponRoot != null)
            {
                Destroy(_activeWeaponRoot);
                _activeWeaponRoot = null;
            }
        }

        private void OnDestroy()
        {
            DestroyActiveWeapon();
            if (_previewCamera != null)
            {
                _previewCamera.targetTexture = null;
            }
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
            finish.Dispose();
            if (_stageRoot != null)
            {
                Destroy(_stageRoot);
                _stageRoot = null;
            }
        }
    }

    /// <summary>
    /// Pointer drag &amp; scroll-wheel handler attached to the 3D Loadout RawImage viewport.
    /// </summary>
    public sealed class TacOpsTurntableDragHandler : MonoBehaviour, IPointerDownHandler, IDragHandler, IScrollHandler
    {
        private TacOpsLoadoutPreviewStage _stage;
        private float _lastClickTime = -10f;

        public void Bind(TacOpsLoadoutPreviewStage stage)
        {
            _stage = stage;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_stage == null) return;
            float now = Time.unscaledTime;
            if (now - _lastClickTime < 0.30f)
            {
                _stage.ResetOrbitView();
                _lastClickTime = -10f;
            }
            else
            {
                _lastClickTime = now;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            _stage?.HandleDragDelta(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData)
        {
            _stage?.HandleScrollZoom(eventData.scrollDelta.y);
        }
    }
}
