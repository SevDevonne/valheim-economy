using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private int _playerPurchaseQuantity, _playerPurchaseQuote, _playerConfirmedQuantity;
        private string _playerConfirmedPrefab;

        private void MountPlayerTradePage(Transform root)
        {
            if (!ShopkeeperHeader(root, _shopkeeper?.MerchantName + " | Buy items")) return;
            _playerLedgerSnapshot = _shopkeeperServerLedger;
            _playerMenuAvailability = ShopkeeperMenuAvailability();
            if (!ReadShopkeeperForMenu(out var state))
            {
                NativeUI.CreateText(root, "Waiting for merchant data...", new Rect(18, 65, 810, 40), 18);
                return;
            }

            int balance = ShopkeeperState.Count(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            var wallet = CreateIconAmount(root, balance, Prefabs.Coins, new Rect(630, 52, 200, 34));
            var options = state.Listings.Where(row => row.SellPrice > 0 && ShopkeeperState.Supported(row.Prefab))
                .OrderBy(row => row.Stock <= 0).ThenBy(row => ItemLabel(row.Prefab)).ToArray();
            if (!options.Any(row => row.Prefab == _playerListing))
            {
                _playerListing = options.FirstOrDefault(row => row.Stock > 0)?.Prefab ?? "";
                _playerPurchaseQuantity = 0;
                _playerMenuAvailability = ShopkeeperMenuAvailability();
            }
            ShopkeeperColumnHeader(root, 93);
            var scroll = CreateScrollView(root, new Rect(18, 126, 812, 220),
                Mathf.Max(220, options.Length * ShopkeeperRowPitch), true,
                wheelStep: ShopkeeperRowPitch, snapToChildRows: true);
            if (options.Length == 0)
                NativeUI.CreateText(scroll.content, "Nothing offered.", new Rect(8, 8, 776, 36), 17,
                    null, NativeSecondaryText, TextAnchor.MiddleCenter);
            for (int i = 0; i < options.Length; i++)
            {
                var listing = options[i];
                ItemRow row = PlayerShopListingRow(scroll.content, root, listing, i);
                row.SetDimmed(listing.Stock <= 0);
                NativeUI.CreateButton(row.Content, () =>
                {
                    _playerListing = listing.Prefab;
                    _playerPurchaseQuantity = 0;
                    RedrawShopkeeper("");
                }, listing.Stock <= 0 ? "Sold out" : "Select", new Rect(680, 4, 100, 32),
                    listing.Stock > 0 && _playerListing != listing.Prefab);
            }

            var selected = state.Find(_playerListing);
            if (selected == null || selected.SellPrice <= 0 || !ShopkeeperState.Supported(selected.Prefab))
                return;
            int unit = selected.SellPrice;
            int maximum = ShopkeeperPurchaseLimit(state, selected);
            _playerPurchaseQuantity = Mathf.Clamp(_playerPurchaseQuantity, 0, maximum);

            NativeUI.AddDivider(root, 18, 352, 812);
            NativeUI.CreateText(root, ItemLabel(selected.Prefab), new Rect(18, 358, 510, 30), 20,
                NativeUI.NativeHeadingFont());
            var total = CreatePrefixedAmount(root, 0, "Total:",
                new Rect(548, 358, 282, 30));
            var buy = NativeUI.CreateButton(root, () =>
            {
                if (_playerPurchaseQuantity <= 0) return;
                _playerConfirmedPrefab = selected.Prefab;
                _playerPurchaseQuote = unit;
                _playerConfirmedQuantity = _playerPurchaseQuantity;
                _navigation.Set(MenuDialog.PlayerPurchase, true);
                _menuUpdatePending = true;
            }, "Buy", new Rect(630, 405, 200, 36), ShopkeeperAssetsReady && _playerPurchaseQuantity > 0);
            var selector = CreateSliderQuantitySelector(root,
                new Rect(18, 411, 436, 24), new Rect(474, 405, 144, 36),
                _playerPurchaseQuantity, 0, Math.Max(1, maximum), maximum, false,
                value => Math.Max(0, selected.Stock - value).ToString("N0") + " remaining",
                root, buy.targetGraphic as Image, value =>
                {
                    _playerPurchaseQuantity = value;
                    long cost = (long)value * unit;
                    total.Set(cost);
                    wallet.Set(balance - cost);
                    SetButtonEnabled(buy, ShopkeeperAssetsReady && value > 0 && value <= maximum);
                });
            selector.SetSliderRange(_playerPurchaseQuantity, 0, Math.Max(1, maximum),
                0, maximum, maximum == 0);
            total.Set((long)_playerPurchaseQuantity * unit);
            wallet.Set(balance - (long)_playerPurchaseQuantity * unit);
            if (maximum == 0)
            {
                string reason = selected.Stock <= 0 ? "Sold out." :
                    balance < unit ? "Not enough coins." :
                    ShopkeeperState.MaxAmount - state.Coins < unit ? "Merchant earnings are full." :
                    "Not enough inventory space.";
                NativeUI.CreateText(root, reason, new Rect(18, 440, 812, 24), 15, null, NativeSecondaryText);
            }
        }

        private static int ShopkeeperPurchaseLimit(ShopkeeperState state, ShopkeeperListing row)
        {
            if (row == null || row.SellPrice <= 0 || Player.m_localPlayer == null) return 0;
            int coins = ShopkeeperState.Count(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            int earningsSpace = ShopkeeperState.MaxAmount - state.Coins;
            return Math.Max(0, Math.Min(Math.Min(row.Stock, coins / row.SellPrice),
                Math.Min(earningsSpace / row.SellPrice, ShopkeeperReceiveCapacity(row.Prefab))));
        }

        private bool ShopkeeperPurchaseStillValid()
        {
            return ShopkeeperAssetsReady && ReadShopkeeperForMenu(out var state) &&
                state.Find(_playerConfirmedPrefab) is ShopkeeperListing row &&
                row.SellPrice == _playerPurchaseQuote && _playerConfirmedQuantity > 0 &&
                _playerConfirmedQuantity <= ShopkeeperPurchaseLimit(state, row);
        }

        private void BuildPlayerPurchaseConfirmation(Transform root)
        {
            string prefab = _playerConfirmedPrefab;
            int quantity = _playerConfirmedQuantity, quote = _playerPurchaseQuote;
            NativeAccountingConfirmation(root, "Purchase", new[]
            {
                new KeyValuePair<string, long>(prefab, quantity),
                new KeyValuePair<string, long>(Prefabs.Coins, -(long)quantity * quote)
            }, () => _navigation.Set(MenuDialog.PlayerPurchase, false), () =>
            {
                _navigation.Set(MenuDialog.PlayerPurchase, false);
                if (!ShopkeeperPurchaseStillValid())
                {
                    RedrawShopkeeper("Stock, price, or inventory changed.");
                    return;
                }
                _playerPurchaseQuantity = 0;
                RequestShopkeeper(ShopkeeperOperation.Buy, prefab, quantity, quote);
            }, ShopkeeperPurchaseStillValid());
        }
    }
}
