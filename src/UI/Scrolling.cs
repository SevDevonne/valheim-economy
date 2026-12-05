using UnityEngine;
using UnityEngine.UI;
namespace ValeriusYAMM
{
    using global::Jotunn.Managers;
    using global::UnityEngine.EventSystems;

    public partial class Plugin
    {
        private const string CommodityScrollId = "commodity_list";

        private enum ScrollStyle
        {
            Default, Shop, Contributions, Ranking, CommodityList
        }

        // Creates a scroll area that remembers its position.
        private Transform AddScroll(Transform parent, Rect rect, float contentHeight, string id,
            bool backgroundVisible = true, ScrollStyle style = ScrollStyle.Default)
        {
            GameObject host = AddContainer(parent, rect, false);
            host.name = "Economy_Scroll_" + id;
            Image background = host.AddComponent<Image>();
            background.color = backgroundVisible ? NativeScrollBackground : Color.clear;
            background.raycastTarget = true;
            host.AddComponent<RectMask2D>();
            var wheel = host.AddComponent<NativeListScroll>();
            switch (style)
            {
                case ScrollStyle.Shop:
                    wheel.WheelStep = ShopRowPitch;
                    break;
                case ScrollStyle.Contributions:
                    wheel.WheelStep = ContributionStride;
                    break;
                case ScrollStyle.Ranking:
                    wheel.WheelStep = 35f;
                    break;
                case ScrollStyle.CommodityList:
                    wheel.WheelStep = 26f;
                    break;
                default:
                    wheel.WheelStep = 36f;
                    break;
            }
            wheel.SnapToChildRows = style == ScrollStyle.Shop;
            wheel.MaximumSpeed = style == ScrollStyle.Ranking || style == ScrollStyle.CommodityList ? 20f : 6f;
            ScrollRect scroll = wheel;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 85f;
            scroll.inertia = false;
            GameObject content = AddContainer(host.transform,
                new Rect(0, 0, rect.width - 8f, Mathf.Max(rect.height, contentHeight)), false);
            scroll.content = content.GetComponent<RectTransform>();
            scroll.viewport = host.GetComponent<RectTransform>();
            GameObject track = AddContainer(host.transform, new Rect(rect.width - 9, 0, 9, rect.height), false);
            Image trackImage = track.AddComponent<Image>();
            GameObject slide = AddContainer(track.transform, new Rect(0, 0, 9, rect.height), false);
            RectTransform slideRect = slide.GetComponent<RectTransform>();
            slideRect.anchorMin = Vector2.zero;
            slideRect.anchorMax = Vector2.one;
            slideRect.offsetMin = slideRect.offsetMax = Vector2.zero;
            Image grip = slide.AddComponent<Image>();
            Scrollbar bar = track.AddComponent<Scrollbar>();
            bar.handleRect = slideRect;
            bar.targetGraphic = grip;
            bar.direction = Scrollbar.Direction.BottomToTop;
            // Style only the scrollbar to preserve viewport styling and scroll speed.
            GUIManager.Instance.ApplyScrollbarStyle(bar);
            SetRect(track, new Rect(rect.width - 9, 0, 9, rect.height));
            trackImage.sprite = null;
            trackImage.type = Image.Type.Simple;
            trackImage.color = NativeScrollbarTrack;
            grip.type = Image.Type.Sliced;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            if (style != ScrollStyle.CommodityList)
            {
                if (_nativeScrollPositions.TryGetValue(id, out float position))
                {
                    scroll.verticalNormalizedPosition = position;
                }

                scroll.onValueChanged.AddListener(_ => _nativeScrollPositions[id] = scroll.verticalNormalizedPosition);
            }
            return content.transform;
        }
    }

    internal sealed class NativeListScroll : ScrollRect
    {
        internal const float RowHeight = 26f;
        internal float WheelStep { get; set; } = RowHeight;
        internal bool SnapToChildRows
        {
            get; set;
        }
        internal float MaximumSpeed { get; set; } = 6f;

        private float SnapOffset(float goal, float range)
        {
            if (!SnapToChildRows)
            {

                return Mathf.Clamp(Mathf.Round(goal / WheelStep) * WheelStep, 0f, range);
            }

            float nearest = 0f;
            float distance = Mathf.Abs(goal);
            if (Mathf.Abs(range - goal) < distance)
            {
                nearest = range;
                distance = Mathf.Abs(range - goal);
            }
            for (int i = 0; i < content.childCount; i++)
            {
                var row = content.GetChild(i) as RectTransform;
                if (row == null || !row.gameObject.activeSelf)
                {
                    continue;
                }

                float offset = Mathf.Clamp(-row.anchoredPosition.y - 4f, 0f, range);
                float error = Mathf.Abs(goal - offset);
                if (error < distance)
                {
                    nearest = offset;
                    distance = error;
                }
            }
            return nearest;
        }
        private const float BurstWindow = .20f;
        private const float SettleDelay = .18f;
        private float _lastWheel = -10f, _speed = 1f, _direction, _target, _lastApplied, _lastRange;
        private bool _wheelActive;
        private float Range => content == null || viewport == null ? 0f :
            Mathf.Max(0f, content.rect.height - viewport.rect.height);
        private float Offset(float range) => (1f - verticalNormalizedPosition) * range;

        internal void CancelWheel()
        {
            _wheelActive = false;
            _lastWheel = -10f;
            _speed = 1f;
            StopMovement();
        }

        public override void OnBeginDrag(PointerEventData eventData)
        {
            CancelWheel();
            base.OnBeginDrag(eventData);
        }

        public override void OnScroll(PointerEventData eventData)
        {
            if (!IsActive() || content == null || viewport == null)
            {
                return;
            }

            float delta = eventData.scrollDelta.y;
            float range = Range;
            if (range <= 0f || Mathf.Approximately(delta, 0f))
            {
                return;
            }

            float now = Time.unscaledTime;
            float direction = Mathf.Sign(delta);
            float current = Offset(range);
            if (_wheelActive && (Mathf.Abs(range - _lastRange) > .1f || Mathf.Abs(current - _lastApplied) > .25f))
            {
                CancelWheel();
            }

            bool burst = now - _lastWheel <= BurstWindow && direction == _direction;
            float acceleration = MaximumSpeed > 6f ? 2.5f : .85f;
            _speed = burst ? Mathf.Min(MaximumSpeed, _speed + acceleration) : 1f;
            if (!_wheelActive || !burst)
            {
                _target = current;
            }

            _target = Mathf.Clamp(_target - direction * WheelStep * Mathf.Min(MaximumSpeed,
                _speed * Mathf.Clamp(Mathf.Abs(delta), 1f, MaximumSpeed)), 0f, range);
            _lastRange = range;
            _lastApplied = current;
            _lastWheel = now;
            _direction = direction;
            _wheelActive = true;
            StopMovement();
            eventData.Use();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (!_wheelActive || !IsActive())
            {
                return;
            }

            float range = Range;
            if (range <= 0f)
            {
                CancelWheel();
                return;
            }
            float current = Offset(range);
            // Manual scrolling and external updates override wheel animation.
            if (Mathf.Abs(range - _lastRange) > .1f || Mathf.Abs(current - _lastApplied) > .25f)
            {
                CancelWheel();
                return;
            }
            bool settled = Time.unscaledTime - _lastWheel >= SettleDelay;
            float goal = _target;
            if (settled && goal > 0f && goal < range)
            {
                goal = SnapOffset(goal, range);
            }

            float next = Mathf.Lerp(current, goal, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            if (Mathf.Abs(next - goal) < .1f)
            {
                next = goal;
            }

            verticalNormalizedPosition = 1f - next / range;
            _lastApplied = Offset(range);
            if (settled && next == goal)
            {

                _wheelActive = false;
            }
        }
    }
}
