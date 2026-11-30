using System;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private enum ButtonKind
        {
            Normal, Increase, Decrease
        }

        private static void SetNativeButtonState(Button button, bool enabled, ButtonKind kind = ButtonKind.Normal, bool force = false)
        {
            if (button == null || (!force && button.interactable == enabled))
                return;
            button.interactable = enabled;
            foreach (Graphic graphic in button.GetComponentsInChildren<Graphic>(true))
            {
                if (!(graphic is Text) && !(graphic is TMPro.TMP_Text))
                    continue;
                graphic.color = !enabled ? NativeDisabledText :
                    kind == ButtonKind.Decrease ? NativeNegativeColor :
                    kind == ButtonKind.Increase ? NativePositiveColor : NativeButtonText;
            }
        }

        /// <summary>
        /// Creates a native-styled button with optional repeat and rebuild behaviour.
        /// </summary>
        private Button AddButton(Transform parent, Rect rect, string caption, Action handler, bool enabled = true, bool rebuild = true, ButtonKind kind = ButtonKind.Normal)
        {
            GameObject go = GUIManager.Instance.CreateButton(caption ?? "", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                rect.width, rect.height);
            SetRect(go, rect);
            Button button = go.GetComponent<Button>();
            if (button == null)
                return null;
            // CreateButton already applies Jötunn's ValheimButtonColorBlock. Keep its native background transitions; caption colours are deliberate.
            SetNativeButtonState(button, enabled, kind, force: true);
            bool stepRepeat = kind != ButtonKind.Normal;
            if (stepRepeat)
            {
                NativeTrimStepperBorder(button, rect);
            }
            if (handler != null && !GalleryActive)
            {
                if (stepRepeat && !rebuild)
                {
                    var repeat = go.AddComponent<NativeRepeatButton>();
                    repeat.Button = button;
                    repeat.Action = handler;
                    button.onClick.AddListener(repeat.Click);
                }
                else
                    button.onClick.AddListener(() =>
                {
                    handler();
                    if (rebuild)
                        _nativeDirty = true;
                });
            }
            return button;
        }

        private static void NativeTrimStepperBorder(Button button, Rect rect)
        {
            if (!(button.targetGraphic is Image original) || original.sprite == null)
                return;
            const float crop = 5f;
            GameObject clip = AddContainer(button.transform, new Rect(0, 0, rect.width, rect.height), false);
            clip.transform.SetAsFirstSibling();
            clip.AddComponent<RectMask2D>();
            Image face = AddContainer(clip.transform, new Rect(-crop, -crop, rect.width + 2f * crop, rect.height + 2f * crop), false).AddComponent<Image>();
            face.sprite = original.sprite;
            face.type = original.type;
            face.material = original.material;
            face.color = original.color;
            face.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            face.canvasRenderer.SetColor(original.canvasRenderer.GetColor());
            original.enabled = false;
            button.targetGraphic = face;
        }

        private Button NativeInfoButton(Transform parent, Rect rect)
        {
            Button button = AddButton(parent, rect, "", null);
            if (button == null)
                return null;
            Graphic original = button.targetGraphic;
            if (original != null)
                original.enabled = false;
            button.transition = Selectable.Transition.None;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            var disc = (NativeTierDiscGraphic)NativeTierDisc(button.transform, new Rect(0, 0, rect.width, rect.height), NativeInactiveTierColor, true);
            disc.Track = Color.Lerp(NativeProgressTrack, NativeInactiveTierColor, .22f);
            disc.FaceInner = Color.Lerp(NativeInactiveTierColor, Color.white, .14f);
            disc.FaceOuter = Color.Lerp(NativeInactiveTierColor, NativeProgressTrack, .15f);
            disc.raycastTarget = true;
            button.targetGraphic = disc;

            Text caption = AddText(button.transform, new Rect(0, 0, rect.width, rect.height), "i", 15,
                false, NativeButtonText, TextAnchor.MiddleCenter);
            caption.fontStyle = FontStyle.Italic;
            caption.raycastTarget = false;

            var visual = button.gameObject.AddComponent<NativeInfoButtonVisual>();
            visual.Button = button;
            visual.Face = disc;
            visual.Caption = caption;
            return button;
        }

        private Button AddPrimaryButton(Transform parent, Rect rect, string caption, Action handler, bool enabled = true, bool pulseCaption = false)
        {
            Button button = AddButton(parent, rect, caption, handler, enabled);
            if (button == null)
                return null;
            if (enabled)
                foreach (Graphic graphic in button.GetComponentsInChildren<Graphic>(true))
                {
                    if (!(graphic is Text) && !(graphic is TMPro.TMP_Text))
                        continue;
                    graphic.color = NativeHeadingColor;
                    if (!pulseCaption)
                        continue;
                    var pulse = graphic.gameObject.AddComponent<NativePulseGraphic>();
                    pulse.Target = graphic;
                    pulse.BaseColor = NativeHeadingColor;
                    pulse.PulseColor = Color.white;
                    pulse.Speed = 1f / 1.4f; // 1.4 seconds for a full colour cycle.
                }
            return button;
        }

        private static Sprite _refreshSprite;
        private static Sprite _journalSprite;
        private static Sprite _mailSprite;

        private static Sprite NativeSprite(string name, ref Sprite cached)
        {
            if (cached == null)
                cached = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sprite => sprite != null && sprite.name == name);
            return cached;
        }

        // Use the existing Valheim refresh sprite, with a text fallback if it is not loaded.
        private Button NativeResetButton(Transform parent, Rect rect, Action reset, bool enabled = true, bool rebuild = true, bool refresh = false)
        {
            Sprite sprite = NativeSprite("refresh_icon", ref _refreshSprite);
            string label = refresh ? "Refresh" : "Reset";
            string fallback = refresh ? "↻" : label;
            Button button = AddButton(parent, rect, sprite == null ? fallback : "", reset, enabled, rebuild);
            if (button != null && sprite != null)
            {
                float size = Mathf.Min(8f, Mathf.Min(rect.width, rect.height) - 20f);
                Image icon = AddContainer(button.transform, new Rect((rect.width - size) / 2f, (rect.height - size) / 2f, size, size), false).AddComponent<Image>();
                icon.sprite = sprite;
                icon.color = NativeResetTint;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
            if (button != null)
                NativeHoverLabel(button, rect, label);
            return button;
        }

        private static void NativeHoverLabel(Button button, Rect rect, string caption)
        {
            if (button == null || TryNativeTooltip(button.gameObject, caption))
                return;
            float width = 120f;
            float x = Mathf.Clamp(rect.x + (rect.width - width) / 2f, 0f, Mathf.Max(0f, ((RectTransform)button.transform.parent).rect.width - width));
            NativeFallbackTooltip(button.gameObject, button.transform.parent, new Rect(x,
                rect.y + (rect.y < 50f ? rect.height + 3f : -27f), width, 24), caption);
        }

        private static bool ShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    }

    internal sealed class NativeRepeatButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal Button Button;
        internal Action Action;
        private bool _held, _repeated;
        private float _next;
        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || Button == null || !Button.interactable)
                return;
            _held = true;
            _repeated = false;
            _next = Time.unscaledTime + .35f;
        }
        public void OnPointerUp(PointerEventData data)
        {
            _held = false;
        }
        public void OnPointerExit(PointerEventData data)
        {
            _held = false;
        }
        private void OnDisable()
        {
            _held = false;
            _repeated = false;
        }
        private void Update()
        {
            if (!_held)
                return;
            if (!Input.GetMouseButton(0) || Button == null || !Button.interactable)
            {
                _held = false;
                return;
            }
            if (Time.unscaledTime < _next)
                return;
            _repeated = true;
            _next = Time.unscaledTime + .075f;
            Action?.Invoke();
        }
        internal void Click()
        {
            if (!_repeated)
                Action?.Invoke();
            _repeated = false;
        }
    }

    public sealed class NativePulseGraphic : MonoBehaviour
    {
        public Graphic Target;
        public Color BaseColor = Color.white;
        public Color PulseColor = Color.white;
        public float Speed = 1.6f;

        private void Update()
        {
            if (Target == null)
                return;
            float t = (Mathf.Sin(Time.unscaledTime * Speed * Mathf.PI * 2f) + 1f) * 0.5f;
            Target.color = Color.Lerp(BaseColor, PulseColor, t);
        }
    }

    internal sealed class NativeInfoButtonVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Button Button;
        internal NativeTierDiscGraphic Face;
        internal Text Caption;

        private static readonly Color FaceIdle = new Color(.31f, .25f, .17f, 1f);
        private static readonly Color FaceHover = new Color(.96f, .71f, .30f, 1f);
        private static readonly Color TrackColor = new Color(.16f, .14f, .12f, 1f);
        private static readonly Color RimIdle = new Color(.76f, .61f, .29f, 1f);
        private static readonly Color RimHover = new Color(.94f, .72f, .32f, 1f);
        private static readonly Color TextIdle = new Color(.88f, .85f, .78f, 1f);
        private static readonly Color TextHover = Color.white;

        private void Apply(bool hover)
        {
            if (Face != null)
            {
                Color face = hover ? FaceHover : FaceIdle;
                Face.color = face;
                Face.Track = Color.Lerp(TrackColor, face, .16f);
                Face.Rim = hover ? RimHover : RimIdle;
                Face.FaceInner = Color.Lerp(face, Color.white, hover ? .20f : .14f);
                Face.FaceOuter = Color.Lerp(face, TrackColor, hover ? .22f : .15f);
                Face.SetVerticesDirty();
            }
            if (Caption != null)
                Caption.color = hover ? TextHover : TextIdle;
        }

        public void OnPointerEnter(PointerEventData eventData) => Apply(true);
        public void OnPointerExit(PointerEventData eventData) => Apply(false);
        private void OnDisable() => Apply(false);
        private void Start() => Apply(false);
    }
}
