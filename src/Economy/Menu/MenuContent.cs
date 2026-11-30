using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        /// <summary>
        /// Captures the visible data that cannot be updated by the existing live controls.
        /// </summary>
        private List<object> ReadMenuContent()
        {
            var content = new List<object> { _navigation.Page, _merchant, MenuState != null };
            if (MenuState == null || Player.m_localPlayer == null)
                return content;
            if (IsMailbox)
            {
                if (_mailInbox)
                {
                    foreach (MailItem item in VisibleMail())
                    {
                        content.Add(item.Prefab);
                        content.Add(item.Amount);
                        content.Add(Compatibility.Registered(item.Prefab));
                    }
                }
                else
                {
                    content.Add(ReadyMail > 0);
                    foreach (string merchant in EconomyState.Types)
                        content.Add(Tuning.Progression.HasRemoteTrading(MenuState.Tier(merchant)));
                }
                return content;
            }
            if (IsLeaderboard)
            {
                foreach (var entry in MenuState.LeaderEntries.Where(entry => entry != null))
                {
                    content.Add(entry.Player);
                    content.Add(entry.PlayerName);
                    if (_leaderCommodities)
                    {
                        content.Add(string.IsNullOrEmpty(_leaderCommodity)
                            ? entry.TradedItems : entry.TradedCommodityAmount(_leaderCommodity));
                    }
                    else
                    {
                        content.Add(entry.Merchant);
                        content.Add(entry.CoinsEarned);
                        content.Add(entry.Trades);
                        content.Add(entry.UpgradesStarted);
                        content.Add(entry.TradedItems);
                    }
                }
                return content;
            }
            if (IsDevelopment)
            {
                ReadDevelopmentContent(content);
                return content;
            }
            if (_navigation.IsTrading)
                ReadTradingContent(content);
            return content;
        }

        private void ReadTradingContent(List<object> content)
        {
            int tier = MenuState.Tier(_merchant);
            content.Add(tier);
            BountySpec contract = MenuPurchaseContract(_merchant);
            content.Add(BountyOffer.Fingerprint(contract));
            long player = Player.m_localPlayer.GetPlayerID();
            content.Add(!MenuTestMode && MenuState.CooldownRemainingTicks(_merchant, player,
                DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) > 0);
            content.Add(MenuTestMode);
            content.Add(SettlementBusy);
            content.Add(_commissionDepositToken != 0);
            if (contract?.Items != null)
            {
                AssignedContract assignment = MenuAssignment();
                foreach (BountyItem item in contract.Items)
                {
                    if (item == null)
                        continue;
                    content.Add(assignment?.Deposited(item.Prefab) ?? 0);
                    if (_navigation.Has(MenuDialog.Contributions))
                        content.Add(assignment?.WithdrawableDeposit(item.Prefab, MenuTestMode) ?? 0);
                }
            }
            // Catalog membership and prefab changes require new rows; price and stock do not.
            foreach (BuyListing listing in MerchantBuyCatalog.Eligible(_merchant, tier, MenuState))
            {
                content.Add(listing.Key);
                content.Add(listing.Premium);
            }
        }

        private void ReadDevelopmentContent(List<object> content)
        {
            MerchantState merchant = MenuState.Get(_merchant);
            content.Add(merchant.Level);
            content.Add(merchant.ConstructionEndsUtcTicks);
            content.Add(merchant.ConstructionStartedUtcTicks);
            content.Add(merchant.ConstructionTargetLevel);
            content.Add(MenuMaxUnlockedTier());
            content.Add(MenuTestMode);
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks > 0)
                return;
            bool editing = _navigation.Has(MenuDialog.Contributions);
            long player = Player.m_localPlayer.GetPlayerID();
            var items = editing
                ? MerchantUpgradeCatalog.AdjustmentItems(MenuState, _merchant, player, merchant.Level, MenuTestMode)
                : MerchantUpgradeCatalog.ForLevel(merchant.Level);
            foreach (var item in items)
            {
                content.Add(item.Prefab);
                content.Add(MenuState.Contributed(merchant, item.Prefab));
                if (editing)
                    content.Add(MenuState.WithdrawableAmount(merchant, player, item.Prefab, MenuTestMode));
            }
            if (_navigation.Has(MenuDialog.Upgrade))
            {
                content.Add(ConstructionDurationLabel());
                foreach (Contribution entry in merchant.Contributions)
                {
                    if (entry == null || entry.Amount <= 0)
                        continue;
                    content.Add(entry.Prefab);
                    content.Add(entry.Amount);
                }
            }
        }

        private int AvailabilityFingerprint()
        {
            if (State == null || Player.m_localPlayer == null || IsMailbox || IsLeaderboard)
                return 0;
            if (IsDevelopment)
                return MaxUnlockedTier();
            int fingerprint = MailMode && CanPayPostage ? 2 : 0;
            if (_nativeCommissionTimer != null && State.CooldownRemainingTicks(_merchant,
                Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) <= 0)
                fingerprint += 1;
            return fingerprint;
        }
    }
}
