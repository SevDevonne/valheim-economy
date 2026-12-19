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
        private sealed class StockDraft
        {
            internal int Delta;
            internal string Price;
        }

        private sealed class StockEdit
        {
            internal string Prefab;
            internal ShopkeeperOperation Operation;
            internal int Quantity, Price;
        }

        private readonly Dictionary<string, StockDraft> _stockDrafts = new Dictionary<string, StockDraft>(StringComparer.Ordinal);
        private readonly Queue<StockEdit> _stockEdits = new Queue<StockEdit>();
        private StockEdit _stockActive;
        private float _stockBatchDeadline, _stockNextEditAt;
        private bool StockBatchBusy => _stockActive != null || _stockEdits.Count > 0;

        private StockDraft DraftFor(string prefab)
        {
            if (!_stockDrafts.TryGetValue(prefab, out var draft))
                _stockDrafts[prefab] = draft = new StockDraft();
            return draft;
        }

        private void ResetPlayerStockEditor()
        {
            _stockDrafts.Clear();
            _stockEdits.Clear();
            _stockActive = null;
        }

        private void MountPlayerStockPage(Transform root)
        {
            if (!ShopkeeperHeader(root)) return;
            _playerLedgerSnapshot = _shopkeeperServerLedger;
            _playerMenuAvailability = ShopkeeperMenuAvailability();
            if (!ReadShopkeeperForMenu(out var state))
            {
                NativeUI.CreateText(root, "Waiting for merchant data...", new Rect(18, 65, 810, 40), 18);
                return;
            }

            bool ready = ShopkeeperAssetsReady && !StockBatchBusy;
            var search = MerchantField(root, _playerSearch ?? "", new Rect(18, 52, 350, 34), placeholder: "Filter");
            // Earnings, collection, and the stock filter share one toolbar.
            var earnings = CreateItemRowContent(root, Prefabs.Coins, "Earnings", new Rect(378, 49, 320, 40),
                new Rect(7, 4, NativeItemIconSize, NativeItemIconSize), new Rect(47, 0, 125, 40), 18, root);
            NativeUI.CreateText(earnings.Content, state.Coins.ToString("N0"), new Rect(176, 3, 136, 34), 18, null, Color.white, TextAnchor.MiddleRight);
            if (state.Coins > 0)
            {
                NativeUI.CreateButton(root, () =>
                {
                    int amount = Math.Min(state.Coins, ShopkeeperReceiveCapacity(Prefabs.Coins));
                    if (amount > 0) RequestShopkeeper(ShopkeeperOperation.WithdrawCoins, "", amount);
                }, "Collect", new Rect(706, 52, 124, 34),
                    ready && Math.Min(state.Coins, ShopkeeperReceiveCapacity(Prefabs.Coins)) > 0);
            }

            NativeUI.CreateText(root, "Stock", new Rect(600, 96, 92, 30), 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            NativeUI.CreateText(root, "Adjustment", new Rect(245, 96, 350, 30), 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            NativeUI.CreateText(root, "Price", new Rect(700, 96, 114, 30), 16, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            Transform content = CreateScrollView(root, new Rect(18, 129, 812, 279), 279, true,
                wheelStep: ShopkeeperRowPitch, snapToChildRows: true).content;
            ScrollView scroll = content.parent.GetComponent<ScrollView>();
            var empty = NativeUI.CreateText(content, "", new Rect(8, 8, 776, 36), 17, null, NativeSecondaryText, TextAnchor.MiddleCenter);

            var counts = ShopkeeperStockSources.Counts(Player.m_localPlayer);
            var prefabs = state.Listings.Select(row => row.Prefab)
                .Concat(counts.Keys.Where(prefab => prefab != Prefabs.Coins))
                .Concat(_stockDrafts.Where(pair => pair.Value.Delta != 0 || pair.Value.Price != null).Select(pair => pair.Key))
                .Distinct(StringComparer.Ordinal).OrderBy(prefab => state.Find(prefab) == null)
                .ThenBy(ItemLabel).ToArray();

            Button apply = NativeUI.CreateButton(root, ApplyPlayerStockEdits, "Apply", new Rect(630, 418, 200, 36), false);
            bool emptyListings = state.Listings.Any(row => row.Stock == 0 && row.SellPrice == 0 && ShopkeeperState.Supported(row.Prefab));
            var capacityFeedback = NativeUI.CreateText(root, "", new Rect(18, 423, 600, 30), 15);
            void Changed()
            {
                bool fits = CanFitStockDrafts();
                bool blocked = (state.Coins > 0 && ShopkeeperReceiveCapacity(Prefabs.Coins) == 0) ||
                    state.Listings.Any(row => row.Stock > 0 && ShopkeeperState.Supported(row.Prefab) && ShopkeeperReceiveCapacity(row.Prefab) == 0);
                capacityFeedback.text = !fits || blocked ? InventorySpaceMessage : "";
                SetButtonEnabled(apply, ready && fits && (emptyListings || _stockDrafts.Values.Any(d => d.Delta != 0 || d.Price != null)));
            }

            var rows = prefabs.Select((prefab, i) =>
            {
                var listing = state.Find(prefab);
                int stock = listing?.Stock ?? 0, price = listing?.SellPrice ?? 0;
                int owned = counts.TryGetValue(prefab, out int count) ? count : 0;
                bool supported = ShopkeeperState.Supported(prefab);
                int min = supported ? -Math.Min(stock, ShopkeeperReceiveCapacity(prefab)) : 0;
                int cap = supported ? Math.Min(owned, ShopkeeperState.DepositCapacity(prefab, stock)) : 0;
                var draft = DraftFor(prefab);
                // Never change the requested amount silently while a batch is running.
                int shownDelta = ready ? Mathf.Clamp(draft.Delta, min, cap) : 0;
                if (ready) draft.Delta = shownDelta;
                string name = ItemLabel(prefab);
                ItemRow row = CreateItemRowContent(content, prefab, name,
                    new Rect(4, 4 + i * ShopkeeperRowPitch, ShopkeeperRowWidth, 40),
                    new Rect(7, 4, NativeItemIconSize, NativeItemIconSize), new Rect(47, 0, 178, 40), 17, root);
                var stockText = NativeUI.CreateText(row.Content, ((long)stock + shownDelta).ToString("N0"),
                    new Rect(582, 0, 91, 40), 16, null, Color.white, TextAnchor.MiddleCenter);
                bool adjustable = ready && supported && (min != 0 || cap != 0);
                SliderControl slider = null;
                Button minus = null, plus = null;
                void Select(int value)
                {
                    if (!adjustable) return;
                    draft.Delta = Mathf.Clamp(value, min, cap);
                    slider?.Set(draft.Delta);
                    stockText.text = ((long)stock + draft.Delta).ToString("N0");
                    if (minus != null) SetButtonEnabled(minus, draft.Delta > min);
                    if (plus != null) SetButtonEnabled(plus, draft.Delta < cap);
                    Changed();
                }
                slider = CreateSignedSlider(row.Content, Select, shownDelta, min, Math.Max(1, cap),
                    new Rect(270, 8, 260, 24), selectableMaximum: ready ? cap : 0,
                    complete: !adjustable, formatCaption: value => ((long)stock + value).ToString("N0") + "/" + ((long)stock + cap).ToString("N0"),
                    tooltipParent: root, artwork: apply.targetGraphic as Image);
                slider.SetRange(shownDelta, min, Math.Max(1, cap), ready ? min : 0, ready ? cap : 0, !adjustable);
                slider.SetEnabled(adjustable);
                minus = CreateDecrementButton(row.Content, () => Select(
                    ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift) ? min : draft.Delta - 1),
                    new Rect(232, 5, 30, 30), adjustable && shownDelta > min);
                plus = CreateIncrementButton(row.Content, () => Select(
                    ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift) ? cap : draft.Delta + 1),
                    new Rect(538, 5, 30, 30), adjustable && shownDelta < cap);
                var field = MerchantField(row.Content, draft.Price ?? price.ToString(), new Rect(684, 5, 98, 30), true);
                field.interactable = ready && supported;
                field.onValueChanged.AddListener(value =>
                {
                    draft.Price = int.TryParse(value, out int n) && n == price ? null : value;
                    Changed();
                });
                return (Root: row.Root, Name: name);
            }).ToArray();

            void Filter(string value)
            {
                _playerSearch = value ?? "";
                int visible = scroll.LayoutRows(rows, row => row.Root,
                    row => row.Name.IndexOf(_playerSearch.Trim(), StringComparison.OrdinalIgnoreCase) >= 0,
                    new Rect(4, 4, ShopkeeperRowWidth, 40), ShopkeeperRowPitch);
                empty.gameObject.SetActive(visible == 0);
                empty.text = prefabs.Length == 0 ? "No eligible items in inventory or stock." : "No matching items.";
            }
            search.onValueChanged.AddListener(Filter);
            Filter(_playerSearch);
            Changed();
        }

        private bool CanFitStockDrafts() => CanFitInventoryChanges(_stockDrafts
            .Where(pair => pair.Value.Delta != 0)
            .Select(pair => new KeyValuePair<string, long>(pair.Key, -(long)pair.Value.Delta))
            .OrderBy(change => change.Value > 0), shopkeeperPayment: true, allowNearbyPayment: true);

        private void ApplyPlayerStockEdits()
        {
            if (!ShopkeeperAssetsReady || StockBatchBusy || !ReadShopkeeperForMenu(out var state)) return;
            if (!CanFitStockDrafts()) { RedrawShopkeeper(InventorySpaceMessage); return; }
            var edits = new List<StockEdit>();
            var counts = ShopkeeperStockSources.Counts(Player.m_localPlayer);
            foreach (var pair in _stockDrafts)
            {
                string prefab = pair.Key;
                var draft = pair.Value;
                var row = state.Find(prefab);
                if (draft.Delta == 0 && draft.Price == null && !(row != null && row.Stock == 0 && row.SellPrice == 0 && ShopkeeperState.Supported(prefab))) continue;
                int stock = row?.Stock ?? 0, price = row?.SellPrice ?? 0;
                int desiredPrice = price;
                if (draft.Price != null && (!int.TryParse(draft.Price, out desiredPrice) || !ShopkeeperState.Bounded(desiredPrice)))
                { RedrawShopkeeper("Invalid price: " + ItemLabel(prefab)); return; }
                if (!ShopkeeperState.Supported(prefab) || draft.Delta < -stock ||
                    draft.Delta > Math.Min((counts.TryGetValue(prefab, out int available) ? available : 0), ShopkeeperState.DepositCapacity(prefab, stock)))
                { RedrawShopkeeper("Stock or inventory changed: " + ItemLabel(prefab)); return; }
                if (draft.Delta != 0)
                    edits.Add(new StockEdit { Prefab = prefab, Operation = draft.Delta > 0 ? ShopkeeperOperation.DepositStock : ShopkeeperOperation.WithdrawStock, Quantity = Math.Abs(draft.Delta) });
                if (stock + draft.Delta == 0 && desiredPrice == 0 && row != null)
                    edits.Add(new StockEdit { Prefab = prefab, Operation = ShopkeeperOperation.Remove });
                else if (desiredPrice != price)
                    edits.Add(new StockEdit { Prefab = prefab, Operation = ShopkeeperOperation.Prices, Price = desiredPrice });
            }

            // Deposits first free inventory slots before withdrawals; prices are saved last.
            // Each edit uses the existing durable, server-authoritative transaction protocol.
            foreach (var edit in edits.OrderBy(edit => edit.Operation == ShopkeeperOperation.DepositStock ? 0 :
                edit.Operation == ShopkeeperOperation.WithdrawStock ? 1 : 2))
                _stockEdits.Enqueue(edit);
            if (_stockEdits.Count == 0) { _stockDrafts.Clear(); RedrawShopkeeper(""); return; }
            _stockBatchDeadline = Time.unscaledTime + 45f;
            _stockNextEditAt = Time.unscaledTime;
            RedrawShopkeeper("Applying changes...");
        }

        private void TickPlayerStockEdits()
        {
            if (!StockBatchBusy) return;
            if (!IsMenuOpen || _navigation.Page != MenuPage.PlayerStock || _shopkeeper == null ||
                !_shopkeeper.InRange(Player.m_localPlayer) || !_shopkeeper.IsOwner(Player.m_localPlayer))
            { ResetPlayerStockEditor(); return; }
            if (_stockActive != null) return;
            if (Time.unscaledTime >= _stockBatchDeadline)
            { _stockEdits.Clear(); RedrawShopkeeper("Stopped: transaction recovery pending."); return; }
            if (!ShopkeeperAssetsReady || State == null || Time.unscaledTime < _stockNextEditAt) return;
            _stockActive = _stockEdits.Dequeue();
            RequestShopkeeper(_stockActive.Operation, _stockActive.Prefab, _stockActive.Quantity, _stockActive.Price);
        }

        private string CompletePlayerStockEdit(string status)
        {
            if (_stockActive == null) return status;
            var edit = _stockActive;
            _stockActive = null;
            if (!string.IsNullOrEmpty(status))
            {
                _stockEdits.Clear();
                return "Stopped: " + status;
            }
            if (_stockDrafts.TryGetValue(edit.Prefab, out var draft))
            {
                if (edit.Operation == ShopkeeperOperation.DepositStock || edit.Operation == ShopkeeperOperation.WithdrawStock)
                    draft.Delta = 0;
                else
                    draft.Price = null;
            }
            _stockBatchDeadline = Time.unscaledTime + 45f;
            _stockNextEditAt = Time.unscaledTime + (RemoteClient ? .4f : 0f);
            if (_stockEdits.Count > 0) return "Applying changes...";
            _stockDrafts.Clear();
            return "Changes applied.";
        }
    }
}
