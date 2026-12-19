using System;
using UnityEngine;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private ShopkeeperInteraction _shopkeeper;
        private string _playerListing, _playerSearch, _playerStatus;
        private int _playerMenuAvailability;
        private string _playerLedgerSnapshot;
        private bool IsShopkeeperPage => _navigation.Page == MenuPage.PlayerStock ||
            _navigation.Page == MenuPage.PlayerAppearance || _navigation.Page == MenuPage.PlayerTrade;

        private void RegisterShopkeeperPages()
        {
            RegisterPlayerPage(MenuPage.PlayerStock, MountPlayerStockPage);
            RegisterPlayerPage(MenuPage.PlayerAppearance, MountPlayerAppearancePage);
            RegisterPlayerPage(MenuPage.PlayerTrade, MountPlayerTradePage);
        }

        private void RegisterPlayerPage(MenuPage page, Action<Transform> mount) =>
            _window.RegisterPage((int)page, mount, () => { }, () => { if (page == MenuPage.PlayerAppearance) { _shopkeeperEquipmentGridTick = null; ClearPlayerAppearancePreview(); } },
                () => new Vector2(page == MenuPage.PlayerAppearance ? AppearanceWindowWidth : MenuWindowWidth, 520f),
                tick: () => { if (page == MenuPage.PlayerTrade || page == MenuPage.PlayerStock) RefreshPlayerTradePage(); else if (page == MenuPage.PlayerAppearance) _shopkeeperEquipmentGridTick?.Invoke(); });

        internal void OpenShopkeeper(ShopkeeperInteraction merchant, MenuPage page)
        {
            if (merchant == null || !merchant.InRange(Player.m_localPlayer)) return;
            bool owner = merchant.IsOwner(Player.m_localPlayer);
            if (owner != (page != MenuPage.PlayerTrade)) return;
            if (IsMenuOpen) CloseMerchantWindow();
            _shopkeeper = merchant;
            _interactionAnchor = merchant.transform;
            _merchant = ShopkeeperRegistration.PrefabName;
            _playerListing = _playerSearch = _playerStatus = "";
            ResetPlayerStockEditor();
            _playerPurchaseQuantity = 0;
            _playerConfirmedPrefab = null;
            _playerConfirmedQuantity = _playerPurchaseQuote = 0;
            _playerMenuAvailability = 0;
            _playerLedgerSnapshot = null;
            _shopkeeperServerId = _shopkeeperServerLedger = null;
            _nextPlayerLedgerRead = 0;
            _navigation.Open(page);
            RedrawShopkeeper();
        }

        private void RefreshPlayerTradePage()
        {
            if (_shopkeeper == null || !_shopkeeper.Valid || _window.Root == null ||
                UI.IsInteracting(_window.Root)) return;
            string ledger = _shopkeeperServerLedger;
            int availability = ShopkeeperMenuAvailability();
            if (ledger != _playerLedgerSnapshot || _playerMenuAvailability != availability) RedrawShopkeeper();
        }

        private void RedrawShopkeeper(string status = null)
        {
            if (status != null) _playerStatus = status;
            _window.InvalidatePage();
            _menuUpdatePending = true;
        }

        private bool ShopkeeperHeader(Transform root, string title)
        {
            if (_shopkeeper == null || !_shopkeeper.Valid) return false;
            _windowTitle = NativeUI.CreateText(root, title, new Rect(16, 5, 740, 42), 28, NativeUI.NativeHeadingFont());
            _windowClose = NativeUI.CreateButton(root, CloseInfo, "X", new Rect(_navigation.Page == MenuPage.PlayerAppearance ? AppearanceWindowWidth - 88 : 792, 8, 50, 36));
            if (_navigation.Page != MenuPage.PlayerAppearance)
                NativeUI.CreateText(root, _playerStatus ?? "", new Rect(18, 465, 824, 36), 15);
            return true;
        }

        private static InputField MerchantField(Transform root, string value, Rect bounds, bool number = false, string placeholder = "")
        {
            InputField field = CreateInputField(root, _ => { }, value, bounds,
                textRect: new Rect(8, 0, bounds.width - 16, bounds.height), fontSize: 18,
                contentType: number ? InputField.ContentType.IntegerNumber : InputField.ContentType.Standard,
                placeholderText: placeholder);
            field.characterLimit = number ? 7 : 40;
            return field;
        }

        private const float ShopkeeperRowWidth = 790f;
        private const float ShopkeeperRowPitch = 44f;

        private static void ShopkeeperColumnHeader(Transform root, float y)
        {
            NativeUI.CreateText(root, "Item", new Rect(65, y, 390, 30), 16, null, NativeSecondaryText);
            NativeUI.CreateText(root, "Stock", new Rect(465, y, 100, 30), 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            NativeUI.CreateText(root, "Price", new Rect(569, y, 108, 30), 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);
        }

        private static ItemRow PlayerShopListingRow(Transform rows, Transform panel, ShopkeeperListing listing, int i)
        {
            ItemRow row = CreateItemRowContent(rows, listing.Prefab, ItemLabel(listing.Prefab),
                new Rect(4, 4 + i * ShopkeeperRowPitch, ShopkeeperRowWidth, 40),
                new Rect(7, 4, NativeItemIconSize, NativeItemIconSize),
                new Rect(47, 0, 390, 40), 17, panel);
            NativeUI.CreateText(row.Content, listing.Stock.ToString("N0"), new Rect(445, 0, 100, 40), 16,
                null, Color.white, TextAnchor.MiddleCenter);
            CreateAmount(row.Content, listing.SellPrice, new Rect(552, 0, 118, 40), Prefabs.Coins);
            return row;
        }

        private static int ShopkeeperReceiveCapacity(string prefab)
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            var drop = ShopkeeperState.Item(prefab);
            if (inventory == null || drop == null || !ShopkeeperState.Supported(prefab)) return 0;
            var template = drop.m_itemData.Clone();
            template.m_dropPrefab = ObjectDB.instance.GetItemPrefab(prefab);
            template.m_worldLevel = (byte)Game.m_worldLevel;
            return (int)Math.Min(ShopkeeperState.MaxAmount,
                Math.Max(0L, GetInventoryCapacity(inventory, template, template.m_shared.m_maxStackSize)));
        }

        private int ShopkeeperMenuAvailability()
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null) return 0;
            unchecked
            {
                int hash = ShopkeeperAssetsReady ? 1 : 0;
                hash = hash * 31 + ShopkeeperState.Count(inventory, Prefabs.Coins);
                hash = hash * 31 + ShopkeeperReceiveCapacity(Prefabs.Coins);
                hash = hash * 31 + inventory.GetEmptySlots();
                if (!string.IsNullOrEmpty(_playerListing))
                {
                    hash = hash * 31 + ShopkeeperState.Count(inventory, _playerListing);
                    hash = hash * 31 + ShopkeeperReceiveCapacity(_playerListing);
                }
                if (_navigation.Page == MenuPage.PlayerStock)
                    foreach (var pair in ShopkeeperStockSources.Counts(Player.m_localPlayer))
                        hash ^= (pair.Key.GetHashCode() * 397) ^ pair.Value;
                return hash;
            }
        }

        private bool TryMerchantEdit()
        {
            if (_shopkeeper == null || !_shopkeeper.InRange(Player.m_localPlayer) ||
                !_shopkeeper.IsOwner(Player.m_localPlayer)) return false;
            // Ordinary Valheim ownership transfer, separate from creator permission.
            // Appearance only. Ledger edits are server-authoritative.
            if (!_shopkeeper.View.IsOwner()) _shopkeeper.View.ClaimOwnership();
            return _shopkeeper.CanEdit;
        }

    }
}
