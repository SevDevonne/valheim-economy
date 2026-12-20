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
        private string _mailShopkeeperId;
        private const string MailShopkeeperPrefix = "mail:";
        private bool MailShopkeeperActive => _navigation.Page == MenuPage.PlayerStock && !string.IsNullOrEmpty(_mailShopkeeperId);
        private string ShopkeeperTargetId => MailShopkeeperActive ? _mailShopkeeperId :
            (_shopkeeper != null && _shopkeeper.Valid ? _shopkeeper.Data.m_uid.ToString() : null);
        private string ShopkeeperRequestId => MailShopkeeperActive ? MailShopkeeperPrefix + _mailShopkeeperId : ShopkeeperTargetId;
        private bool ShopkeeperOwner => MailShopkeeperActive || (_shopkeeper != null && _shopkeeper.IsOwner(Player.m_localPlayer));

        private ShopkeeperMapPins.Entry[] MailShopkeeperEntries =>
            MailboxAvailable && ShopkeeperAvailable && _placementWorld == WorldUid &&
            _placementPlayer == (Player.m_localPlayer?.GetPlayerID() ?? 0L) && _ownedShopkeepers != null
                ? _ownedShopkeepers : Array.Empty<ShopkeeperMapPins.Entry>();

        private ShopkeeperMapPins.Entry MailShopkeeperEntry(string id) =>
            Array.Find(MailShopkeeperEntries, entry => entry.Id == "zdo:" + id);

        private bool ShopkeeperSessionValid
        {
            get
            {
                var player = Player.m_localPlayer;
                if (player == null || player.IsDead()) return false;
                if (MailShopkeeperActive)
                {
                    var entry = MailShopkeeperEntry(_mailShopkeeperId);
                    return entry != null &&
                        _interactionAnchor != null &&
                        (player.transform.position - _interactionAnchor.position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared;
                }
                return _shopkeeper != null && _shopkeeper.InRange(player) &&
                    (_navigation.Page != MenuPage.PlayerTrade) == _shopkeeper.IsOwner(player);
            }
        }

        private string _playerSearch, _playerStatus;
        private int _playerMenuAvailability;
        private string _playerLedgerSnapshot;
        private bool IsShopkeeperPage => _navigation.Page == MenuPage.PlayerStock ||
            _navigation.Page == MenuPage.PlayerAppearance || _navigation.Page == MenuPage.PlayerTrade;

        private void RegisterShopkeeperPages()
        {
            RegisterPlayerPage(MenuPage.PlayerStock, MountPlayerStockPage);
            RegisterPlayerPage(MenuPage.PlayerAppearance, MountPlayerAppearancePage);
            RegisterPlayerPage(MenuPage.MerchantAppearance, MountPlayerAppearancePage);
            RegisterPlayerPage(MenuPage.PlayerTrade, MountPlayerTradePage);
        }

        private void RegisterPlayerPage(MenuPage page, Action<Transform> mount) =>
            _window.RegisterPage((int)page, mount, () => { }, () =>
                {
                    if (page == MenuPage.PlayerTrade) ClearShopkeeperTradeControls();
                    if (page == MenuPage.PlayerAppearance || page == MenuPage.MerchantAppearance)
                    { _shopkeeperEquipmentGridTick = null; ClearPlayerAppearancePreview(); }
                },
                () => new Vector2((page == MenuPage.PlayerAppearance || page == MenuPage.MerchantAppearance) ? AppearanceWindowWidth : MenuWindowWidth, 520f),
                tick: () => { if (page == MenuPage.PlayerTrade || page == MenuPage.PlayerStock) RefreshPlayerTradePage(); else if (page == MenuPage.PlayerAppearance || page == MenuPage.MerchantAppearance) _shopkeeperEquipmentGridTick?.Invoke(); });

        internal void OpenShopkeeper(ShopkeeperInteraction merchant, MenuPage page)
        {
            if (merchant == null || !merchant.InRange(Player.m_localPlayer)) return;
            bool owner = merchant.IsOwner(Player.m_localPlayer);
            if (owner != (page != MenuPage.PlayerTrade)) return;
            if (IsMenuOpen) CloseMerchantWindow();
            _shopkeeper = merchant;
            _mailShopkeeperId = null;
            _interactionAnchor = merchant.transform;
            OpenShopkeeperPage(page);
        }

        private void OpenMailShopkeeper(string id)
        {
            var entry = MailShopkeeperEntry(id);
            if (!IsMailbox || entry == null || _interactionAnchor == null || Player.m_localPlayer == null ||
                (Player.m_localPlayer.transform.position - _interactionAnchor.position).sqrMagnitude > MerchantAccess.InteractionRangeSquared)
                return;
            _shopkeeper = null;
            _mailShopkeeperId = entry.Id.Substring(4);
            OpenShopkeeperPage(MenuPage.PlayerStock);
        }

        private void OpenShopkeeperPage(MenuPage page)
        {
            _merchant = ShopkeeperRegistration.PrefabName;
            _playerSearch = _playerStatus = "";
            ResetPlayerStockEditor();
            ResetPlayerCart();
            _playerMenuAvailability = 0;
            _playerLedgerSnapshot = null;
            _shopkeeperServerId = _shopkeeperServerLedger = null;
            _nextPlayerLedgerRead = 0;
            _navigation.Open(page);
            RedrawShopkeeper();
        }

        private void RefreshPlayerTradePage()
        {
            if (!ShopkeeperSessionValid || _window.Root == null ||
                UI.IsInteracting(_window.Root)) return;
            string ledger = _shopkeeperServerLedger;
            int availability = ShopkeeperMenuAvailability();
            if (ledger != _playerLedgerSnapshot || _playerMenuAvailability != availability)
            {
                if (_navigation.Page == MenuPage.PlayerTrade && RefreshShopkeeperTrade())
                    _menuUpdatePending = true;
                else RedrawShopkeeper();
            }
        }

        private void RedrawShopkeeper(string status = null)
        {
            if (status != null) _playerStatus = status;
            _window.InvalidatePage();
            _menuUpdatePending = true;
        }

        private bool ShopkeeperHeader(Transform root)
        {
            if (!ShopkeeperSessionValid) return false;
            _windowTitle = null;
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

        private static int ShopkeeperReceiveCapacity(string prefab)
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null || !SupportsQuantityLedger(prefab)) return 0;
            var template = CreateInventoryTemplate(prefab);
            if (template == null) return 0;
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
                hash = hash * 31 + Plugin.CountQuantityLedgerItems(inventory, Prefabs.Coins);
                hash = hash * 31 + ShopkeeperReceiveCapacity(Prefabs.Coins);
                hash = hash * 31 + inventory.GetEmptySlots();
                if (_navigation.Page == MenuPage.PlayerTrade)
                    hash = hash * 31 + EquipmentInventoryFingerprint(inventory);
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
