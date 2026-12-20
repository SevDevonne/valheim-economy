using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Linq;
using UnityEngine.UI;
using Jotunn.Managers;
using UnityEngine;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private Text _nativeRefreshTimer;
        private Amount _nativeWallet;
        private Amount _nativeCartSummary;
        private Button _nativeCartButton;
        private Text _purchaseFeedback;
        private bool _cartInventoryBlocked;
        private ScrollView _shopScroll;
        private Transform _shopPanel;
        private Text _shopHeading;
        private Text _shopEmpty;
        private readonly Dictionary<string, int> _shopAmounts =
            new Dictionary<string, int>(StringComparer.Ordinal);

        private void RefreshShopTimer()
        {
            if (_nativeRefreshTimer != null && State != null)
            {
                string caption = "Refresh in " + ShortRemaining(
                    Math.Max(0L, State.NextGlobalOfferRefreshUtcTicks - DateTime.UtcNow.Ticks));
                if (_nativeRefreshTimer.text != caption)
                    _nativeRefreshTimer.text = caption;
            }
        }

        private void ClearShopControls()
        {
            _nativeRefreshTimer = null;
            _nativeWallet = null;
            _nativeCartSummary = null;
            _nativeCartButton = null;
            _nativeCartReset = null;
            _purchaseFeedback = null;
            _cartInventoryBlocked = false;
            _nativeCartConfirm = null;
            _nativeStockRows.Clear();
            _shopScroll = null;
            _shopPanel = null;
            _shopHeading = null;
            _shopEmpty = null;
        }

        // Updates feedback without rebuilding the shop or disturbing quantity input.
        private void RefreshPurchaseFeedback()
        {
            if (_purchaseFeedback == null)
            {
                return;
            }

            bool active = !string.IsNullOrEmpty(_buyFeedback) && Time.unscaledTime < _buyFeedbackUntil;
            if (!active && _buyFeedback != null)
            {
                if (_tradeMessage == _buyFeedback)
                {
                    _tradeMessage = null;
                }

                _buyFeedback = null;
            }
            string message = active ? _buyFeedback : (_cartInventoryBlocked || _bountyInventoryBlocked) ? InventorySpaceMessage : _tradeMessage ?? "";
            if (_purchaseFeedback.text != message)
            {
                _purchaseFeedback.text = message;
            }

            Color tint = (active && _buyError) || (!active && (_cartInventoryBlocked || _bountyInventoryBlocked)) ? NativeNegativeColor : Color.white;
            if (_purchaseFeedback.color != tint)
            {
                _purchaseFeedback.color = tint;
            }
        }

        private BountySpec MenuPurchaseContract(string merchant)
        {

            if (State == null || Player.m_localPlayer == null)
            {

                return null;
            }

            return BountyCatalog.FromAssignment(ActivePurchaseCommission(merchant,
                Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks, RestrictionsRemoved));
        }

        private static bool MenuItemRequested(BountySpec contract, string prefab) =>
            contract?.Items?.Any(item => item != null && item.Prefab == prefab) == true;

        private const float ShopRowHeight = NativeLargeRowHeight;
        private const float ShopRowPitch = ShopRowHeight + NativeRowGap;
        private const float ShopRowWidth = 436f;
        private const float ShopViewportHeight = 417f;
        private const float ShopNameX = 42f, ShopNameWidth = 158f;
        private const float ShopPriceX = 208f;
        private const float ShopCoinX = 282f;
        private const float ShopFooterX = NativePanelPadding, ShopFooterWidth = 214f, ShopFooterY = 498f, ShopFooterHeight = NativeActionHeight;
        private const float ShopMinusX = 304f, ShopStepperWidth = 128f;

        private static Amount CreateCoinPrice(Transform parent, long value, Rect rect)
        {
            Amount price = CreateAmount(parent, value, rect, Prefabs.Coins);
            if (price.Icon != null)
            {
                const float iconSize = 18f;
                NativeUI.SetRect(price.Icon.gameObject, new Rect(4, (rect.height - iconSize) / 2f, iconSize, iconSize));
                NativeUI.SetRect(price.Label.gameObject, new Rect(26, 0, rect.width - 30, rect.height));
                price.Label.alignment = TextAnchor.MiddleLeft;
            }
            return price;
        }

        private static void SetCoinBalance(Amount wallet, long value)
        {
            if (wallet == null) return;
            wallet.Set(value);
            if (wallet.Icon == null) return;
            // Keep the icon and the value centered together with the same vertical midpoint.
            const float iconSize = 20f, gap = 6f;
            Rect bounds = wallet.Bounds;
            float textWidth = Mathf.Min(wallet.Label.preferredWidth + 4f, bounds.width - iconSize - gap - 8f);
            float left = (bounds.width - iconSize - gap - textWidth) / 2f;
            NativeUI.SetRect(wallet.Icon.gameObject, new Rect(left, (bounds.height - iconSize) / 2f, iconSize, iconSize));
            NativeUI.SetRect(wallet.Label.gameObject, new Rect(left + iconSize + gap, 0, textWidth, bounds.height));
        }

        private static string ShopCartError<T>(IEnumerable<T> orders, Func<T, string> validateOrder,
            params Func<string>[] validateCart)
        {
            foreach (T order in orders)
            {
                string error = validateOrder(order);
                if (error != null) return error;
            }
            foreach (var validate in validateCart)
            {
                string error = validate();
                if (error != null) return error;
            }
            return null;
        }

        private static bool RefreshShopCartControls(Amount total, Amount wallet, Button reset, Button buy,
            long cost, int balance, bool hasSelection, bool canEdit, bool affordable,
            Func<bool> fitsInventory, bool validTotal, bool free = false)
        {
            bool fits = !hasSelection || !affordable || fitsInventory();
            total?.Set(free ? 0 : cost);
            SetCoinBalance(wallet, free ? balance : (long)balance - cost);
            SetButtonEnabled(reset, hasSelection && canEdit);
            SetButtonEnabled(buy, hasSelection && canEdit && affordable && fits && validTotal);
            return fits;
        }

        private Button BuildShopPurchaseConfirmation(Transform root,
            IEnumerable<KeyValuePair<string, long>> items, long cost, Action cancel, Action execute,
            bool enabled, bool includePostage = false)
        {
            var changes = items.ToList();
            changes.Add(new KeyValuePair<string, long>(Prefabs.Coins, -cost));
            return NativeAccountingConfirmation(root, "Purchase", changes, cancel, execute, enabled,
                includePostage: includePostage);
        }

        private void BuildShopPanel(Transform right)
        {
            _shopHeading = NativeUI.CreateText(right, "Buy Materials", new Rect(12, 5, 320, 34), 23, NativeUI.NativeHeadingFont(),
                NativeHeadingColor);
            long refresh = Math.Max(0L, State.NextGlobalOfferRefreshUtcTicks - DateTime.UtcNow.Ticks);
            _nativeRefreshTimer = NativeUI.CreateText(right, "Refresh in " + ShortRemaining(refresh),
                new Rect(12, 40, 242, 27), 15);
            BuildShopControls(right, false, InventoryAmount(Prefabs.Coins), ResetCartSelection, OpenCartConfirmation);
            RefreshShopStock();
        }

        private void BuildShopControls(Transform panel, bool playerShop, int balance, Action reset, Action buy)
        {
            _shopPanel = panel;
            const float walletWidth = 146f, resetWidth = 31f, walletGap = 10f;
            float walletX = 8f + 4f + ShopRowWidth - walletWidth;
            Rect walletBounds = playerShop ? new Rect(630, 52, 200, 34) : new Rect(walletX, 34, walletWidth, 33);
            Rect resetBounds = playerShop ? new Rect(584, 52, 34, 34) :
                new Rect(walletX - walletGap - resetWidth, 35, resetWidth, resetWidth);
            _nativeWallet = CreateIconAmount(panel, balance, Prefabs.Coins, walletBounds);
            _nativeCartReset = CreateResetButton(panel, reset, resetBounds, false);

            _shopScroll = playerShop
                ? CreateScrollView(panel, new Rect(18, 94, 812, 292), 292, true,
                    wheelStep: ShopkeeperRowPitch, snapToChildRows: true)
                : CreateScrollView(panel, new Rect(8, 72, 454, ShopViewportHeight), ShopViewportHeight, false,
                    wheelStep: ShopRowPitch, snapToChildRows: true, positions: _nativeScrollPositions, id: "shop_" + _merchant);
            _shopEmpty = NativeUI.CreateText(_shopScroll.content, playerShop ? "Nothing offered." : "No materials available.",
                playerShop ? new Rect(8, 8, 776, 36) : new Rect(4, 4, ShopRowWidth, 36),
                playerShop ? 17 : 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);

            _nativeCartSummary = CreatePrefixedAmount(panel, 0, "Total:", playerShop
                ? new Rect(18, 418, 345, 36)
                : new Rect(ShopFooterX + 8f, ShopFooterY + 3f, ShopFooterWidth - 16f, ShopFooterHeight - 6f));
            _nativeCartButton = NativeUI.CreateButton(panel, buy, "Buy", playerShop
                ? new Rect(382, 418, 448, 36)
                : new Rect(470f - ShopFooterX - ShopFooterWidth, ShopFooterY, ShopFooterWidth, ShopFooterHeight), false);
        }

        private void LayoutShopRows(bool playerShop = false)
        {
            if (_shopScroll == null)
                return;
            int visible = _shopScroll.LayoutRows(_nativeStockRows.Values.OrderBy(row => row.Order), row => row.Container,
                row => true, playerShop ? new Rect(4, 4, ShopkeeperRowWidth, 40) : new Rect(4, 4, ShopRowWidth, ShopRowHeight),
                playerShop ? ShopkeeperRowPitch : ShopRowPitch);
            _shopEmpty.gameObject.SetActive(visible == 0);
        }

        private sealed class NativeStockRow
        {
            internal BuyListing Listing;
            internal string Key;
            internal bool Premium;
            internal int Order, Limit;
            internal bool Updating;
            internal ItemRow Item;
            internal GameObject Container => Item.Root;
            internal GameObject Details;
            internal Amount Price;
            internal Text Unavailable;
            internal Text SoldOut;
            internal QuantitySelector Stepper;
            internal SliderControl Slider;
            internal GameObject SliderPanel;
        }

        private readonly Dictionary<string, NativeStockRow> _nativeStockRows = new Dictionary<string, NativeStockRow>(StringComparer.Ordinal);

        private static int PurchaseQuantityLimit(int stock, int unit, int quantityLimit, int budget) =>
            Math.Max(0, Math.Min(Math.Min(stock, quantityLimit), budget / Math.Max(1, unit)));

        private static int StockLimit(int stock, int unit) =>
            PurchaseQuantityLimit(stock, unit, TransferLimits.MaximumCartQuantity, int.MaxValue);

        private static int SelectedShopQuantity(Dictionary<string, int> cart, string key, int maximum) =>
            cart.TryGetValue(key, out int selected) ? Mathf.Clamp(selected, 0, maximum) : 0;

        // Validate increases only; decreasing a selection must remain possible.
        private static int SetShopQuantity(Dictionary<string, int> cart, string key, int value,
            int maximum, Func<string> validateIncrease, out string error)
        {
            cart.TryGetValue(key, out int previous);
            value = Mathf.Clamp(value, 0, maximum);
            cart[key] = value;
            error = value > previous && validateIncrease != null ? validateIncrease() : null;
            if (error != null)
                cart[key] = value = previous;
            return value;
        }

        private void RefreshShopStock(bool forceText = false)
        {
            if (State == null || _shopScroll == null || !_navigation.IsCommerce)
                return;
            int tier = State.Tier(_merchant);
            int discount = DevelopmentTuning.PurchaseDiscount(tier);
            string title = discount > 0 ? "Buy Materials (" + discount + "% discount)" : "Buy Materials";
            if (_shopHeading.text != title)
                _shopHeading.text = title;
            BountySpec contract = MenuPurchaseContract(_merchant);
            ReconcileShopRows(tier, contract);
            foreach (NativeStockRow row in _nativeStockRows.Values)
            {
                bool blocked = MenuItemRequested(contract, row.Listing.Prefab);
                int stock = State.AvailableStock(row.Listing.Merchant, row.Listing.Prefab, row.Listing.BaseStock);
                RefreshShopRow(row, tier, blocked, stock, forceText);
            }
            RefreshCartFooter();
        }

        // Keep existing row positions, selected quantities, and scroll/input state.
        private void ReconcileShopRows(int tier, BountySpec contract)
        {
            var eligible = MerchantBuyCatalog.Eligible(_merchant, tier, State)
                .OrderBy(listing => MenuItemRequested(contract, listing.Prefab) ? 2 :
                    State.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock) <= 0 ? 1 : 0)
                .GroupBy(listing => listing.Key, StringComparer.Ordinal)
                .Select(group =>
                {
                    // Preserve the previous first-new/last-retained policy for duplicate override keys.
                    BuyListing last = group.Last();
                    bool keep = _nativeStockRows.TryGetValue(group.Key, out NativeStockRow row) && row.Premium == last.Premium;
                    return (Listing: keep ? last : group.First(), Order: keep ? row.Order : int.MaxValue, Keep: keep);
                }).OrderBy(entry => entry.Order).ToArray();
            bool changed = ReconcileRows(_nativeStockRows, eligible, entry => entry.Listing.Key,
                (entry, index) =>
                {
                    var row = BuildShopRow(entry.Listing.Prefab, entry.Listing.Key, index, false,
                        entry.Listing.Premium, SelectMerchantQuantity);
                    row.Listing = entry.Listing;
                    return row;
                },
                (row, entry, index) => { row.Listing = entry.Listing; row.Order = index; },
                row => row.Container, (row, entry) => entry.Keep);
            if (changed || _nativeStockRows.Count == 0)
                LayoutShopRows();
        }

        private void RefreshShopRow(NativeStockRow row, int tier, bool blocked, int stock, bool forceText)
        {
            int unit = MerchantBuyCatalog.DiscountedUnitPrice(row.Listing, tier, State);
            int limit = !blocked && MerchantBuyCatalog.IsUnlocked(row.Listing, tier, State) ? StockLimit(stock, unit) : 0;
            int amount = SelectedShopQuantity(_shopAmounts, row.Key, limit);
            _shopAmounts[row.Key] = amount;
            RefreshShopRow(row, unit, stock, blocked, amount, limit, !CheckoutBusy, forceText);
        }

        private static void RefreshShopRow(NativeStockRow row, int unit, int stock, bool blocked,
            int amount, int limit, bool canEdit, bool forceText = false)
        {
            bool soldOut = !blocked && stock <= 0;
            bool dimmed = blocked || soldOut;
            row.Updating = true;
            try
            {
                row.Limit = limit;
                if (row.Details != null) row.Details.SetActive(!blocked);
                if (row.Unavailable != null) row.Unavailable.gameObject.SetActive(blocked);
                row.SoldOut.gameObject.SetActive(soldOut);
                row.Item.SetDimmed(dimmed);
                row.Price.Set(unit, dimmed);
                row.Stepper.Root.SetActive(!dimmed);
                row.Stepper.Set(amount, 0, limit, !dimmed && limit > 0 && canEdit, forceText);
                if (row.Slider != null)
                {
                    row.SliderPanel.SetActive(!dimmed);
                    row.Slider.SetRange(amount, 0, Math.Max(1, limit), 0, limit, limit == 0);
                    row.Slider.SetEnabled(!dimmed && canEdit && limit > 0);
                }
            }
            finally { row.Updating = false; }
        }

        private NativeStockRow BuildShopRow(string prefab, string key, int index, bool playerShop,
            bool premium, Action<NativeStockRow, int> select)
        {
            var row = new NativeStockRow
            {
                Key = key, Premium = premium, Order = index, Updating = true,
                Item = CreateItemRowContent(_shopScroll.content, prefab, ItemLabel(prefab),
                    playerShop ? new Rect(4, 4 + index * ShopkeeperRowPitch, ShopkeeperRowWidth, 40) :
                        new Rect(4, 4 + index * ShopRowPitch, ShopRowWidth, ShopRowHeight),
                    new Rect(7, 4, NativeItemIconSize, NativeItemIconSize),
                    playerShop ? new Rect(47, 0, 153, 40) : new Rect(ShopNameX, 0, ShopNameWidth, ShopRowHeight),
                    16, _shopPanel, italic: premium)
            };
            Transform content = row.Item.Content;
            Transform details = content;
            if (!playerShop)
            {
                row.Details = NativeUI.CreatePanel(content, new Rect(0, 0, ShopRowWidth, ShopRowHeight), false);
                details = row.Details.transform;
                row.Unavailable = NativeUI.CreateText(content, "(Temporarily Unavailable)",
                    new Rect(ShopPriceX, 0, ShopRowWidth - ShopPriceX - 8, ShopRowHeight), 14, null,
                    NativeSecondaryText, TextAnchor.MiddleRight);
                row.Unavailable.fontStyle = FontStyle.Italic;
                row.Unavailable.gameObject.SetActive(false);
            }
            row.Price = CreateCoinPrice(details, 0, playerShop ? new Rect(458, 4, 87, 32) :
                new Rect(ShopPriceX - 4, 0, ShopCoinX + 18 - (ShopPriceX - 4), ShopRowHeight));
            row.SoldOut = NativeUI.CreateText(details, "Sold out", playerShop ? new Rect(556, 0, 223, 40) :
                new Rect(ShopMinusX, 0, ShopRowWidth - ShopMinusX - 3, ShopRowHeight), playerShop ? 16 : 15,
                null, NativeSecondaryText, TextAnchor.MiddleCenter);
            row.SoldOut.fontStyle = FontStyle.Italic;
            row.SoldOut.gameObject.SetActive(false);

            void Select(int value)
            {
                if (!row.Updating) select(row, value);
            }
            if (playerShop)
            {
                row.SliderPanel = NativeUI.CreatePanel(details, new Rect(205, 8, 244, 24), false);
                row.Slider = CreateSignedSlider(row.SliderPanel.transform, Select, 0, 0, 1,
                    new Rect(0, 0, 244, 24), selectableMaximum: 0, complete: true,
                    formatCaption: v => v.ToString("N0") + "/" + row.Limit.ToString("N0"),
                    tooltipParent: _shopPanel, artwork: _nativeCartButton.targetGraphic as Image);
            }
            row.Stepper = CreateQuantitySelector(details, Select, 0, 0, 0,
                playerShop ? new Rect(556, 6, 223, 28) : new Rect(ShopMinusX, 4, ShopStepperWidth, 28), true, false);
            row.Updating = false;
            return row;
        }

        private void SelectMerchantQuantity(NativeStockRow row, int value)
        {
            if (CheckoutBusy) return;
            SetShopQuantity(_shopAmounts, row.Key, value, row.Limit, null, out _);
            RefreshCartFooter();
        }

        private sealed class CartOrder
        {
            internal BuyListing Listing;
            internal int Quantity, UnitPrice;
        }

        private bool _cartActive;
        private bool _cartAwaiting;
        private long _cartRequestToken;
        private float _cartDeadline;
        private long _cartTotal;
        private readonly List<CartOrder> _cartOrders = new List<CartOrder>();

        private List<CartOrder> SelectedCart(out long total)
        {
            var orders = new List<CartOrder>();
            ReadCart(orders, out _, out total);
            return orders;
        }

        // Reads cart totals without creating orders unless requested.
        private void ReadCart(List<CartOrder> orders, out int count, out long total)
        {
            count = 0;
            total = 0L;
            if (State == null || string.IsNullOrEmpty(_merchant))
            {
                return;
            }

            int tier = State.Tier(_merchant);
            BountySpec contract = null;
            bool readContract = false;
            foreach (BuyListing listing in MerchantBuyCatalog.Eligible(_merchant, tier, State,
                candidate => _shopAmounts.TryGetValue(candidate.Key, out int selected) && selected > 0))
            {
                if (!_shopAmounts.TryGetValue(listing.Key, out int amount) || amount <= 0)
                {
                    continue;
                }

                if (!readContract)
                {
                    contract = MenuPurchaseContract(_merchant);
                    readContract = true;
                }
                if (MenuItemRequested(contract, listing.Prefab))
                {
                    continue;
                }

                int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, State);
                int stock = State.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock);
                int limit = StockLimit(stock, unit);
                if (limit <= 0)
                {
                    continue;
                }

                int quantity = Math.Min(amount, limit);
                count = checked(count + quantity);
                total += (long)unit * quantity;
                orders?.Add(new CartOrder { Listing = listing, Quantity = quantity, UnitPrice = unit });
            }
        }

        private Button _nativeCartReset;
        private Button _nativeCartConfirm;
        private bool CheckoutBusy => _cartActive || _cartAwaiting || _mailCartToken != 0;

        private void ResetCartSelection()
        {
            if (CheckoutBusy || _navigation.Has(MenuDialog.Cart))
            {
                return;
            }

            foreach (NativeStockRow row in _nativeStockRows.Values)
            {
                _shopAmounts[row.Key] = 0;
            }

            RefreshShopStock(forceText: true);
        }

        private void RefreshCartFooter()
        {
            if (_nativeCartButton == null || State == null)
            {
                return;
            }

            ReadCart(null, out int amount, out long cost);
            int balance = InventoryAmount(Prefabs.Coins);
            if (amount > 0)
            {
                cost += Postage;
            }

            bool canEditCart = !CheckoutBusy && !_navigation.Has(MenuDialog.Cart);
            bool hasSelection = amount > 0;
            bool canAfford = RestrictionsRemoved || cost <= balance;
            _cartInventoryBlocked = !RefreshShopCartControls(_nativeCartSummary, _nativeWallet,
                _nativeCartReset, _nativeCartButton, cost, balance, hasSelection, canEditCart,
                canAfford, () => CanFitCart(SelectedCart(out _)), cost > 0 && cost <= int.MaxValue,
                RestrictionsRemoved);
            if (_navigation.Has(MenuDialog.Cart))
            {
                SetButtonEnabled(_nativeCartConfirm, (RestrictionsRemoved || _cartTotal + Postage <= balance) && !CheckoutBusy && CanPayPostage && CanFitCart(_cartOrders));
            }

        }

        private void OpenCartConfirmation()
        {
            if (CheckoutBusy || _navigation.Has(MenuDialog.Cart) || (RemoteClient && !NetworkReady))
            {
                return;
            }

            List<CartOrder> selected = SelectedCart(out long total);
            if (selected.Count == 0)
            {
                return;
            }

            if (total <= 0 || total > int.MaxValue)
            {
                BuyFeedback("Cart total is too large.");
                return;
            }
            if (!RestrictionsRemoved && total + Postage > InventoryAmount(Prefabs.Coins))
            {
                RefreshCartFooter();
                return;
            }
            bool paymentChanged = false;
            string error = ShopCartError(selected, order =>
            {
                PurchaseStatus status = CheckPurchase(order.Listing, order.Quantity, out _);
                return status == PurchaseStatus.Ready ? null : PurchaseMessage(status);
            }, () =>
            {
                GameObject coin = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(Prefabs.Coins);
                ItemDrop drop = coin == null ? null : coin.GetComponent<ItemDrop>();
                paymentChanged = !RestrictionsRemoved && (drop == null || drop.m_itemData == null || Player.m_localPlayer == null ||
                    CountLocal(Player.m_localPlayer.GetInventory(), drop.m_itemData.m_shared.m_name) < total);
                return paymentChanged ? "Not enough coins." : null;
            }, () => CanFitCart(selected) ? null : InventorySpaceMessage);
            if (error != null)
            {
                if (paymentChanged) RefreshCartFooter();
                else BuyFeedback(error);
                return;
            }
            SetCartConfirmation(selected, total);
        }

        private void SetCartConfirmation(List<CartOrder> selected, long total)
        {
            _cartOrders.Clear();
            _cartOrders.AddRange(selected);
            _cartTotal = total;
            _navigation.Set(MenuDialog.Cart, selected.Count > 0);
        }

        private void BuildNativeCartConfirmation(Transform root)
        {
            bool affordable = RestrictionsRemoved || _cartTotal + Postage <= InventoryAmount(Prefabs.Coins);
            _nativeCartConfirm = BuildShopPurchaseConfirmation(root,
                _cartOrders.Select(x => new KeyValuePair<string, long>(x.Listing.Prefab, x.Quantity)),
                RestrictionsRemoved ? 0 : _cartTotal,
                () => _navigation.Set(MenuDialog.Cart, false), StartCartCheckout, affordable && !CheckoutBusy && CanFitCart(_cartOrders), includePostage: true);
        }

    }


}
