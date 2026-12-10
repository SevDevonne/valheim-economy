using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal sealed class NativeSliderSegment
        {
            internal RectTransform Clip;
            internal Image Artwork;
            internal float Height;
            internal bool Textured;

            internal void Set(float start, float width, Color tint)
            {
                SetRect(Clip.gameObject, new Rect(start, 0, width, Height));
                Clip.gameObject.SetActive(width > 0f && tint.a > 0f);
                if (Textured)
                {
                    Vector2 pos = Artwork.rectTransform.anchoredPosition;
                    pos.x = -6f - start;
                    Artwork.rectTransform.anchoredPosition = pos;
                }
                else
                {
                    SetRect(Artwork.gameObject, new Rect(0, 0, width, Height));
                }

                Artwork.color = tint;
            }
        }

        private static NativeSliderSegment NativeShadedSliderSegment(Transform parent,
                    float trackWidth, float trackHeight, Image source, Sprite shade)
        {
            const float inset = 6f, artworkHeight = 43f;
            Transform clip = AddContainer(parent, new Rect(0, 0, trackWidth, trackHeight), false).transform;
            bool textured = source != null && shade != null;
            Image image;
            if (textured)
            {
                clip.gameObject.AddComponent<RectMask2D>();
                float scaleY = trackHeight / (artworkHeight - 2f * inset);
                image = AddContainer(clip, new Rect(-inset, -inset * scaleY,
                    trackWidth + 2f * inset, artworkHeight), false).AddComponent<Image>();
                image.sprite = shade;
                image.type = source.type;
                image.fillCenter = source.fillCenter;
                image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
                image.preserveAspect = false;
                image.rectTransform.localScale = new Vector3(1f, scaleY, 1f);
            }
            else
            {
                image = AddImage(clip, new Rect(0, 0, trackWidth, trackHeight), Color.white);
            }

            image.raycastTarget = false;
            return new NativeSliderSegment
            {
                Clip = clip.GetComponent<RectTransform>(),
                Artwork = image,
                Height = trackHeight,
                Textured = textured
            };
        }

        internal sealed class NativeContributionSlider
        {
            internal Slider Slider;
            internal NativeSliderSegment Base;
            internal NativeSliderSegment Change;
            internal int Minimum, Maximum, Cap;
            internal float TrackWidth, TravelInset;
            internal float Position(int value) => TravelInset + (TrackWidth - 2f * TravelInset) *
                Mathf.Clamp01((value - (float)Minimum) / (Maximum - (float)Minimum));

            // Colour reaches the rim even though the thumb centre stops short.
            private float FillPosition(int value)
            {
                if (value <= Minimum)
                {
                    return 0f;
                }

                if (value >= Maximum)
                {

                    return TrackWidth;
                }

                return Position(value);
            }

            internal void Set(int amount)
            {
                int value = Mathf.Clamp(amount, Minimum, Cap);
                Slider.SetValueWithoutNotify(value);
                float zero = FillPosition(0);
                Base.Set(0, zero, NativeProgressColor);
                float end = FillPosition(value);
                float start = Mathf.Min(zero, end);
                float finish = Mathf.Max(zero, end);
                Color tint = Math.Sign(value) switch
                {
                    -1 => NativeSliderWithdrawal,
                    1 => NativeSliderAddition,
                    _ => Color.clear
                };

                Change.Set(start, finish - start, tint);
            }
        }

        internal static NativeContributionSlider NativeBoundedSlider(Transform parent, Rect rect, int min, int maximum,
            int cap, int amount, bool complete, Func<int, string> caption, Transform tooltipParent, Image artwork, bool preview)
        {
            GameObject root = AddContainer(parent, rect, false);
            Image hit = root.AddComponent<Image>();
            hit.color = NativeHitArea;
            Slider slider = root.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = true;
            slider.minValue = min;
            int visualMax = Math.Max(maximum, min + 1);
            slider.maxValue = visualMax;
            slider.interactable = !preview && cap > min;
            var navigation = slider.navigation;
            navigation.mode = Navigation.Mode.None;
            slider.navigation = navigation;

            const float outerHeight = 14f, frameInset = 2f;
            const float trackInset = frameInset;
            const float trackHeight = outerHeight - 2f * frameInset;
            const float handleSize = NativeTierIndicatorSize;
            const float inset = 1f;
            float outerY = (rect.height - outerHeight) / 2f;
            NativeRounded(root.transform, new Rect(0, outerY, rect.width, outerHeight), NativeProgressTrack);
            Transform track = AddContainer(root.transform, new Rect(trackInset, outerY + frameInset,
                rect.width - 2f * trackInset, trackHeight), false).transform;
            var trackSurface = track.gameObject.AddComponent<NativeRoundedSurface>();
            trackSurface.Radius = 2f;
            trackSurface.color = NativeSliderUnavailable;
            trackSurface.raycastTarget = false;
            track.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var control = new NativeContributionSlider
            {
                Slider = slider,
                Minimum = min,
                Maximum = visualMax,
                Cap = cap,
                TrackWidth = rect.width - 2f * trackInset,
                TravelInset = inset
            };
            float availableEnd = cap >= maximum ? control.TrackWidth : control.Position(cap);
            Sprite shade = artwork != null ? NativeAmberProgressSprite(artwork.overrideSprite ?? artwork.sprite, neutral: true) : null;
            if (shade != null)
            {
                NativeShadedSliderSegment(track, control.TrackWidth, trackHeight, artwork, shade)
                    .Set(0, control.TrackWidth, NativeSliderUnavailable);
            }

            if (cap > min || complete)
            {
                NativeShadedSliderSegment(track, control.TrackWidth, trackHeight, artwork, shade)
                    .Set(0, cap > min ? availableEnd : control.TrackWidth, NativeSliderAvailable);
            }

            control.Base = NativeShadedSliderSegment(track, control.TrackWidth, trackHeight, artwork, shade);
            control.Change = NativeShadedSliderSegment(track, control.TrackWidth, trackHeight, artwork, shade);
            if (cap < maximum)
            {
                AddFill(track, new Rect(availableEnd - 1f, 0, 2f, trackHeight), NativeOldValueColor);
            }

            Transform travel = AddContainer(root.transform, new Rect(frameInset + inset, (rect.height - handleSize) / 2f, rect.width - 2f * (frameInset + inset), handleSize), false).transform;
            RectTransform handle = AddContainer(travel, new Rect(0, 0, handleSize, handleSize), false).GetComponent<RectTransform>();
            // Zero vertical sizeDelta keeps the handle at its intended height.
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = new Vector2(0f, 1f);
            handle.pivot = new Vector2(.5f, .5f);
            handle.sizeDelta = new Vector2(handleSize, 0f);
            handle.anchoredPosition = Vector2.zero;
            var face = NativeTierDisc(handle, new Rect(0, 0, handleSize, handleSize), NativeActiveTierColor, false);
            slider.handleRect = handle;
            slider.targetGraphic = hit;
            control.Set(amount);

            if (!preview && cap > min && tooltipParent != null)
            {
                const float tipWidth = 128f, tipHeight = 21f;
                GameObject tip = AddContainer(tooltipParent, new Rect(0, 0, tipWidth, tipHeight), false);
                var background = tip.AddComponent<NativeRoundedSurface>();
                background.Radius = 5f;
                background.Feather = .75f;
                background.color = NativeTooltipColor;
                background.raycastTarget = false;
                Text text = AddText(tip.transform, new Rect(3, 0, tipWidth - 6, tipHeight), "", 16, false, Color.white, TextAnchor.MiddleCenter);
                text.resizeTextForBestFit = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                tip.SetActive(false);
                var feedback = root.AddComponent<NativeSliderFeedback>();
                feedback.Slider = slider;
                feedback.Face = face;
                feedback.Tip = tip.GetComponent<RectTransform>();
                feedback.Caption = text;
                feedback.FormatCaption = caption;
                feedback.Idle = NativeProgressTrack;
                feedback.Pressed = NativeGoldBorder;
            }
            return control;
        }
    }
    internal sealed class NativeSliderFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler
    {
        internal Slider Slider;
        internal NativeTierDiscGraphic Face;
        internal RectTransform Tip;
        internal Text Caption;
        internal Func<int, string> FormatCaption;
        internal Color Idle, Pressed;
        private bool _held;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || Slider == null || !Slider.interactable)
            {
                return;
            }

            _held = true;
            Tip.SetAsLastSibling();
            Tip.gameObject.SetActive(true);
            Refresh();
        }
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_held && eventData.button == PointerEventData.InputButton.Left && Slider != null && Slider.interactable)
            {
                SetRim(Pressed);
            }
        }

        public void OnEndDrag(PointerEventData eventData) => Clear();
        public void OnPointerUp(PointerEventData eventData) => Clear();
        private void OnDisable() => Clear();
        private void OnDestroy()
        {
            if (Tip != null)
            {
                Destroy(Tip.gameObject);
            }
        }
        private void LateUpdate()
        {
            if (!_held)
            {
                return;
            }

            if (!Input.GetMouseButton(0) || Slider == null || !Slider.interactable)
            {
                Clear();
                return;
            }
            Refresh();
        }
        private void Refresh()
        {
            if (Tip == null || Slider == null || Slider.handleRect == null)
            {
                return;
            }

            Caption.text = FormatCaption(Mathf.RoundToInt(Slider.value));
            Tip.sizeDelta = new Vector2(Mathf.Ceil(Caption.preferredWidth) + 12f, Tip.sizeDelta.y);
            Caption.rectTransform.sizeDelta = new Vector2(Tip.sizeDelta.x - 6f, Tip.sizeDelta.y);
            RectTransform parent = Tip.parent as RectTransform;
            Vector3 point = parent.InverseTransformPoint(Slider.handleRect.TransformPoint(Slider.handleRect.rect.center));
            float x = Mathf.Clamp(point.x - parent.rect.xMin - Tip.rect.width / 2f, 0f, parent.rect.width - Tip.rect.width);
            Tip.anchoredPosition = new Vector2(x, point.y - parent.rect.yMax + Tip.rect.height + 12f);
        }
        private void SetRim(Color color)
        {
            if (Face == null)
            {
                return;
            }

            Face.Rim = color;
            Face.SetVerticesDirty();
        }
        private void Clear()
        {
            _held = false;
            SetRim(Idle);
            if (Tip != null)
            {

                Tip.gameObject.SetActive(false);
            }
        }
    }
}