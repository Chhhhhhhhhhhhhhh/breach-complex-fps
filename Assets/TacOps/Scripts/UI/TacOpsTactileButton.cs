using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using TacOps.Contracts;

namespace TacOps.UI
{
    /// <summary>
    /// Adds snappy unscaled-time hover, focus, press, and selected visual states plus ITacOpsAudio UI feedback
    /// to any tactical button or selectable loadout card.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsTactileButton : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerClickHandler,
        ISelectHandler,
        IDeselectHandler
    {
        [Header("Visual Targets")]
        [SerializeField] private UnityEngine.UI.Image _background;
        [SerializeField] private UnityEngine.UI.Image _accentBar;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private RectTransform _scaleTarget;

        [Header("Style Palette")]
        [SerializeField] private Color _normalBg = new Color(0.118f, 0.153f, 0.196f, 0.90f);
        [SerializeField] private Color _hoverBg = new Color(0.204f, 0.271f, 0.349f, 0.96f);
        [SerializeField] private Color _pressedBg = new Color(0.086f, 0.114f, 0.153f, 0.98f);
        [SerializeField] private Color _selectedBg = new Color(0.235f, 0.188f, 0.082f, 0.96f);

        [SerializeField] private Color _normalAccent = new Color(0.384f, 0.518f, 0.667f, 0.85f);
        [SerializeField] private Color _hoverAccent = new Color(0.961f, 0.620f, 0.043f, 1.0f);
        [SerializeField] private Color _selectedAccent = new Color(0.961f, 0.620f, 0.043f, 1.0f);

        [SerializeField] private Color _normalLabel = new Color(0.910f, 0.929f, 0.949f, 1.0f);
        [SerializeField] private Color _hoverLabel = new Color(1.0f, 0.985f, 0.945f, 1.0f);
        [SerializeField] private Color _selectedLabel = new Color(0.961f, 0.620f, 0.043f, 1.0f);

        [Header("Motion & Audio")]
        [SerializeField] private float _hoverScale = 1.025f;
        [SerializeField] private float _pressedScale = 0.975f;
        [SerializeField] private float _transitionSpeed = 16f;
        [SerializeField] private SoundEventId _hoverSound = SoundEventId.UiHover;
        [SerializeField] private SoundEventId _clickSound = SoundEventId.UiClick;

        private UnityEngine.UI.Selectable _selectable;
        private bool _isHovered;
        private bool _isSelectedNav;
        private bool _isPressed;
        private bool _isActiveChoice;
        private float _currentScale = 1f;

        private void Awake()
        {
            _selectable = GetComponent<UnityEngine.UI.Selectable>();
            if (_scaleTarget == null)
            {
                _scaleTarget = transform as RectTransform;
            }
            ApplyImmediateState();
        }

        private void OnEnable()
        {
            _isHovered = false;
            _isPressed = false;
            _isSelectedNav = false;
            _currentScale = 1f;
            ApplyImmediateState();
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isPressed = false;
            _isSelectedNav = false;
            if (_scaleTarget != null)
            {
                _scaleTarget.localScale = Vector3.one;
            }
        }

        public void Configure(
            UnityEngine.UI.Image background,
            UnityEngine.UI.Image accentBar,
            TMP_Text label,
            bool isPrimaryEmphasis = false,
            SoundEventId clickSound = SoundEventId.UiClick)
        {
            _background = background;
            _accentBar = accentBar;
            _label = label;
            _scaleTarget = transform as RectTransform;
            _clickSound = clickSound;

            if (isPrimaryEmphasis)
            {
                _normalBg = new Color(0.220f, 0.165f, 0.068f, 0.95f);
                _hoverBg = new Color(0.365f, 0.255f, 0.075f, 0.98f);
                _pressedBg = new Color(0.165f, 0.120f, 0.045f, 1.0f);
                _selectedBg = new Color(0.365f, 0.255f, 0.075f, 0.98f);
                _normalAccent = TacOpsPalette.AccentAmber;
                _hoverAccent = new Color(1.0f, 0.780f, 0.280f, 1.0f);
                _selectedAccent = TacOpsPalette.AccentAmber;
                _normalLabel = new Color(1.0f, 0.965f, 0.895f, 1.0f);
                _hoverLabel = new Color(1.0f, 1.0f, 1.0f, 1.0f);
                _selectedLabel = TacOpsPalette.AccentAmber;
            }
            else
            {
                _normalBg = new Color(0.118f, 0.153f, 0.196f, 0.90f);
                _hoverBg = new Color(0.204f, 0.271f, 0.349f, 0.96f);
                _pressedBg = new Color(0.086f, 0.114f, 0.153f, 0.98f);
                _selectedBg = new Color(0.235f, 0.188f, 0.082f, 0.96f);
                _normalAccent = new Color(0.384f, 0.518f, 0.667f, 0.85f);
                _hoverAccent = TacOpsPalette.AccentAmber;
                _selectedAccent = TacOpsPalette.AccentAmber;
                _normalLabel = TacOpsPalette.HudTextPrimary;
                _hoverLabel = new Color(1.0f, 0.985f, 0.945f, 1.0f);
                _selectedLabel = TacOpsPalette.AccentAmber;
            }

            ApplyImmediateState();
        }

        public void SetActiveChoice(bool active)
        {
            _isActiveChoice = active;
            ApplyImmediateState();
        }

        public void SetClickSound(SoundEventId sound)
        {
            _clickSound = sound;
        }

        private bool IsInteractable()
        {
            return _selectable == null || _selectable.IsInteractable();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float t = 1f - Mathf.Exp(-_transitionSpeed * dt);

            bool interactable = IsInteractable();
            bool highlighted = interactable && (_isHovered || _isSelectedNav);

            float targetScale = 1f;
            if (interactable)
            {
                if (_isPressed) targetScale = _pressedScale;
                else if (highlighted) targetScale = _hoverScale;
            }

            _currentScale = Mathf.Lerp(_currentScale, targetScale, t);
            if (_scaleTarget != null)
            {
                _scaleTarget.localScale = new Vector3(_currentScale, _currentScale, 1f);
            }

            ResolveTargetColors(interactable, highlighted, out Color bg, out Color accent, out Color txt);

            if (_background != null)
            {
                _background.color = Color.Lerp(_background.color, bg, t);
            }
            if (_accentBar != null)
            {
                _accentBar.color = Color.Lerp(_accentBar.color, accent, t);
            }
            if (_label != null)
            {
                _label.color = Color.Lerp(_label.color, txt, t);
            }
        }

        private void ApplyImmediateState()
        {
            bool interactable = IsInteractable();
            bool highlighted = interactable && (_isHovered || _isSelectedNav);
            ResolveTargetColors(interactable, highlighted, out Color bg, out Color accent, out Color txt);

            if (_background != null) _background.color = bg;
            if (_accentBar != null) _accentBar.color = accent;
            if (_label != null) _label.color = txt;
            if (_scaleTarget != null) _scaleTarget.localScale = Vector3.one;
        }

        private void ResolveTargetColors(bool interactable, bool highlighted, out Color bg, out Color accent, out Color txt)
        {
            if (!interactable)
            {
                bg = new Color(_normalBg.r, _normalBg.g, _normalBg.b, _normalBg.a * 0.45f);
                accent = new Color(_normalAccent.r, _normalAccent.g, _normalAccent.b, 0.3f);
                txt = new Color(TacOpsPalette.HudTextMuted.r, TacOpsPalette.HudTextMuted.g, TacOpsPalette.HudTextMuted.b, 0.55f);
                return;
            }

            if (_isPressed)
            {
                bg = _pressedBg;
                accent = _hoverAccent;
                txt = _hoverLabel;
            }
            else if (highlighted)
            {
                bg = _isActiveChoice ? Color.Lerp(_selectedBg, _hoverBg, 0.35f) : _hoverBg;
                accent = _hoverAccent;
                txt = _hoverLabel;
            }
            else if (_isActiveChoice)
            {
                bg = _selectedBg;
                accent = _selectedAccent;
                txt = _selectedLabel;
            }
            else
            {
                bg = _normalBg;
                accent = _normalAccent;
                txt = _normalLabel;
            }
            bool primary = name == "BtnLoadoutDeploy" || name == "BtnApplySettings" || name == "BtnAarRedeploy";
            bool hot = highlighted || _isActiveChoice;
            if(primary) {
                bg = _isPressed ? EncoreUI.Aqua : highlighted ? EncoreUI.Frost : EncoreUI.Gold;
                txt = accent = EncoreUI.Ink;
            } else {
                bg = _isPressed ? EncoreUI.RGB(0x384D49) : hot ? EncoreUI.RGB(0x354034) : EncoreDesign.Slate;
                accent = hot ? EncoreUI.Gold : Color.clear;
                txt = hot ? EncoreUI.Gold : EncoreUI.Frost;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            if (!_isHovered)
            {
                _isHovered = true;
                PlayUiSfx(_hoverSound, 0.7f);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            _isPressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            PlayUiSfx(_clickSound, 1.0f);
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!IsInteractable()) return;
            if (!_isSelectedNav)
            {
                _isSelectedNav = true;
                if (!_isHovered)
                {
                    PlayUiSfx(_hoverSound, 0.65f);
                }
            }
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelectedNav = false;
        }

        private static void PlayUiSfx(SoundEventId id, float volume)
        {
            if (id == SoundEventId.None) return;
            TacOpsServices.Audio?.PlayUI(id, volume);
        }
    }
}
