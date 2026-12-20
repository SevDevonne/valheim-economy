using System;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private ShopkeeperSale[] _shopkeeperSales;
        private long _salesTotal, _salesPreviouslyCollected;
        private int _salesCollected, _salesRemaining, _salesPage;
        private bool _salesHistory;
        private Transform _salesDialogRoot;
        private static Sprite _salesHistoryIcon;
        private const int SalesPageSize = 40;

        private bool CanShowShopkeeperSales(string id) =>
            IsMenuOpen && _navigation.Page == MenuPage.PlayerStock && ShopkeeperSessionValid &&
            ShopkeeperOwner && ShopkeeperTargetId == id;

        private void ShowShopkeeperCollectionReceipt(string id, ShopkeeperSale[] sales,
            int collected, long previouslyCollected, int remaining)
        {
            if (!CanShowShopkeeperSales(id)) return;
            OpenShopkeeperSalesDialog(sales, history: false, collected: collected,
                previouslyCollected: previouslyCollected, remaining: remaining);
        }

        private void OpenShopkeeperSalesDialog(ShopkeeperSale[] sales, bool history,
            int collected = 0, long previouslyCollected = 0, int remaining = 0)
        {
            _shopkeeperSales = sales.OrderByDescending(sale => sale.UtcTicks).ToArray();
            _salesHistory = history;
            _salesCollected = collected;
            _salesPreviouslyCollected = previouslyCollected;
            _salesRemaining = remaining;
            _salesTotal = history ? sales.SelectMany(sale => sale.Lines).Sum(line => line.Total) :
                previouslyCollected + collected + remaining;
            _salesPage = 0;
            _salesDialogRoot = null;
            _navigation.Set(MenuDialog.ShopkeeperSales, true);
            _menuUpdatePending = true;
        }

        private void CreateShopkeeperHistoryButton(Transform root, bool ready)
        {
            var bounds = new Rect(794, 52, 36, 34);
            Sprite sprite = GUIManager.Instance.GetSprite("texts_icon") ??
                NativeSprite("texts_icon", ref _salesHistoryIcon);
            var button = NativeUI.CreateButton(root, () => RequestShopkeeper(ShopkeeperOperation.History),
                sprite == null ? "≡" : "", bounds, ready);
            if (sprite != null)
            {
                var icon = NativeUI.CreateImage(button.transform, sprite, new Rect(7, 6, 22, 22));
                icon.raycastTarget = false;
            }
            var tooltip = CreateRoundedTooltip(button.gameObject, root, "View sales history",
                new Rect(bounds.xMax - 160f, bounds.y - 28f, 160f, 24f));
            tooltip.Label.raycastTarget = false;
        }

        private void ClearShopkeeperSalesDialog()
        {
            _shopkeeperSales = null;
            _salesDialogRoot = null;
            _navigation.Set(MenuDialog.ShopkeeperSales, false);
        }

        private void DismissShopkeeperSalesDialog()
        {
            ClearShopkeeperSalesDialog();
            _menuUpdatePending = true;
        }

        private void BuildShopkeeperSalesDialog(Transform root)
        {
            if (_shopkeeperSales == null || _salesDialogRoot == root) return;
            _salesDialogRoot = root;

            const float width = 560f, height = 476f, listWidth = 520f, rowWidth = 498f;
            Transform modal = CreateWindowDialog(root, _salesHistory ? "Sales history" : "Sales receipt",
                new Rect((((RectTransform)root).sizeDelta.x - width) / 2f, 0, width, height), true);
            int pageCount = Math.Max(1, (_shopkeeperSales.Length + SalesPageSize - 1) / SalesPageSize);
            bool paging = pageCount > 1;
            bool partial = !_salesHistory && (_salesPreviouslyCollected > 0 || _salesRemaining > 0);
            float footerY = partial ? 342f : 373f;
            float listTop = paging ? 94f : 60f;
            float listHeight = footerY - listTop - 5f;
            var scroll = CreateScrollView(modal, new Rect(20, listTop, listWidth, listHeight),
                listHeight, false, wheelStep: 38f);
            Transform rows = scroll.content;

            long recorded = _shopkeeperSales.SelectMany(sale => sale.Lines).Sum(line => line.Total);
            long untracked = _salesHistory ? 0 : Math.Max(0, _salesTotal - recorded);
            Button prev = null, next = null;
            Text pageLabel = null;
            void RenderPage()
            {
                foreach (Transform child in rows)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
                float y = 0;
                DateTime? date = null;
                foreach (var sale in _shopkeeperSales.Skip(_salesPage * SalesPageSize).Take(SalesPageSize))
                {
                    DateTime time = new DateTime(sale.UtcTicks, DateTimeKind.Utc).ToLocalTime();
                    if (date != time.Date)
                    {
                        if (date.HasValue) y += 8;
                        NativeUI.CreateText(rows, time.ToString("d MMMM yyyy"), new Rect(4, y, rowWidth - 8, 30),
                            20, null, NativeHeadingColor);
                        y += 30;
                        date = time.Date;
                    }
                    NativeUI.CreateText(rows, time.ToString("HH:mm"), new Rect(8, y, rowWidth - 16, 25),
                        15, null, NativeSecondaryText);
                    y += 25;
                    foreach (var line in sale.Lines)
                    {
                        var row = CreateItemRowContent(rows, line.Prefab, ItemLabel(line.Prefab),
                            new Rect(4, y, rowWidth - 8, 36),
                            new Rect(70, 3, 30, 30), new Rect(108, 0, 248, 36), 17, root);
                        NativeUI.CreateText(row.Content, line.Quantity.ToString("N0"), new Rect(5, 0, 58, 36),
                            17, null, Color.white, TextAnchor.MiddleRight);
                        NativeUI.CreateText(row.Content, line.Total.ToString("N0"), new Rect(360, 0, 99, 36),
                            17, null, Color.white, TextAnchor.MiddleRight);
                        CreateItemIcon(row.Content, Prefabs.Coins, new Rect(465, 8, 20, 20));
                        y += 38;
                    }
                    y += 5;
                }
                if (untracked > 0 && _salesPage == pageCount - 1)
                {
                    NativeUI.CreateText(rows, "Earnings before sales history", new Rect(8, y, 330, 36),
                        16, null, NativeSecondaryText);
                    NativeUI.CreateText(rows, untracked.ToString("N0"), new Rect(350, y, 113, 36),
                        17, null, Color.white, TextAnchor.MiddleRight);
                    CreateItemIcon(rows, Prefabs.Coins, new Rect(469, y + 8, 20, 20));
                    y += 38;
                }
                if (y == 0)
                    NativeUI.CreateText(rows, "No sales recorded.", new Rect(4, 0, rowWidth - 8, 36),
                        17, null, NativeSecondaryText, TextAnchor.MiddleCenter);
                scroll.SetContentHeight(Math.Max(listHeight, y));
                scroll.verticalNormalizedPosition = 1f;
                if (paging)
                {
                    pageLabel.text = (_salesPage + 1) + " / " + pageCount;
                    SetButtonEnabled(prev, _salesPage > 0);
                    SetButtonEnabled(next, _salesPage + 1 < pageCount);
                }
            }

            if (paging)
            {
                prev = NativeUI.CreateButton(modal, () =>
                { if (_salesPage > 0) { _salesPage--; RenderPage(); } }, "<", new Rect(20, 60, 32, 30));
                next = NativeUI.CreateButton(modal, () =>
                { if (_salesPage + 1 < pageCount) { _salesPage++; RenderPage(); } },
                    ">", new Rect(width - 52, 60, 32, 30));
                pageLabel = NativeUI.CreateText(modal, "", new Rect(60, 60, width - 120, 30),
                    16, null, Color.white, TextAnchor.MiddleCenter);
            }

            NativeUI.AddDivider(modal, 20, footerY, width - 40);
            void Amount(string label, long amount, float y, int font)
            {
                NativeUI.CreateText(modal, label, new Rect(24, y, 300, 30), font);
                NativeUI.CreateText(modal, amount.ToString("N0"), new Rect(330, y, 178, 30),
                    font, null, Color.white, TextAnchor.MiddleRight);
                CreateItemIcon(modal, Prefabs.Coins, new Rect(514, y + 5, 20, 20));
            }
            Amount("Total", _salesTotal, footerY + 3, 19);
            if (partial)
            {
                Amount("Collected now", _salesCollected, footerY + 29, 15);
                Amount("Remaining", _salesRemaining, footerY + 53, 15);
            }
            CreatePrimaryButton(modal, DismissShopkeeperSalesDialog, "Okay", new Rect(20, height - 50f, width - 40, 30));
            RenderPage();
        }
    }
}
