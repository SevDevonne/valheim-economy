using System;
using System.Linq;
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
        private const float EquipmentPanelWidth = 474f;
        private const float EquipmentCellPitch = 56f;
        private const int EquipmentVisibleRows = 5;
        private const float EquipmentHeaderHeight = 26f;
        private const float EquipmentPanelHeight = EquipmentHeaderHeight + EquipmentVisibleRows * EquipmentCellPitch;

        // Clone only the native slot prefab, never the live InventoryGrid or its
        // inventory/event bindings. All transfers are routed through ShopkeeperEquipment.
        private void MountShopkeeperEquipmentGrid(Transform root, ShopkeeperInteraction merchant,
            ShopkeeperEquipment.Draft draft, Text feedback, Action preview)
        {
            var panel = NativeUI.CreatePanel(root, new Rect(EquipmentPanelX, 57, EquipmentPanelWidth, EquipmentPanelHeight), false);
            ScrollView scroll = null;
            int inventoryFingerprint = 0;
            float nextRefresh = 0f;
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
                    NativeUI.CreateText(panel.transform, "Inventory unavailable.", new Rect(0, 0, EquipmentPanelWidth, 35), 18);
                    return;
                }

                NativeUI.CreateText(panel.transform, "Inventory", new Rect(0, 0, EquipmentPanelWidth, EquipmentHeaderHeight), 18);
                const int columns = 8;
                float pitch = EquipmentCellPitch;
                var items = draft.Items(inventory).ToArray();
                int rows = (items.Length + columns - 1) / columns;
                const float y = EquipmentHeaderHeight;
                float viewHeight = EquipmentPanelHeight - y;
                scroll = CreateScrollView(panel.transform, new Rect(0, y, EquipmentPanelWidth, viewHeight),
                    Mathf.Max(viewHeight, rows * pitch), false, wheelStep: pitch);

                for (int i = 0; i < items.Length; ++i)
                {
                    var selected = items[i];
                    CreateShopkeeperSlot(scroll.content, template, selected, draft.Selected(selected),
                        new Rect(i % columns * pitch, i / columns * pitch, pitch - 4f, pitch - 4f),
                        () =>
                        {
                            if (_shopkeeper != merchant || !merchant.InRange(Player.m_localPlayer)) return;
                            draft.Toggle(selected);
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
                if (EquipmentInventoryFingerprint(Player.m_localPlayer?.GetInventory()) != inventoryFingerprint)
                    rebuild();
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
                    hash = hash * 31 + item.m_quality;
                    hash = hash * 31 + item.m_variant;
                    hash = hash * 31 + item.m_durability.GetHashCode();
                }
                return hash;
            }
        }

        private static void CreateShopkeeperSlot(Transform parent, GameObject template,
            ItemDrop.ItemData item, bool equipped, Rect bounds, Action click)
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
            element.m_equiped.enabled = item != null && equipped;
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
                element.m_quality.text = item.m_quality.ToString();
                element.m_amount.text = item.m_stack + "/" + item.m_shared.m_maxStackSize;
                if (worn)
                {
                    element.m_durability.SetValue(item.GetDurabilityPercentage());
                    element.m_durability.ResetColor();
                }
                element.m_tooltip.Set(item.m_shared.m_name, item.GetTooltip() +
                    (equipped ? "\n\nClick to unequip." : "\n\nClick to equip."), null);
                if (equipped)
                {
                    element.m_selected.SetActive(true);
                    var colors = element.m_button.colors;
                    colors.normalColor = new Color(.64f, 1f, .72f, 1f);
                    element.m_button.colors = colors;
                }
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
                input.m_onPointerEnter = null;
            }
            else if (click != null) element.m_button.onClick.AddListener(() => click());

            var drag = go.GetComponentInChildren<UIDragHandler>(true);
            if (drag != null) drag.enabled = false;
            go.SetActive(true);
        }
    }
}
