using System;
using UnityEngine.UI;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::Jotunn.Managers;
    using global::System.Linq;

    public partial class Plugin
    {
        private static void SetRect(GameObject element, Rect rect)
        {
            RectTransform rt = element.GetComponent<RectTransform>();
            if (rt == null)
            {
                return;
            }

            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(rect.x, -rect.y);
            rt.sizeDelta = new Vector2(rect.width, rect.height);
        }

        private static GameObject AddContainer(Transform parent, Rect rect, bool background = true)
        {
            GameObject go = new GameObject("Economy_Group", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            SetRect(go, rect);
            if (background)
            {
                Image image = go.AddComponent<Image>();
                image.color = NativeRowColor;
                image.raycastTarget = false;
            }
            return go;
        }

        private static GameObject AddMainPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect);
            group.GetComponent<Image>().color = NativePanelColor;
            return group;
        }

        private static GameObject AddOutlinedPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect, false);
            Sprite sprite = GUIManager.Instance.GetSprite("panel_border_128");
            if (sprite != null && sprite.border.sqrMagnitude > 0f)
            {
                Image border = group.AddComponent<Image>();
                border.sprite = sprite;
                border.type = Image.Type.Sliced;
                border.fillCenter = false;
                border.color = Color.white;
                border.raycastTarget = false;
                Image highlight = AddContainer(group.transform, new Rect(0, 0, rect.width, rect.height), false).AddComponent<Image>();
                highlight.sprite = sprite;
                highlight.type = Image.Type.Sliced;
                highlight.fillCenter = false;
                highlight.color = NativeWithAlpha(Color.white, .65f);
                highlight.raycastTarget = false;
                return group;
            }

            const float stroke = NativeBorderWidth;
            Color gold = NativeGoldBorder;
            AddFill(group.transform, new Rect(0, 0, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, rect.height - stroke, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, stroke, stroke, rect.height - 2f * stroke), gold);
            AddFill(group.transform, new Rect(rect.width - stroke, stroke, stroke, rect.height - 2f * stroke), gold);
            return group;
        }

        private static Font _cachedNativeHeadingFont;
        private static bool _nativeHeadingResolved;
        private static Font NativeHeadingFont()
        {
            if (!_nativeHeadingResolved)
            {
                _nativeHeadingResolved = true;
                foreach (Font font in Resources.FindObjectsOfTypeAll<Font>())
                {

                    if (font != null && font.name.IndexOf("Norsebold", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _cachedNativeHeadingFont = font;
                        break;
                    }
                }
            }
            return _cachedNativeHeadingFont != null ? _cachedNativeHeadingFont : GUIManager.Instance.AveriaSerifBold;
        }

        private static Text AddText(Transform parent, Rect rect, string value, int size = 16,
            bool heading = false, Color? tint = null, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            GameObject go = GUIManager.Instance.CreateText(value ?? "", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                heading ? NativeHeadingFont() : GUIManager.Instance.AveriaSerif,
                size, tint ?? Color.white, true, Color.black, rect.width, rect.height, false);
            SetRect(go, rect);
            Text text = go.GetComponent<Text>();
            ConfigureTextLayout(text, size, alignment);
            return text;
        }

        private static void ConfigureTextLayout(Text text, int size, TextAnchor alignment)
        {
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(12, size - 2);
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
        }

        private static Image AddIcon(Transform parent, Rect rect, string prefabName)
        {
            if (ObjectDB.instance == null || string.IsNullOrEmpty(prefabName))
            {
                return null;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            Sprite sprite = drop?.m_itemData?.GetIcon();
            if (sprite == null)
            {

                return null;
            }

            return AddSprite(parent, rect, sprite);
        }

        private static Image AddSprite(Transform parent, Rect rect, Sprite sprite)
        {
            Image image = AddContainer(parent, rect, false).AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform AddFill(Transform parent, Rect rect, Color color)
        {
            GameObject go = AddContainer(parent, rect, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return go.GetComponent<RectTransform>();
        }

        // Creates a dialog and blocks input on the merchant page behind it.
        private Transform AddModal(Transform root, string title, Rect rect, bool leftAlignedTitle = false)
        {
            float rootWidth = _nativeRoot != null ? _nativeRoot.GetComponent<RectTransform>().sizeDelta.x : 880f;
            float rootHeight = _nativeRoot != null ? _nativeRoot.GetComponent<RectTransform>().sizeDelta.y : 670f;
            Transform parent = root;
            rect.y = (rootHeight - rect.height) / 2f - 10f;
            if (!IsMailbox)
            {
                GameObject shade = AddContainer(root, new Rect((860f - rootWidth) / 2f, -10, rootWidth, rootHeight), false);
                Image overlay = shade.AddComponent<Image>();
                overlay.color = NativeModalShade;
                overlay.raycastTarget = true; // Prevent interaction with the underlying merchant controls.
                parent = shade.transform;
                rect.x -= (860f - rootWidth) / 2f;
                rect.y += 10f;
            }
            GameObject panel = GUIManager.Instance.CreateWoodpanel(parent,
                new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                rect.width, rect.height, false);
            panel.name = "Economy_Modal";
            SetRect(panel, rect);
            AddText(panel.transform, new Rect(20, 9, rect.width - (leftAlignedTitle ? 280f : 40f), 49), title, 25, true,
                NativeHeadingColor, leftAlignedTitle ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            if (!leftAlignedTitle)
            {
                AddDivider(panel.transform, 22, 53, rect.width - 44);
            }

            return panel.transform;
        }

        private const float NativeDialogBottomPadding = 27f;
        private const float NativeDialogButtonHeight = 40f;
        private const float NativeDialogContentGap = 14f;
        private const float NativeDialogFooterHeight = NativeDialogBottomPadding + NativeDialogButtonHeight + NativeDialogContentGap;

        private Button NativeDialogSingleAction(Transform modal, float width, float height, Action action, string label = "Confirm")
        {
            const float buttonWidth = 240f;
            return AddPrimaryButton(modal, new Rect((width - buttonWidth) / 2f,
                height - NativeDialogBottomPadding - NativeDialogButtonHeight, buttonWidth, NativeDialogButtonHeight), label, action);
        }

        private Button NativeDialogActions(Transform modal, float width, float height, Action cancel, Action execute,
            bool enabled = true, string confirm = "Confirm")
        {
            float buttonWidth = (width - 60f) / 2f;
            float buttonY = height - NativeDialogBottomPadding - NativeDialogButtonHeight;
            AddButton(modal, new Rect(20, buttonY, buttonWidth, NativeDialogButtonHeight), "Cancel", cancel);
            return AddPrimaryButton(modal, new Rect(40 + buttonWidth, buttonY, buttonWidth, NativeDialogButtonHeight), confirm, execute, enabled);
        }
    }
}

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static Transform AddItemRow(Transform parent, Rect rect, string prefab,
            string name, string quantity, bool fulfilled = false,
            float leftPadding = 7f, float rightPadding = 9f, bool grand = false)
        {
            Transform row = AddContainer(parent, rect).transform;
            float iconSize = Mathf.Min(31f, rect.height - 4f);
            AddIcon(row, new Rect(leftPadding, (rect.height - iconSize) / 2f, iconSize, iconSize), prefab);
            Color tint = grand ? NativeProgressColor : fulfilled ? NativeDisabledText : Color.white;
            bool narrow = rect.width < 330f;
            float quantityWidth = narrow ? 110f : 136f;
            float quantityX = rect.width - quantityWidth - rightPadding;
            float nameX = leftPadding + 40f;
            Text nameText = AddText(row, new Rect(nameX, 0, Mathf.Max(1f, quantityX - nameX - (narrow ? 5f : 3f)), rect.height), name, narrow ? 16 : 17,
                false, tint);
            if (fulfilled)
            {
                NativeStrikeText(nameText);
            }

            if (!string.IsNullOrEmpty(quantity))
            {
                Text quantityText = AddText(row, new Rect(quantityX, 0, quantityWidth, rect.height), quantity, narrow ? 16 : 17,
                    false, tint, TextAnchor.MiddleRight);
                if (fulfilled)
                {
                    NativeStrikeText(quantityText);
                }
            }
            return row;
        }

        private const float NativeUpgradeLeftPadding = 12f;
        private const float NativeUpgradeRightPadding = 20f;

        private void AddBenefitRow(Transform parent, float x, float y, float width, string label, string value, string tooltip = null)
        {
            const float height = 32f, labelGap = 10f, valueSpacing = 72f, slack = 4f;
            int size = width >= ConfirmationRowWidth ? 17 : 16;
            Transform row = AddContainer(parent, new Rect(x, y, width, height)).transform;
            float right = width - NativeUpgradeRightPadding;
            if (!string.IsNullOrEmpty(tooltip))
            {
                const float infoSize = 18f, gap = 8f;
                Button info = NativeInfoButton(row, new Rect(right - infoSize, (height - infoSize) / 2f, infoSize, infoSize));
                if (info != null)
                {
                    ScrollRect scroll = parent.GetComponentInParent<ScrollRect>();
                    Transform panel = scroll != null ? scroll.transform.parent : parent;
                    NativeFallbackTooltip(info.gameObject, panel, new Rect(0, 0, 320, 42), tooltip, info.transform as RectTransform);
                }
                right -= infoSize + gap;
            }

            float labelEnd = right;
            if (!string.IsNullOrEmpty(value))
            {
                int arrow = value.IndexOf("→", StringComparison.Ordinal);
                string result = arrow < 0 ? value : value.Substring(arrow + 1).Trim();
                Text next = AddText(row, new Rect(0, 0, width, height), result, size, false,
                    Color.white, TextAnchor.MiddleRight);
                float nextWidth = NativeBenefitTextWidth(next);
                float nextLeft = right - nextWidth;
                SetRect(next.gameObject, new Rect(nextLeft - slack, 0, nextWidth + slack, height));
                labelEnd = nextLeft - labelGap;

                if (arrow >= 0)
                {
                    // Align values to fixed edges and centre the arrow between columns.
                    float currentRight = right - valueSpacing;
                    Text current = AddText(row, new Rect(0, 0, width, height), value.Substring(0, arrow).Trim(),
                        size, false, NativeOldValueColor, TextAnchor.MiddleRight);
                    float currentWidth = NativeBenefitTextWidth(current);
                    float currentLeft = currentRight - currentWidth;
                    SetRect(current.gameObject, new Rect(currentLeft - slack, 0, currentWidth + slack, height));
                    Text change = AddText(row, new Rect(0, 0, width, height), "→", size, false,
                        Color.white, TextAnchor.MiddleCenter);
                    float arrowWidth = NativeBenefitTextWidth(change) + slack;
                    float arrowCenter = (currentRight + nextLeft) * .5f;
                    SetRect(change.gameObject, new Rect(arrowCenter - arrowWidth * .5f, 0, arrowWidth, height));
                    labelEnd = currentLeft - labelGap;
                }
            }

            Text heading = AddText(row, new Rect(NativeUpgradeLeftPadding, 0,
                Mathf.Max(1f, labelEnd - NativeUpgradeLeftPadding), height), label, size);
            heading.horizontalOverflow = HorizontalWrapMode.Overflow;
            heading.resizeTextForBestFit = false;
            while (heading.fontSize > heading.resizeTextMinSize && heading.preferredWidth > heading.rectTransform.rect.width)
            {
                heading.fontSize--;
            }
        }

        private static float NativeBenefitTextWidth(Text text)
        {
            text.resizeTextForBestFit = false;
            text.fontSize = text.resizeTextMaxSize;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return Mathf.Ceil(text.preferredWidth);
        }

        // Unity Text has no TMP strikethrough support, so draw over the glyphs.
        private static void NativeStrikeText(Text label)
        {
            var go = AddContainer(label.transform, new Rect(0, 0, 0, 0), false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = label.rectTransform.pivot;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var strike = go.AddComponent<NativeStrikethrough>();
            strike.Label = label;
            strike.color = label.color;
            strike.raycastTarget = false;
            strike.SetVerticesDirty();
        }
    }

    internal sealed class NativeStrikethrough : MaskableGraphic
    {
        internal Text Label;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Label == null || Label.font == null || string.IsNullOrEmpty(Label.text))
            {
                return;
            }

            var generator = Label.cachedTextGenerator;
            generator.Populate(Label.text, Label.GetGenerationSettings(Label.rectTransform.rect.size));
            var verts = generator.verts;
            var lines = generator.lines;
            int glyphCount = verts.Count / 4;
            if (glyphCount == 0 || lines.Count == 0 || Label.pixelsPerUnit <= 0f)
            {
                return;
            }

            float scale = 1f / Label.pixelsPerUnit;
            Vector2 first = (Vector2)verts[0].position * scale;
            Vector2 rounding = Label.PixelAdjustPoint(first) - first;

            for (int line = 0; line < lines.Count; line++)
            {
                int start = Mathf.Clamp(lines[line].startCharIdx, 0, glyphCount);
                int end = line + 1 < lines.Count
                    ? Mathf.Clamp(lines[line + 1].startCharIdx, start, glyphCount) : glyphCount;
                float left = float.PositiveInfinity, bottom = float.PositiveInfinity;
                float right = float.NegativeInfinity, top = float.NegativeInfinity;
                for (int glyph = start; glyph < end; glyph++)
                {
                    float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity;
                    float xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector2 v = (Vector2)verts[glyph * 4 + corner].position * scale + rounding;
                        xMin = Mathf.Min(xMin, v.x);
                        xMax = Mathf.Max(xMax, v.x);
                        yMin = Mathf.Min(yMin, v.y);
                        yMax = Mathf.Max(yMax, v.y);
                    }
                    // Skip whitespace and the final empty glyph quad.
                    if (xMax - xMin < .01f || yMax - yMin < .01f)
                    {
                        continue;
                    }

                    left = Mathf.Min(left, xMin);
                    right = Mathf.Max(right, xMax);
                    bottom = Mathf.Min(bottom, yMin);
                    top = Mathf.Max(top, yMax);
                }
                if (!(right > left && top > bottom))
                {
                    continue;
                }

                float y = Mathf.Lerp(bottom, top, .53f);
                const float halfThickness = .75f;
                int index = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, y - halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(left, y + halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(right, y + halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(right, y - halfThickness), color, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
        }
    }
}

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
