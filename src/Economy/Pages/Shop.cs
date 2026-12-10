using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Linq;
using UnityEngine.UI;
using Jotunn.Managers;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void BuildWindow(Transform root)
        {
            if (IsMailbox)
            {
                BuildMailbox(root);
                return;
            }
            string merchantName = _merchant ?? "Merchant";
            MerchantState merchant = !IsLeaderboard && MenuState != null ? MenuState.FindMerchant(_merchant) : null;
            bool maxDevelopment = IsDevelopment && merchant != null && merchant.Level >= Progression.MaximumTier;
            float titleX = IsDevelopment ? (maxDevelopment ? 205f : 83f) : 17f;
            AddText(root, IsLeaderboard ? new Rect(78, 6, 704, 48) : new Rect(titleX, 6, 500, 48),
                IsLeaderboard ? "Leaderboard" : merchantName, 30, true, NativeHeadingColor,
                IsLeaderboard ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            bool modalOpen = _navigation.ActiveDialog != MenuDialog.None;
            AddButton(root, new Rect(IsDevelopment ? (maxDevelopment ? 608 : 720) : 792, 14, 50, 38), "X", CloseInfo, !modalOpen);

            if (MenuState == null)
            {
                AddText(root, new Rect(30, 110, 790, 100), "Connecting to the world economy server...", 21);
                return;
            }
            if (!IsLeaderboard && !IsDevelopment)
            {
                int current = merchant.Level;
                Text hint = AddText(root, new Rect(440, 48, 340, 19), "", 13, false, NativeSecondaryText, TextAnchor.MiddleRight);
                for (int tier = 1; tier <= Progression.MaximumTier; tier++)
                {
                    NativeTierMarker(root, new Rect(555 + (tier - 1) * 33, 22.5f, NativeTierIndicatorSize, NativeTierIndicatorSize), tier, current, hint);
                }
            }
            if (IsLeaderboard)
            {
                BuildNativeRanking(root);
            }
            else if (IsDevelopment)
            {
                BuildDevelopment(root, merchant);
            }
            else
            {
                BuildTrading(root, merchant);
            }

            if (!IsLeaderboard && !IsDevelopment)
            {
                _purchaseFeedback = AddText(root, new Rect(20, 628, 805, 24), "", 14);
                RefreshPurchaseFeedback();
            }
            else if (IsDevelopment && !string.IsNullOrEmpty(_tradeMessage))
            {
                float messageY = (maxDevelopment ? 57 : 78) + DevelopmentFrameHeight(merchant) + 3;
                AddText(root, new Rect(maxDevelopment ? 205 : 85, messageY,
                    maxDevelopment ? 450 : 690, 24), _tradeMessage, 15);
            }

            BuildPrompt(root);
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
            string message = active ? _buyFeedback : _tradeMessage ?? "";
            if (_purchaseFeedback.text != message)
            {
                _purchaseFeedback.text = message;
            }

            Color tint = active && _buyError ? NativeNegativeColor : Color.white;
            if (_purchaseFeedback.color != tint)
            {
                _purchaseFeedback.color = tint;
            }
        }

        private BountySpec MenuPurchaseContract(string merchant)
        {
            if (GalleryActive)
            {

                return BountyCatalog.FromAssignment(MenuState.Assigned(merchant, Player.m_localPlayer.GetPlayerID()));
            }

            if (State == null || Player.m_localPlayer == null)
            {

                return null;
            }

            return BountyCatalog.FromAssignment(ActivePurchaseCommission(merchant,
                Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks, RestrictionsRemoved));
        }

        private static bool MenuItemRequested(BountySpec contract, string prefab)
        {
            if (contract?.Items == null)
            {
                return false;
            }

            foreach (BountyItem item in contract.Items)
            {

                if (item != null && item.Prefab == prefab)
                {

                    return true;
                }
            }

            return false;
        }

        private const float ShopRowHeight = 36f;
        private const float ShopRowPitch = 40f;
        private const float ShopRowWidth = 436f;
        private const float ShopViewportHeight = 417f;
        private const float ShopNameX = 42f, ShopNameWidth = 158f;
        private const float ShopPriceX = 208f;
        private const float ShopCoinX = 282f;
        private const float ShopFooterX = 12f, ShopFooterWidth = 214f, ShopFooterY = 498f, ShopFooterHeight = 43f;
        private const float ShopMinusX = 304f, ShopStepperWidth = 128f;

        private void BuildTrading(Transform root, MerchantState merchant)
        {
            if (!GalleryActive)
            {
                EnsurePlayerCommissionAssignments();
            }

            Transform left = AddOutlinedPanel(root, new Rect(17, 78, 344, 549)).transform;
            Transform right = AddContainer(root, new Rect(373, 78, 470, 549), false).transform;
            AddOutlinedPanel(root, new Rect(373, 78, 470, 549));
            long player = Player.m_localPlayer.GetPlayerID();
            long cooldown = MenuState.CooldownRemainingTicks(_merchant, player, DateTime.UtcNow.Ticks,
                ContractCooldownMinutes.Value);
            if (!_navigation.Has(MenuDialog.Settlement))
            {
                _contract = MenuContract();
            }

            BountySpec contract = _contract;
            bool offerAvailable = (cooldown <= 0 || MenuRestrictionsRemoved) && contract != null && contract.Items != null;
            AddText(left, new Rect(13, 5, 308, 34),
                offerAvailable ? (contract.Grand ? "Grand Bounty" : "Bounty") : "Bounties", 26, true,
                NativeHeadingColor);
            if (offerAvailable && !GalleryActive && !MenuRestrictionsRemoved)
            {
                var assignment = CurrentAssignment();
                if (assignment != null && !assignment.MarketViewed && assignment.ContractId == contract.Id)
                {
                    if (RemoteClient)
                    {
                        SendMerchantRequest(Request.ViewBounty, _merchant, contract.Id, 0, null);
                    }
                    else if (State.MarkMarketViewed(_merchant, player, contract.Id, DateTime.UtcNow.Ticks))
                    {
                        Save();
                    }
                }
            }
            if (cooldown > 0 && !MenuRestrictionsRemoved)
            {
                AddText(left, new Rect(18, 112, 308, 42), "Next bounty pending", 21, true);
                _nativeCommissionTimer = AddText(left, new Rect(18, 165, 308, 35),
                    FormatCooldown(cooldown), 24, true);
            }
            else if (!offerAvailable)
            {
                AddText(left, new Rect(18, 102, 308, 55), "No bounty available.", 19);
            }

            else
            {
                int count = contract.Items.Length;
                RewardItemSpec[] rewardItems = contract.RewardItems == null
                    ? System.Array.Empty<RewardItemSpec>() : contract.RewardItems.Where(x => x != null && x.Amount > 0).ToArray();
                const float needsY = 63f, rewardHeaderHeight = 30f, gap = 8f, actionHeight = 43f;
                const float listsBottom = 488f;
                float listBudget = listsBottom - needsY - rewardHeaderHeight - actionHeight - 2f * gap;
                float rewardContent = (rewardItems.Length + 1) * 36f + 4f;
                float needsContent = count * 36f + 4f;
                // Reserve space for up to two reward rows.
                float needsHeight = Mathf.Min(needsContent, listBudget - Mathf.Min(rewardContent, 76f));
                float rewardViewport = Mathf.Min(rewardContent, listBudget - needsHeight);
                Transform needs = AddScroll(left, new Rect(11, needsY, 318, needsHeight),
                    needsContent, "commission_" + _merchant, false);
                AssignedContract assignment = MenuAssignment();
                int available = 0, required = 0;
                bool complete = true;
                for (int i = 0; i < count; ++i)
                {
                    BountyItem item = contract.Items[i];
                    if (item == null)
                    {
                        complete = false;
                        continue;
                    }
                    int have = assignment?.Deposited(item.Prefab) ?? 0;
                    complete &= have >= item.Amount;
                    required += item.Amount;
                    available += Math.Min(have, item.Amount);
                    AddItemRow(needs, new Rect(4, 2 + 36 * i, 301, 32), item.Prefab,
                        ItemLabel(item.Prefab), contract.Grand && item.Prefab == contract.PreferredPrefab
                            ? have.ToString("N0") + " / " + item.Amount.ToString("N0") : NativeRequirementQuantity(have, item.Amount),
                        fulfilled: have >= item.Amount, grand: contract.Grand && item.Prefab == contract.PreferredPrefab);
                }
                float contributeY = needsY + needsHeight + gap;
                if (complete)
                {
                    AddButton(left, new Rect(15, contributeY, 314, actionHeight), "Adjust Contributions", OpenCommissionContributionPicker,
                        _commissionDepositToken == 0 && !SettlementBusy);
                }
                else
                {
                    AddPrimaryButton(left, new Rect(15, contributeY, 314, actionHeight), "Adjust Contributions", OpenCommissionContributionPicker,
                        _commissionDepositToken == 0 && !SettlementBusy);
                }

                float rewardsY = contributeY + actionHeight + gap;
                AddText(left, new Rect(15, rewardsY, 308, rewardHeaderHeight),
                    "Rewards", 24, true, NativeHeadingColor);
                Transform rewardsList = AddScroll(left, new Rect(11, rewardsY + rewardHeaderHeight, 318, rewardViewport),
                    rewardContent, "rewards_" + _merchant, false);
                AddItemRow(rewardsList, new Rect(4, 2, 301, 32), Prefabs.Coins, "Coins", contract.RewardCoins.ToString("N0"));
                for (int i = 0; i < rewardItems.Length; ++i)
                {
                    RewardItemSpec reward = rewardItems[i];
                    AddItemRow(rewardsList, new Rect(4, 38 + i * 36f, 301, 32),
                        reward.Prefab, ItemLabel(reward.Prefab), reward.Amount.ToString("N0"));
                }
                float ratio = required <= 0 ? 0f : (float)available / required;
                if (complete)
                {
                    AddPrimaryButton(left, new Rect(15, 498, 314, 43), "Settle Bounty", OpenTradeConfirmation,
                        _commissionDepositToken == 0 && CheckTrade().Ready,
                        pulseCaption: !_navigation.Has(MenuDialog.Settlement) && !TradeSubmitted);
                }
                else
                {
                    NativeProgressFooter(left, new Rect(15, 498, 314, 43), ratio);
                }
            }

            int buyDiscount = Tuning.Progression.PurchaseDiscount(merchant.Level);
            AddText(right, new Rect(12, 5, 320, 34), buyDiscount > 0 ? "Buy Materials (" + buyDiscount + "% discount)" : "Buy Materials", 23, true,
                NativeHeadingColor);
            long refresh = Math.Max(0L, MenuState.NextGlobalOfferRefreshUtcTicks - DateTime.UtcNow.Ticks);
            _nativeRefreshTimer = AddText(right, new Rect(12, 40, 242, 27),
                "Refresh in " + ShortRemaining(refresh), 15);
            const float walletWidth = 146f, resetWidth = 31f, walletGap = 10f;
            const float shopEntriesRight = 8f + 4f + ShopRowWidth;
            float walletX = shopEntriesRight - walletWidth;
            _nativeWallet = AddCoins(right, new Rect(walletX, 34, walletWidth, 33), MenuInventoryAmount(Prefabs.Coins), CoinAmountLayout.Wallet);
            _nativeCartReset = NativeResetButton(right, new Rect(walletX - walletGap - resetWidth, 35, resetWidth, resetWidth), ResetCartSelection, false, false);
            BuyListing[] listings = MerchantBuyCatalog.Eligible(_merchant, merchant.Level, MenuState).ToArray();
            Transform rows = AddScroll(right, new Rect(8, 72, 454, ShopViewportHeight),
                listings.Length * ShopRowPitch + 4, "shop_" + _merchant, false, ScrollStyle.Shop);
            for (int i = 0; i < listings.Length; ++i)
            {
                BuildShopRow(rows, right, listings[i], i);
            }

            _nativeCartSummary = AddCoins(right, new Rect(ShopFooterX + 8f, ShopFooterY + 3f, ShopFooterWidth - 16f, ShopFooterHeight - 6f), 0, CoinAmountLayout.Total);
            _nativeCartButton = AddButton(right, new Rect(470f - ShopFooterX - ShopFooterWidth, ShopFooterY, ShopFooterWidth, ShopFooterHeight), "Buy", OpenCartConfirmation, false);
            RefreshShopStock();
        }

        private sealed class NativeStockRow
        {
            internal BuyListing Listing;
            internal string Key;
            internal GameObject Container;
            internal GameObject Details;
            internal Text Name;
            internal Image Icon;
            internal NativeCoinAmount Price;
            internal Text Unavailable;
            internal Text SoldOut;
            internal NativeQuantityStepper Stepper;
        }

        private readonly System.Collections.Generic.List<NativeStockRow> _nativeStockRows =
            new System.Collections.Generic.List<NativeStockRow>();

        private int BuyLimit(BuyListing listing)
        {
            if (MenuState == null || listing == null || MenuItemRequested(MenuPurchaseContract(listing.Merchant), listing.Prefab))
            {
                return 0;
            }

            int tier = MenuState.Tier(listing.Merchant);
            if (!MerchantBuyCatalog.IsUnlocked(listing, tier, MenuState))
            {
                return 0;
            }

            int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, MenuState);
            int stock = MenuState.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock);
            return StockLimit(stock, unit);
        }

        private static int StockLimit(int stock, int unit) =>
            Math.Max(0, Math.Min(Math.Min(stock, TransferLimits.MaximumCartQuantity), int.MaxValue / Math.Max(1, unit)));

        private void RefreshShopStock(bool forceText = false)
        {
            if (MenuState == null || IsDevelopment || IsLeaderboard)
            {
                return;
            }

            if (_nativeStockRows.Count == 0)
            {
                RefreshCartFooter();
                return;
            }
            string merchantId = _nativeStockRows[0].Listing.Merchant;
            int tier = MenuState.Tier(merchantId);
            BountySpec contract = MenuPurchaseContract(merchantId);
            int rowIndex = 0;
            var rows = _nativeStockRows.Select(row => new
            {
                Row = row,
                Blocked = MenuItemRequested(contract, row.Listing.Prefab),
                Stock = MenuState.AvailableStock(row.Listing.Merchant, row.Listing.Prefab, row.Listing.BaseStock)
            }).OrderBy(entry => entry.Blocked ? 2 : entry.Stock <= 0 ? 1 : 0);
            foreach (var entry in rows)
            {
                NativeStockRow row = entry.Row;
                if (row.Container == null)
                {
                    continue;
                }

                SetRect(row.Container, new Rect(4, 4 + rowIndex++ * ShopRowPitch, ShopRowWidth, ShopRowHeight));
                bool blocked = entry.Blocked;
                int stock = entry.Stock;
                bool soldOut = !blocked && stock <= 0;
                bool dimmed = blocked || soldOut;
                if (row.Details != null)
                {
                    row.Details.SetActive(!blocked);
                }

                if (row.Stepper != null)
                {
                    row.Stepper.Root.SetActive(!dimmed);
                }

                if (row.Unavailable != null)
                {
                    row.Unavailable.gameObject.SetActive(blocked);
                }

                if (row.SoldOut != null)
                {
                    row.SoldOut.gameObject.SetActive(soldOut);
                }

                if (row.Name != null)
                {
                    row.Name.color = dimmed ? NativeDisabledText : Color.white;
                }

                if (row.Icon != null)
                {
                    row.Icon.color = dimmed ? NativeDimIcon : Color.white;
                }

                if (row.Container.GetComponent<Image>() is Image background)
                {
                    background.color = dimmed ? NativeDimRowColor : NativeRowColor;
                }

                int unit = MerchantBuyCatalog.DiscountedUnitPrice(row.Listing, tier, MenuState);
                int limit = !blocked && MerchantBuyCatalog.IsUnlocked(row.Listing, tier, MenuState) ? StockLimit(stock, unit) : 0;
                int amount = _shopAmounts.TryGetValue(row.Key, out int selected)
                    ? Mathf.Clamp(selected, 0, limit) : 0;
                _shopAmounts[row.Key] = amount;
                row.Price?.Set(unit, dimmed);
                row.Stepper?.Set(amount, 0, limit, limit > 0 && !CheckoutBusy, forceText);
            }
            RefreshCartFooter();
        }

        private static void NativeFitShopName(Text label, Transform panel)
        {
            string fullName = label.text;
            label.resizeTextForBestFit = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.supportRichText = false;
            float fullWidth = label.preferredWidth;
            if (fullWidth <= ShopNameWidth - 3f)
            {
                return;
            }

            int length = fullName.Length;
            do
            {
                length--;
                label.text = fullName.Substring(0, length).TrimEnd() + "…";
            } while (length > 0 && label.preferredWidth > ShopNameWidth - 3f);

            label.raycastTarget = true;
            if (TryNativeTooltip(label.gameObject, fullName))
            {
                return;
            }
            // Compatibility fallback stays outside the masked scroll content.

            float tipWidth = Mathf.Clamp(fullWidth + 18f, 120f, 440f);
            NativeFallbackTooltip(label.gameObject, panel, new Rect(8, 40, tipWidth, 36),
                fullName, label.rectTransform);
        }

        private void BuildShopRow(Transform rows, Transform panel, BuyListing listing, int index)
        {
            string key = listing.Key;
            GameObject container = AddContainer(rows, new Rect(4, 4 + index * ShopRowPitch, ShopRowWidth, ShopRowHeight));
            Transform row = container.transform;
            Image rowIcon = AddIcon(row, new Rect(7, 4, 28, 28), listing.Prefab);
            Text rowName = AddText(row, new Rect(ShopNameX, 0, ShopNameWidth, ShopRowHeight), ItemLabel(listing.Prefab), 16);
            if (listing.Premium)
            {
                rowName.fontStyle = FontStyle.Italic;
            }

            NativeFitShopName(rowName, panel);
            GameObject details = AddContainer(row, new Rect(0, 0, ShopRowWidth, ShopRowHeight), false);
            NativeCoinAmount price = AddCoins(details.transform, new Rect(ShopPriceX - 4, 0,
                ShopCoinX + 18 - (ShopPriceX - 4), ShopRowHeight), 0, CoinAmountLayout.Price);
            Text unavailable = AddText(row, new Rect(ShopPriceX, 0, ShopRowWidth - ShopPriceX - 8, ShopRowHeight), "(Temporarily Unavailable)", 14, false, NativeSecondaryText, TextAnchor.MiddleRight);
            unavailable.fontStyle = FontStyle.Italic;
            unavailable.gameObject.SetActive(false);

            Text soldOut = AddText(details.transform, new Rect(ShopMinusX, 0, ShopRowWidth - ShopMinusX - 3, ShopRowHeight),
                "Sold out", 15, false, NativeSecondaryText, TextAnchor.MiddleCenter);
            soldOut.fontStyle = FontStyle.Italic;
            soldOut.gameObject.SetActive(false);
            NativeQuantityStepper stepper = AddStepper(details.transform, new Rect(ShopMinusX, 4, ShopStepperWidth, 28),
                true, 0, 0, 0, false, value =>
                {
                    if (CheckoutBusy)
                    {
                        return;
                    }

                    _shopAmounts[key] = value;
                    RefreshCartFooter();
                });
            _nativeStockRows.Add(new NativeStockRow
            {
                Listing = listing,
                Key = key,
                Container = container,
                Details = details,
                Name = rowName,
                Icon = rowIcon,
                Price = price,
                Unavailable = unavailable,
                SoldOut = soldOut,
                Stepper = stepper
            });
        }
    }
}
