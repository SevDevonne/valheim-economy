using ValeriusUI;
using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private ListDialog _confirmationList;

        private void ClearOverlayReferences()
        {
            if (_confirmationList != null && (_window.Page == null || _confirmationList.Root != _window.Page.transform))
                _confirmationList = null;
            _staleOfferText = null;
            _nativeCartConfirm = null;
            _contributionInventory = null;
            _contributionPrefabs = Array.Empty<string>();
            _refreshContributionPicker = null;
        }

        private void RefreshConfirmationOverlay(bool pageChanged, bool dialogChanged, MenuDialog dialog, bool review, bool ready)
        {
            bool picker = dialog == MenuDialog.Contributions && !review;
            if (pageChanged || dialogChanged || (_window.Overlay != null && dialog == MenuDialog.None) ||
                (_window.Overlay == null && dialog != MenuDialog.None && !IsMailbox))
            {
                _window.CloseOverlay();
                ClearOverlayReferences();
                if (dialog != MenuDialog.None && !IsMailbox)
                    BuildPrompt(_window.MountOverlay());
            }
            else if (ready && dialog != MenuDialog.None && !IsMailbox)
            {
                if (picker)
                    _refreshContributionPicker?.Invoke();
                else
                    BuildPrompt(_window.Overlay.transform);
            }
        }

        private void BuildPrompt(Transform root)
        {
            if (!IsMenuOpen || State == null || IsLeaderboard)
            {
                return;
            }

            switch (_navigation.ActiveDialog)
            {
                case MenuDialog.StaleOffer:
                    BuildNativeStaleOffer(root);
                    break;
                case MenuDialog.ShopkeeperSales:
                    BuildShopkeeperSalesDialog(root);
                    break;
                case MenuDialog.PlayerPurchase:
                    BuildPlayerPurchaseConfirmation(root);
                    break;
                case MenuDialog.Cart:
                    BuildNativeCartConfirmation(root);
                    break;
                case MenuDialog.Contributions:
                    if (IsDevelopment)
                        BuildDevelopmentContributionPicker(root);
                    else
                        BuildBountyContributionPicker(root);
                    break;
                case MenuDialog.Upgrade:
                    if (!ValidateUpgradePrompt())
                    {
                        return;
                    }
                    BuildNativeUpgradeConfirmation(root);
                    break;
                case MenuDialog.Settlement:
                    if (!ValidateSettlementPrompt())
                    {
                        return;
                    }
                    BuildNativeTradeConfirmation(root);
                    break;
            }
        }

        private void DismissDialog()
        {
            _menuUpdatePending = true;
            if (IsMailbox && _mailReceipt.Count > 0)
            {
                DismissMailReceipt();
                return;
            }
            if (IsMailbox && _mailDiscard != null)
            {
                _mailDiscard = null;
                return;
            }
            switch (_navigation.ActiveDialog)
            {
                case MenuDialog.Contributions:
                    if (_navigation.Has(MenuDialog.DepositReview) && MailMode)
                    {
                        _navigation.Set(MenuDialog.DepositReview, false);
                    }
                    else
                    {
                        _navigation.Set(MenuDialog.Contributions, false);
                    }

                    break;
                case MenuDialog.ShopkeeperSales:
                    DismissShopkeeperSalesDialog();
                    break;
                case MenuDialog.Settlement:
                    CancelTradeConfirmation();
                    break;
                case MenuDialog.None:
                    CloseMerchantWindow();
                    break;
                default:
                    _navigation.Set(_navigation.ActiveDialog, false);
                    break;
            }
        }

        private static Sprite _mailSprite;

        private Button NativeAccountingConfirmation(Transform root, string title,
            IEnumerable<KeyValuePair<string, long>> changes, Action cancel, Action execute,
            bool enabled, bool includePostage = false, bool receivedOnly = false)
        {
            var grouped = changes.Where(x => receivedOnly ? x.Value > 0 : x.Value != 0).GroupBy(x => new { x.Key, Positive = x.Value > 0 })
                .Select(g => new KeyValuePair<string, long>(g.Key.Key, g.Sum(x => x.Value)))
                .Where(x => x.Value != 0);
            var entries = grouped
                .OrderBy(x => x.Key == Prefabs.Coins ? 0 : 1)
                .ThenBy(x => x.Value > 0 ? 0 : 1)
                .ThenByDescending(x => Math.Abs(x.Value))
                .ThenBy(x => ItemLabel(x.Key), StringComparer.OrdinalIgnoreCase).ToArray();
            bool showPostage = includePostage && MailMode;
            if (showPostage && !entries.Any(x => x.Key == Prefabs.Coins))
            {

                entries = new[] { new KeyValuePair<string, long>(Prefabs.Coins, 0L) }.Concat(entries).ToArray();
            }

            var rows = entries.Select(entry => new ConfirmationEntry(entry.Key + (entry.Value < 0 ? ":debit" : ":credit"),
                ItemLabel(entry.Key), NativeSignedQuantity(entry.Value), entry.Key)).ToList();
            if (showPostage)
            {
                Sprite mail = GUIManager.Instance.GetSprite("mail");
                if (mail == null)
                    mail = NativeSprite("mail", ref _mailSprite);
                rows.Insert(entries.Count(x => x.Key == Prefabs.Coins), new ConfirmationEntry("postage", PostageLabel,
                    NativeSignedQuantity(RestrictionsRemoved ? 0 : -Postage) + " coins", icon: mail));
            }
            return ShowConfirmation(root, title, rows, receivedOnly ? null : cancel, execute,
                enabled && (!showPostage || CanPayPostage));
        }

        private Button ShowConfirmation(Transform root, string title, IReadOnlyList<ConfirmationEntry> rows,
            Action cancel, Action execute, bool enabled, string scrollId = null)
        {
            if (_confirmationList == null || _confirmationList.Root != root || _confirmationList.Title != title)
                _confirmationList = new ListDialog(root, title, rows, _nativeScrollPositions, !IsMailbox, cancel,
                    () => { execute?.Invoke(); _menuUpdatePending = true; }, enabled, scrollId);
            else
                _confirmationList.Set(rows, enabled);
            return _confirmationList.Confirm;
        }

        private const float ContributionWidth = 823f;
        private const float ContributionStride = NativeLargeRowHeight + 2f * NativeRowGap;
        private const float ContributionListWidth = ContributionWidth - 2f * NativeModalPadding;
        private const float ContributionRowWidth = ContributionListWidth - 18f;


        private QuantitySelector NativeContributionRow(Transform rows, int rowIndex, string prefab, string name,
    Func<int> deposited, Func<int> required, int min, int cap,
    int[] amounts, int index, Action changed, Image artwork, bool grand = false)
        {
            amounts[index] = Mathf.Clamp(amounts[index], min, cap);
            Transform row = CreateItemRowContent(rows, prefab, name,
                new Rect(4, 2 + rowIndex * ContributionStride, ContributionRowWidth, 40),
                new Rect(7, 6, NativeItemIconSize, NativeItemIconSize), new Rect(47, 0, 209, 40), 17,
                rows.parent.parent, grand ? NativeProgressColor : Color.white).Content;

            // Keep the numeric field and transaction values signed; the track represents the total.
            int maximum = Math.Max(cap, Math.Max(0, required() - deposited()));
            var selector = CreateSliderQuantitySelector(row, new Rect(286, 8, 304, 24), new Rect(614, 6, 144, 28), amounts[index], min, maximum, cap, deposited() >= required() && required() > 0, value => Math.Max(0L, (long)deposited() + value).ToString("N0") + " / " + required().ToString("N0"), rows.parent.parent, artwork, value =>
                {
                    amounts[index] = value;
                    changed?.Invoke();
                });
            SetContributionSlider(selector, amounts[index], min, cap, deposited(), required());
            return selector;
        }

        private static void SetContributionSlider(QuantitySelector selector, int amount, int min, int cap, int deposited, int required)
        {
            // Zero adjustment is the existing deposit. The left edge is zero total contributed.
            int visualMin = Math.Min(min, -deposited);
            int visualMax = Math.Max(cap, Math.Max(0, required - deposited));
            selector.SetSliderRange(amount, visualMin, visualMax, min, cap, deposited >= required && required > 0);
        }

        private int? _contributionInventory;
        private string[] _contributionPrefabs = Array.Empty<string>();
        private Action _refreshContributionPicker;

        private int ContributionInventory()
        {
            unchecked
            {
                int hash = 17 + (Player.m_localPlayer?.GetInventory()?.GetEmptySlots() ?? 0);
                foreach (string prefab in _contributionPrefabs)
                    hash = hash * 31 + InventoryAmount(prefab);
                return hash;
            }
        }

        private void BuildContributionPicker(Transform root, int[] amounts,
            (string Prefab, string Name, bool Highlight)[] items, int[] order, string scrollId,
            Func<bool> prepare, Func<int, (int Min, int Cap, int Deposited, int Required)> limits, Action execute)
        {
            if (!prepare())
                return;
            _contributionPrefabs = items.Select(item => item.Prefab).ToArray();
            _contributionInventory = ContributionInventory();
            var bounds = new (int Min, int Cap, int Deposited, int Required)[amounts.Length];
            void ReadLimits()
            {
                for (int i = 0; i < amounts.Length; i++)
                {
                    bounds[i] = limits(i);
                    amounts[i] = Mathf.Clamp(amounts[i], bounds[i].Min, bounds[i].Cap);
                }
            }
            ReadLimits();
            var dialog = new ListDialog(root, "Adjust Contributions", amounts.Length, _nativeScrollPositions,
                !IsMailbox, () => _navigation.Set(MenuDialog.Contributions, false), () =>
                {
                    if (amounts.Any(value => value != 0) && CanFitContributionChanges(_contributionPrefabs, amounts))
                        execute();
                    _menuUpdatePending = true;
                }, amounts.Any(value => value != 0), scrollId,
                "Confirm", ContributionWidth, 92f, 388f, ContributionStride, 58f, true, wheelStep: ContributionStride);
            Transform modal = dialog.Content;
            Button addAll = null;
            var capacityFeedback = NativeUI.CreateText(modal, "", new Rect(20, 55, ContributionWidth - 40, 30), 15);
            var steppers = new QuantitySelector[amounts.Length];
            void Changed()
            {
                bool fits = CanFitContributionChanges(_contributionPrefabs, amounts);
                capacityFeedback.text = fits ? "" : InventorySpaceMessage;
                SetButtonEnabled(dialog.Confirm, fits && amounts.Any(value => value != 0));
                SetButtonEnabled(addAll, Enumerable.Range(0, amounts.Length).Any(i => bounds[i].Cap > 0 && amounts[i] < bounds[i].Cap));
            }
            void RefreshRows()
            {
                ReadLimits();
                for (int i = 0; i < amounts.Length; i++)
                {
                    var b = bounds[i];
                    SetContributionSlider(steppers[i], amounts[i], b.Min, b.Cap, b.Deposited, b.Required);
                }
                _contributionInventory = ContributionInventory();
                Changed();
            }
            CreateResetButton(modal, () =>
            {
                foreach (var stepper in steppers)
                    stepper.Select(0, true);
            }, new Rect(ContributionWidth - 264, 15, 43, 35));
            addAll = NativeUI.CreateButton(modal, () =>
            {
                if (!prepare())
                    return;
                RefreshRows();
                for (int i = 0; i < amounts.Length; i++)
                    steppers[i].Select(bounds[i].Cap, true);
            }, "Add All", new Rect(ContributionWidth - 215, 15, 194, 35));
            Image artwork = addAll != null ? addAll.targetGraphic as Image : null;
            for (int rowIndex = 0; rowIndex < order.Length; rowIndex++)
            {
                int i = order[rowIndex];
                var item = items[i];
                steppers[i] = NativeContributionRow(dialog.Rows, rowIndex, item.Prefab, item.Name,
                    () => bounds[i].Deposited, () => bounds[i].Required, bounds[i].Min, bounds[i].Cap,
                    amounts, i, Changed, artwork, item.Highlight);
            }
            _refreshContributionPicker = () =>
            {
                if (prepare())
                    RefreshRows();
            };
            Changed();
        }
    }
}
