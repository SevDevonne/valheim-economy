using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private Action _shopkeeperEquipmentGridTick;
        private const float EquipmentPanelX = 608f;
        private const float EquipmentCellPitch = 56f;
        private const int EquipmentColumns = 8;
        private const int EquipmentMinimumColumns = 3;
        private const float EquipmentPanelWidth = EquipmentColumns * EquipmentCellPitch + 26f;
        private const int EquipmentVisibleRows = 5;
        private const float EquipmentHeaderHeight = 26f;
        private const float EquipmentPanelHeight = EquipmentHeaderHeight + EquipmentVisibleRows * EquipmentCellPitch;
        private static readonly System.Reflection.FieldInfo BuildPieceButton = AccessTools.Field(typeof(BuildUi), "m_pieceButtonPrefab");

        // Clone only the native slot prefab, never the live InventoryGrid or its
        // inventory/event bindings. All transfers are routed through ShopkeeperEquipment.
        private void MountShopkeeperEquipmentGrid(Transform root, ShopkeeperInteraction merchant,
            ShopkeeperEquipment.Draft draft, Text feedback, Action preview, Action<float> resize)
        {
            var panel = NativeUI.CreatePanel(root, new Rect(EquipmentPanelX, 57, EquipmentPanelWidth, EquipmentPanelHeight), false);
            ScrollView scroll = null;
            int inventoryFingerprint = 0;
            float nextRefresh = 0f;
            ItemDrop.ItemData blockedItem = null;
            Action rebuild = null;
            rebuild = () =>
            {
                float position = scroll == null ? 1f : scroll.verticalNormalizedPosition;
                for (int i = panel.transform.childCount - 1; i >= 0; --i)
                {
                    var child = panel.transform.GetChild(i).gameObject;
                    child.SetActive(false);
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
                scroll = null;

                var player = Player.m_localPlayer;
                var inventory = player?.GetInventory();
                inventoryFingerprint = EquipmentInventoryFingerprint(inventory);
                var template = InventoryGui.instance?.m_playerGrid?.m_elementPrefab;
                if (inventory == null || template == null || template.GetComponent<InventoryElement>() == null)
                {
                    resize(EquipmentPanelWidth);
                    NativeUI.SetRect(panel, new Rect(EquipmentPanelX, 57, EquipmentPanelWidth, EquipmentPanelHeight));
                    NativeUI.CreateText(panel.transform, "Inventory unavailable.", new Rect(0, 0, EquipmentPanelWidth, 35), 18);
                    return;
                }

                const int columns = EquipmentColumns;
                float pitch = EquipmentCellPitch;
                var items = draft.Items(inventory).ToArray();
                float panelWidth = Mathf.Clamp(items.Length, EquipmentMinimumColumns, columns) * pitch + 26f;
                resize(panelWidth);
                NativeUI.SetRect(panel, new Rect(EquipmentPanelX, 57, panelWidth, EquipmentPanelHeight));
                NativeUI.CreateText(panel.transform, "Inventory", new Rect(0, 0, panelWidth, EquipmentHeaderHeight), 18);
                int rows = (items.Length + columns - 1) / columns;
                const float y = EquipmentHeaderHeight;
                float viewHeight = EquipmentPanelHeight - y;
                scroll = CreateScrollView(panel.transform, new Rect(0, y, panelWidth, viewHeight),
                    Mathf.Max(viewHeight, rows * pitch), false, wheelStep: pitch);

                var buildUi = Hud.instance?.m_buildUi;
                var hammerButton = buildUi == null ? null : (BuildPieceButton?.GetValue(buildUi) as GameObject)?.GetComponent<Button>();
                for (int i = 0; i < items.Length; ++i)
                {
                    var selected = items[i];
                    CreateShopkeeperSlot(scroll.content, template, selected, draft.Selected(selected),
                        new Rect(i % columns * pitch, i / columns * pitch, pitch - 4f, pitch - 4f), hammerButton,
                        () =>
                        {
                            if (_shopkeeper != merchant || !merchant.InRange(Player.m_localPlayer)) return;
                            if (!draft.TryToggle(selected, Player.m_localPlayer?.GetInventory(), out string error))
                            {
                                blockedItem = selected;
                                feedback.text = error;
                                return;
                            }
                            blockedItem = null;
                            feedback.text = "";
                            if (_merchantPreviewGear != null)
                            {
                                ApplyPreviewEquipment(draft);
                                preview();
                            }
                            rebuild();
                        });
                }
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(position);
            };
            rebuild();
            _shopkeeperEquipmentGridTick = () =>
            {
                if (panel == null || !panel.activeInHierarchy || _shopkeeper != merchant || !merchant.Valid ||
                    Time.unscaledTime < nextRefresh) return;
                nextRefresh = Time.unscaledTime + .35f;
                var inventory = Player.m_localPlayer?.GetInventory();
                if (EquipmentInventoryFingerprint(inventory) != inventoryFingerprint)
                {
                    if (blockedItem != null && draft.TryToggle(blockedItem, inventory, out _, apply: false))
                    { blockedItem = null; if (feedback.text == InventorySpaceMessage) feedback.text = ""; }
                    rebuild();
                }
            };
        }

        private static int EquipmentInventoryFingerprint(Inventory inventory)
        {
            if (inventory == null) return 0;
            unchecked
            {
                int hash = inventory.GetWidth() * 397 ^ inventory.GetHeight();
                foreach (var item in inventory.GetAllItems())
                {
                    hash = hash * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item);
                    hash = hash * 31 + item.m_gridPos.GetHashCode();
                    hash = hash * 31 + item.m_stack;
                    hash = hash * 31 + (item.m_equipped ? 1 : 0);
                    hash = hash * 31 + item.m_quality;
                    hash = hash * 31 + item.m_variant;
                    hash = hash * 31 + item.m_durability.GetHashCode();
                }
                return hash;
            }
        }

        // The hammer uses a Button selection state rather than inventory's blue
        // equipment/selection overlays. Apply that appearance as a persistent
        // normal state so several equipped items can remain highlighted at once.
        private static void ApplyHammerSelection(InventoryElement element, Button hammerButton)
        {
            var target = element.m_button.targetGraphic as Image;
            var source = hammerButton == null ? null : hammerButton.targetGraphic as Image;
            if (target == null || target == element.m_icon || target == element.m_equiped ||
                target.transform.IsChildOf(element.m_selected.transform) || source == null)
            {
                // Fallback if a different UI prefab has no usable background.
                var overlay = new GameObject("EquipmentSelection", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)overlay.transform;
                rect.SetParent(element.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                // Keep the highlight above the empty slot background but below
                // the item icon and all the item labels.
                Transform iconLayer = element.m_icon.transform;
                while (iconLayer.parent != null && iconLayer.parent != element.transform)
                    iconLayer = iconLayer.parent;
                if (iconLayer.parent == element.transform) rect.SetSiblingIndex(iconLayer.GetSiblingIndex());
                else rect.SetAsFirstSibling();
                var image = overlay.GetComponent<Image>();
                image.color = new Color(.72f, .72f, .72f, .35f);
                image.raycastTarget = false;
                return;
            }

            var colors = hammerButton.colors;
            bool useSelection = colors.selectedColor != colors.normalColor;
            Color selected = useSelection ? colors.selectedColor : colors.highlightedColor;
            target.sprite = source.sprite;
            target.overrideSprite = null;
            target.type = source.type;
            target.color = source.color;
            target.material = source.material;
            target.preserveAspect = source.preserveAspect;
            target.fillCenter = source.fillCenter;
            if (hammerButton.transition == Selectable.Transition.SpriteSwap)
            {
                var sprites = hammerButton.spriteState;
                target.overrideSprite = sprites.selectedSprite ?? sprites.highlightedSprite ?? source.sprite;
                element.m_button.transition = Selectable.Transition.None;
            }
            else
            {
                // Unity multiplies the target image by its ColorBlock tint.
                colors.normalColor = colors.highlightedColor = colors.selectedColor = colors.pressedColor = selected;
                element.m_button.transition = Selectable.Transition.ColorTint;
                element.m_button.colors = colors;
                target.CrossFadeColor(selected * colors.colorMultiplier, 0f, true, true);
            }
        }

        private static void CreateShopkeeperSlot(Transform parent, GameObject template,
            ItemDrop.ItemData item, bool equipped, Rect bounds, Button hammerButton, Action click)
        {
            var go = UnityEngine.Object.Instantiate(template, parent, false);
            var element = go.GetComponent<InventoryElement>();
            // Preserve the original child geometry and scale the entire native slot.
            var rect = go.GetComponent<RectTransform>();
            float width = Mathf.Max(1f, rect.rect.width);
            float height = Mathf.Max(1f, rect.rect.height);
            float scale = Mathf.Min(bounds.width / width, bounds.height / height);
            NativeUI.SetRect(go, new Rect(bounds.x + (bounds.width - width * scale) * .5f,
                bounds.y + (bounds.height - height * scale) * .5f, width, height));
            rect.localScale = new Vector3(scale, scale, 1f);

            element.Initialize(0, 0);
            element.m_used = item != null;
            element.m_canBeDroppedOn = false;
            element.m_selected.SetActive(false);
            element.m_dropFocus.color = Color.clear;
            element.m_queued.enabled = false;
            element.m_noteleport.enabled = false;
            element.m_food.enabled = false;
            element.m_icon.enabled = item != null;
            element.m_equiped.enabled = false;
            element.m_quality.enabled = item != null && item.m_shared.m_maxQuality > 1;
            element.m_amount.enabled = item != null && item.m_shared.m_maxStackSize > 1;
            bool worn = item != null && item.m_shared.m_useDurability && item.m_durability < item.GetMaxDurability();
            element.m_durability.gameObject.SetActive(worn);
            var binding = go.transform.Find("binding");
            if (binding != null) binding.gameObject.SetActive(false);

            if (item != null)
            {
                element.m_icon.sprite = item.GetIcon();
                element.m_icon.color = Color.white;
                if (element.m_quality.enabled) element.m_quality.text = item.m_quality.ToString();
                element.m_amount.text = item.m_stack + "/" + item.m_shared.m_maxStackSize;
                if (worn)
                {
                    element.m_durability.SetValue(item.GetDurabilityPercentage());
                    element.m_durability.ResetColor();
                }
                element.m_tooltip.enabled = true;
                element.m_tooltip.Set(item.m_shared.m_name, item.GetTooltip(), rect);
                if (equipped) ApplyHammerSelection(element, hammerButton);
            }
            else element.m_tooltip.enabled = false;

            // Vanilla InventoryGrid wires this handler to its own item actions.
            // Our clone has only a Shopkeeper click callback and never drag/drop.
            element.m_button.onClick = new Button.ButtonClickedEvent();
            var input = go.GetComponentInChildren<UIInputHandler>(true);
            if (input != null)
            {
                input.m_onLeftClick = null;
                if (click != null) input.m_onLeftClick = _ => click();
                input.m_onLeftDown = null;
                input.m_onLeftUp = null;
                input.m_onRightDown = null;
                // The cloned slot has no live InventoryGrid to manage its hover state.
                // Route hover to the native tooltip, without the inventory's item actions.
                input.m_onPointerEnter = null;
                if (item != null) input.m_onPointerEnter = _ =>
                {
                    element.m_tooltip.Set(item.m_shared.m_name, item.GetTooltip(), rect);
                    element.m_tooltip.OnHoverStart(input.gameObject);
                };
                input.m_onPointerExit = _ => UITooltip.HideTooltip();
            }
            else if (click != null) element.m_button.onClick.AddListener(() => click());

            var drag = go.GetComponentInChildren<UIDragHandler>(true);
            if (drag != null) drag.enabled = false;
            go.SetActive(true);
        }
    }
}
