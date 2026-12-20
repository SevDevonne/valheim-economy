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
        private ShopkeeperState _shopkeeperTradeState;
        private Text _shopkeeperTradeFeedback;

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
            ClearShopkeeperTradeControls();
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

            _shopkeeperTradeState = state;
            int balance = Plugin.CountQuantityLedgerItems(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            BuildShopControls(root, true, balance, () => { _playerCart.Clear(); RedrawShopkeeper(""); },
                OpenShopkeeperCartConfirmation);
            _shopkeeperTradeFeedback = NativeUI.CreateText(root, "", new Rect(18, 389, 812, 17), 14, null, NativeSecondaryText);
            RefreshShopkeeperTrade();
        }

        private void ClearShopkeeperTradeControls()
        {
            ClearShopControls();
            _shopkeeperTradeState = null;
            _shopkeeperTradeFeedback = null;
        }

        private bool RefreshShopkeeperTrade()
        {
            if (_navigation.Page != MenuPage.PlayerTrade || _shopScroll == null ||
                _shopkeeperTradeState == null || !ReadShopkeeperForMenu(out var state))
                return false;

            _shopkeeperTradeState = state;
            _playerLedgerSnapshot = _shopkeeperServerLedger;
            _playerMenuAvailability = ShopkeeperMenuAvailability();
            var options = state.Listings.Where(row => row.SellPrice > 0 && row.Prefab != Prefabs.Coins &&
                    row.Prefab.Length <= 100 && Plugin.SupportsQuantityLedger(row.Prefab))
                .OrderBy(row => row.Stock <= 0).ThenBy(row => ItemLabel(row.Prefab)).ToArray();
            var offered = new HashSet<string>(options.Where(row => row.Stock > 0).Select(row => row.Prefab), StringComparer.Ordinal);
            foreach (string key in _playerCart.Keys.ToArray())
                if (!offered.Contains(key)) _playerCart.Remove(key);

            bool reordered = options.Where((listing, index) =>
                !_nativeStockRows.TryGetValue(listing.Prefab, out var row) || row.Order != index).Any();
            bool changed = ReconcileRows(_nativeStockRows, options, listing => listing.Prefab,
                (listing, index) => BuildShopRow(listing.Prefab, listing.Prefab, index, true, false, SelectShopkeeperQuantity),
                (row, listing, index) => row.Order = index, row => row.Container);
            if (changed || reordered || options.Length == 0)
                LayoutShopRows(true);
            bool ready = ShopkeeperAssetsReady;
            foreach (var listing in options)
            {
                NativeStockRow row = _nativeStockRows[listing.Prefab];
                int limit = ShopkeeperPurchaseLimit(state, listing);
                int amount = SelectedShopQuantity(_playerCart, listing.Prefab, limit);
                if (listing.Stock > 0 && _playerCart.ContainsKey(listing.Prefab)) _playerCart[listing.Prefab] = amount;
                RefreshShopRow(row, listing.SellPrice, listing.Stock, false, amount, limit, ready);
            }
            RefreshShopkeeperCartFooter();
            return true;
        }

        private void SelectShopkeeperQuantity(NativeStockRow row, int value)
        {
            if (!ShopkeeperAssetsReady || _shopkeeperTradeState == null) return;
            _playerCart.TryGetValue(row.Key, out int previous);
            _playerCart[row.Key] = value = Mathf.Clamp(value, 0, row.Limit);
            // Decreasing a selection must remain possible even if the cart is invalid.
            string rejection = null;
            if (value > previous && !ValidateShopkeeperCart(_shopkeeperTradeState,
                ShopkeeperOrders(_shopkeeperTradeState), out rejection))
                _playerCart[row.Key] = value = previous;
            else
                rejection = null;
            RefreshShopkeeperCartFooter();
            if (rejection != null) _shopkeeperTradeFeedback.text = rejection;

            row.Updating = true;
            try
            {
                row.Slider.Set(value);
                if (row.Stepper.Value != value) row.Stepper.Set(value);
            }
            finally { row.Updating = false; }
        }

        private void RefreshShopkeeperCartFooter()
        {
            var orders = ShopkeeperOrders(_shopkeeperTradeState);
            long cost = ShopkeeperCartTotal(orders);
            int balance = Plugin.CountQuantityLedgerItems(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            bool valid = ValidateShopkeeperCart(_shopkeeperTradeState, orders, out string error);
            RefreshShopCartControls(cost, balance, orders.Length != 0, ShopkeeperAssetsReady, valid, null, true);
            _shopkeeperTradeFeedback.text = orders.Length == 0 || valid ? "" : error;
        }

        private void OpenShopkeeperCartConfirmation()
        {
            if (!ShopkeeperAssetsReady || _shopkeeperTradeState == null) return;
            var orders = ShopkeeperOrders(_shopkeeperTradeState);
            if (!ValidateShopkeeperCart(_shopkeeperTradeState, orders, out string error))
            { _shopkeeperTradeFeedback.text = error; return; }
            _playerConfirmedCart = orders;
            _navigation.Set(MenuDialog.PlayerPurchase, true);
            _menuUpdatePending = true;
        }

        private static int ShopkeeperPurchaseLimit(ShopkeeperState state, ShopkeeperListing row)
        {
            if (row == null || row.SellPrice <= 0 || Player.m_localPlayer == null) return 0;
            int coins = Plugin.CountQuantityLedgerItems(Player.m_localPlayer.GetInventory(), Prefabs.Coins);
            int earningsSpace = ShopkeeperState.MaxAmount - state.Coins;
            return PurchaseQuantityLimit(row.Stock, row.SellPrice, ShopkeeperReceiveCapacity(row.Prefab),
                Math.Min(coins, earningsSpace));
        }

        private static bool ValidateShopkeeperCart(ShopkeeperState state, ShopkeeperOrder[] orders, out string error)
        {
            error = "";
            if (orders.Length == 0) return false;
            if (orders.Length > TransferLimits.MaximumItemTypes)
            { error = "Too many different items in one purchase."; return false; }
            long cost = ShopkeeperCartTotal(orders);
            foreach (var order in orders)
            {
                var row = state.Find(order.Prefab);
                if (row == null || row.SellPrice <= 0 || row.SellPrice != order.Price ||
                    order.Prefab == Prefabs.Coins || order.Prefab.Length > 100 ||
                    order.Quantity <= 0 || order.Quantity > row.Stock || !Plugin.SupportsQuantityLedger(order.Prefab))
                { error = "Stock or price changed."; return false; }
            }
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
            BuildShopPurchaseConfirmation(root,
                orders.Select(order => new KeyValuePair<string, long>(order.Prefab, order.Quantity)),
                ShopkeeperCartTotal(orders),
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
