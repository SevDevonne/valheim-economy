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
        private sealed class ShopkeeperOrder
        {
            internal string Prefab;
            internal int Quantity, Price;
        }

        private readonly Dictionary<string, int> _playerCart = new Dictionary<string, int>(StringComparer.Ordinal);
        private ShopkeeperOrder[] _playerConfirmedCart = Array.Empty<ShopkeeperOrder>();

        private void ResetPlayerCart()
        {
            _playerCart.Clear();
            _playerConfirmedCart = Array.Empty<ShopkeeperOrder>();
        }

        private ShopkeeperOrder[] ShopkeeperOrders(ShopkeeperState state) => state.Listings
            .Where(row => _playerCart.TryGetValue(row.Prefab, out int quantity) && quantity > 0)
            .Select(row => new ShopkeeperOrder { Prefab = row.Prefab, Quantity = _playerCart[row.Prefab], Price = row.SellPrice })
            .ToArray();

        private static long ShopkeeperCartTotal(IEnumerable<ShopkeeperOrder> orders) =>
            orders.Sum(order => (long)order.Quantity * order.Price);

        private void MountPlayerTradePage(Transform root)
        {
            if (!ShopkeeperHeader(root)) return;
            _windowTitle = NativeUI.CreateText(root, _shopkeeper.MerchantName + "'s shop",
                new Rect(18, 8, 758, 36), 30, NativeUI.NativeHeadingFont(), NativeHeadingColor);
            _playerLedgerSnapshot = _shopkeeperServerLedger;
            _playerMenuAvailability = ShopkeeperMenuAvailability();
            if (!ReadShopkeeperForMenu(out var state))
            {
                NativeUI.CreateText(root, "Waiting for merchant data...", new Rect(18, 65, 810, 40), 18);
                return;
            }

            int balance = Plugin.CountQuantityLedgerItems(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            var options = state.Listings.Where(row => row.SellPrice > 0 && row.Prefab != Prefabs.Coins && row.Prefab.Length <= 100 && Plugin.SupportsQuantityLedger(row.Prefab))
                .OrderBy(row => row.Stock <= 0).ThenBy(row => ItemLabel(row.Prefab)).ToArray();
            foreach (var key in _playerCart.Keys.ToArray())
            {
                var listing = options.FirstOrDefault(row => row.Prefab == key);
                if (listing == null || listing.Stock <= 0) _playerCart.Remove(key);
                else _playerCart[key] = Mathf.Clamp(_playerCart[key], 0, ShopkeeperPurchaseLimit(state, listing));
            }

            var wallet = CreateIconAmount(root, balance, Prefabs.Coins, new Rect(630, 52, 200, 34));
            var reset = CreateResetButton(root, () => { _playerCart.Clear(); RedrawShopkeeper(""); },
                new Rect(584, 52, 34, 34), false);
            var scroll = CreateScrollView(root, new Rect(18, 94, 812, 292),
                Mathf.Max(292, options.Length * ShopkeeperRowPitch), true,
                wheelStep: ShopkeeperRowPitch, snapToChildRows: true);
            var total = CreatePrefixedAmount(root, 0, "Total:", new Rect(18, 418, 345, 36));
            var feedback = NativeUI.CreateText(root, "", new Rect(18, 389, 812, 17), 14, null, NativeSecondaryText);
            var buy = NativeUI.CreateButton(root, () =>
            {
                var orders = ShopkeeperOrders(state);
                if (!ValidateShopkeeperCart(state, orders, out string error)) { feedback.text = error; return; }
                _playerConfirmedCart = orders;
                _navigation.Set(MenuDialog.PlayerPurchase, true);
                _menuUpdatePending = true;
            }, "Buy", new Rect(382, 418, 448, 36), false);

            void Refresh()
            {
                var orders = ShopkeeperOrders(state);
                long cost = ShopkeeperCartTotal(orders);
                total.Set(cost);
                SetCoinBalance(wallet, (long)balance - cost);
                SetButtonEnabled(reset, orders.Length != 0 && ShopkeeperAssetsReady);
                bool valid = ValidateShopkeeperCart(state, orders, out string error);
                SetButtonEnabled(buy, ShopkeeperAssetsReady && valid);
                feedback.text = orders.Length == 0 || valid ? "" : error;
            }

            if (options.Length == 0)
                NativeUI.CreateText(scroll.content, "Nothing offered.", new Rect(8, 8, 776, 36), 17,
                    null, NativeSecondaryText, TextAnchor.MiddleCenter);
            for (int i = 0; i < options.Length; ++i)
            {
                var listing = options[i];
                ItemRow row = CreateItemRowContent(scroll.content, listing.Prefab, ItemLabel(listing.Prefab),
                    new Rect(4, 4 + i * ShopkeeperRowPitch, ShopkeeperRowWidth, 40),
                    new Rect(7, 4, NativeItemIconSize, NativeItemIconSize),
                    new Rect(47, 0, 153, 40), 16, root);
                var price = CreateCoinPrice(row.Content, listing.SellPrice, new Rect(458, 4, 87, 32));
                if (listing.Stock <= 0)
                {
                    row.SetDimmed(true);
                    price.SetDimmed(true);
                    var soldOut = NativeUI.CreateText(row.Content, "Sold out", new Rect(556, 0, 223, 40), 16,
                        null, NativeSecondaryText, TextAnchor.MiddleCenter);
                    soldOut.fontStyle = FontStyle.Italic;
                    continue;
                }

                int maximum = ShopkeeperPurchaseLimit(state, listing);
                _playerCart.TryGetValue(listing.Prefab, out int quantity);
                quantity = Mathf.Clamp(quantity, 0, maximum);
                SliderControl slider = null;
                QuantitySelector selector = null;
                void Select(int value)
                {
                    if (!ShopkeeperAssetsReady) return;
                    _playerCart.TryGetValue(listing.Prefab, out int previous);
                    value = Mathf.Clamp(value, 0, maximum);
                    _playerCart[listing.Prefab] = value;
                    var orders = ShopkeeperOrders(state);
                    if (value > previous && !ValidateShopkeeperCart(state, orders, out string error))
                    {
                        _playerCart[listing.Prefab] = value = previous;
                        Refresh();
                        feedback.text = error;
                    }
                    else Refresh();
                    slider?.Set(value);
                    if (selector != null && selector.Value != value) selector.Set(value);
                }

                slider = CreateSignedSlider(row.Content, Select, quantity, 0, Math.Max(1, maximum),
                    new Rect(205, 8, 244, 24), selectableMaximum: maximum, complete: maximum == 0,
                    formatCaption: v => v.ToString("N0") + "/" + maximum.ToString("N0"),
                    tooltipParent: root, artwork: buy.targetGraphic as Image);
                selector = CreateQuantitySelector(row.Content, Select, quantity, 0, maximum,
                    new Rect(556, 6, 223, 28), showMaximum: true, enabled: ShopkeeperAssetsReady && maximum > 0);
                slider.SetEnabled(ShopkeeperAssetsReady && maximum > 0);
            }
            Refresh();
        }

        private static int ShopkeeperPurchaseLimit(ShopkeeperState state, ShopkeeperListing row)
        {
            if (row == null || row.SellPrice <= 0 || Player.m_localPlayer == null) return 0;
            int coins = Plugin.CountQuantityLedgerItems(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            int earningsSpace = ShopkeeperState.MaxAmount - state.Coins;
            return Math.Max(0, Math.Min(Math.Min(row.Stock, coins / row.SellPrice),
                Math.Min(earningsSpace / row.SellPrice, ShopkeeperReceiveCapacity(row.Prefab))));
        }

        private static bool ValidateShopkeeperCart(ShopkeeperState state, ShopkeeperOrder[] orders, out string error)
        {
            error = "";
            if (orders.Length == 0) return false;
            if (orders.Length > TransferLimits.MaximumItemTypes)
            { error = "Too many different items in one purchase."; return false; }
            foreach (var order in orders)
            {
                var row = state.Find(order.Prefab);
                if (row == null || row.SellPrice <= 0 || row.SellPrice != order.Price ||
                    order.Prefab == Prefabs.Coins || order.Prefab.Length > 100 ||
                    order.Quantity <= 0 || order.Quantity > row.Stock || !Plugin.SupportsQuantityLedger(order.Prefab))
                { error = "Stock or price changed."; return false; }
            }
            long cost = ShopkeeperCartTotal(orders);
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null || cost > Plugin.CountQuantityLedgerItems(inventory, Prefabs.Coins))
            { error = "Not enough coins."; return false; }
            if (cost > ShopkeeperState.MaxAmount - state.Coins)
            { error = "Merchant earnings are full."; return false; }
            if (!CanReceiveShopkeeper(orders.Select(o => o.Prefab).ToArray(), orders.Select(o => o.Quantity).ToArray()))
            { error = InventorySpaceMessage; return false; }
            return true;
        }

        private bool ShopkeeperPurchaseStillValid() => ShopkeeperAssetsReady && ReadShopkeeperForMenu(out var state) &&
            ValidateShopkeeperCart(state, _playerConfirmedCart, out _);

        private void BuildPlayerPurchaseConfirmation(Transform root)
        {
            var orders = _playerConfirmedCart;
            var changes = orders.Select(order => new KeyValuePair<string, long>(order.Prefab, order.Quantity)).ToList();
            changes.Add(new KeyValuePair<string, long>(Prefabs.Coins, -ShopkeeperCartTotal(orders)));
            NativeAccountingConfirmation(root, "Purchase", changes,
                () => _navigation.Set(MenuDialog.PlayerPurchase, false), () =>
                {
                    _navigation.Set(MenuDialog.PlayerPurchase, false);
                    if (!ShopkeeperPurchaseStillValid()) { RedrawShopkeeper("Stock, price, or inventory changed."); return; }
                    ResetPlayerCart();
                    RequestShopkeeperCart(orders);
                }, ShopkeeperPurchaseStillValid());
        }
    }
}
