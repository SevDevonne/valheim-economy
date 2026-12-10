using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        internal static int HighestUnlockedTier(bool restrictionsRemoved = false) =>
            Progression.HighestUnlockedTier(!restrictionsRemoved);

        private string ConstructionDurationLabel()
        {
            if (MenuRestrictionsRemoved)
            {

                return "Instant";
            }

            int minutes = MenuState.ConstructionMinutes;
            return minutes + (minutes == 1 ? " minute" : " minutes");
        }

        private int _pickerTier;
        private int[] _selectedUpgradeAmounts = System.Array.Empty<int>();
        private MerchantUpgradeResource[] _pickerItems = System.Array.Empty<MerchantUpgradeResource>();

        private void OpenContributionPicker()
        {
            if (MenuState == null || Player.m_localPlayer == null)
            {
                return;
            }

            var merchant = MenuState.FindMerchant(_merchant);
            _pickerTier = merchant.Level;
            _navigation.Set(MenuDialog.Contributions, true);
            _pickerItems = MerchantUpgradeCatalog.AdjustmentItems(MenuState, merchant,
                Player.m_localPlayer.GetPlayerID(), merchant.Level, MenuRestrictionsRemoved);
            _selectedUpgradeAmounts = new int[_pickerItems.Length];
        }

        private int UpgradeAmountLimit(MerchantState merchant, int i)
        {
            string prefab = _pickerItems[i].Prefab;
            int missing = MerchantUpgradeCatalog.RemainingAmount(MenuState, merchant, prefab);
            return MenuRestrictionsRemoved ? missing : Math.Min(missing, MenuInventoryAmount(prefab));
        }

        private int UpgradeWithdrawalLimit(MerchantState merchant, int i) =>
            MenuState.AvailableContribution(merchant, Player.m_localPlayer.GetPlayerID(), _pickerItems[i].Prefab, MenuRestrictionsRemoved);

        private void SubmitMaterialAdjustments()
        {
            if (GalleryActive)
            {
                return;
            }

            if (State == null || Player.m_localPlayer == null || ZNet.instance == null)
            {
                return;
            }

            var player = Player.m_localPlayer;
            var merchant = State.FindMerchant(_merchant);
            string[] names = _pickerItems.Select(x => x.Prefab).ToArray();
            int[] amounts = (int[])_selectedUpgradeAmounts.Clone();
            if (!UpgradeContributions.Validate(State, merchant, player.GetPlayerID(), _pickerTier, names, amounts, RestrictionsRemoved))
            {
                _tradeMessage = "Contribution records changed. Reopen the materials menu.";
                return;
            }
            if (RemoteClient)
            {
                SendMerchantRequest(Request.AdjustUpgrade, _merchant, string.Join("|", names), _pickerTier, amounts);
                _tradeMessage = "Submitting materials...";
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            string[] paymentNames = names.Where((name, i) => amounts[i] > 0).ToArray();
            int[] paymentAmounts = amounts.Where(n => n > 0).ToArray();
            if (!RestrictionsRemoved)
            {
                PaymentResult payment = TakePayment(paymentNames, paymentAmounts);
                _tradeMessage = PaymentMessage(payment);
                if (payment != PaymentResult.Paid)
                {
                    return;
                }
            }
            int[] refunds = null;
            if (!TryPersist(() => refunds = UpgradeContributions.Apply(State, merchant, player.GetPlayerID(), names, amounts, RestrictionsRemoved)))
            {
                _tradeMessage = RestrictionsRemoved ? SaveRejected : ReturnPayment(paymentNames, paymentAmounts);
                return;
            }
            DeliverTransactionRewards(player, names.Select((name, i) => new RewardItemSpec { Prefab = name, Amount = refunds[i] }),
                "WITHDRAWAL DELIVERY FAILURE: {0}");
            _tradeMessage = null;
        }

        private int _confirmedUpgradeTarget;

        private void OpenUpgradeConfirmation()
        {
            if (MenuState == null)
            {
                return;
            }

            MerchantState merchant = MenuState.FindMerchant(_merchant);
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks > 0)
            {
                return;
            }

            _confirmedUpgradeTarget = merchant.Level + 1;
            _navigation.Set(MenuDialog.Upgrade, true);
        }

        private bool UpgradeConfirmationCurrent(MerchantState merchant) => merchant != null &&
            _confirmedUpgradeTarget >= 2 && _confirmedUpgradeTarget <= Progression.MaximumTier &&
            merchant.Level + 1 == _confirmedUpgradeTarget && merchant.ConstructionEndsUtcTicks == 0L;

        private void BeginUpgrade()
        {
            if (GalleryActive)
            {
                return;
            }

            _navigation.Set(MenuDialog.Upgrade, false);
            if (State == null || ZNet.instance == null)
            {
                return;
            }

            MerchantState merchant = State.FindMerchant(_merchant);
            if (!UpgradeConfirmationCurrent(merchant))
            {
                _tradeMessage = "Merchant development changed. Review the current upgrade.";
                _nativeDirty = true;
                return;
            }
            if (RemoteClient)
            {
                SendMerchantRequest(Request.Upgrade, _merchant, "", _confirmedUpgradeTarget, null);
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            if (merchant.Level + 1 > HighestUnlockedTier(RestrictionsRemoved))
            {
                _tradeMessage = "Upgrade locked: requires " + Progression.GateLabel(merchant.Level + 1);
                return;
            }
            if (!MerchantUpgradeCatalog.HasRequiredMaterials(State, merchant))
            {
                return;
            }

            Player player = Player.m_localPlayer;
            bool saved = TryPersist(() => State.StartUpgrade(merchant, _confirmedUpgradeTarget,
                player == null ? 0L : player.GetPlayerID(), player == null ? null : player.GetPlayerName(),
                RestrictionsRemoved, BuildMinutes.Value, DateTime.UtcNow.Ticks));
            _tradeMessage = saved ? null : SaveRejected;
            _nativeDirty = true;
        }

        private float ConstructionFraction(MerchantState merchant)
        {
            long start = merchant.ConstructionStartedUtcTicks;
            long duration = merchant.ConstructionEndsUtcTicks - start;
            return duration <= 0 ? 1f : Mathf.Clamp01((float)((DateTime.UtcNow.Ticks - start) / (double)duration));
        }

        private string ConstructionProgressLabel(MerchantState merchant)
        {
            return ShortRemaining(merchant.ConstructionEndsUtcTicks - DateTime.UtcNow.Ticks) + " remaining";
        }

        private static float DevelopmentRequirementsHeight(int tier) => Mathf.Min(274, (MerchantUpgradeCatalog.ForLevel(tier).Length + 1) * 36 + 4);

        private const float DevelopmentRowsY = 47f;
        private const float DevelopmentSectionPadding = 12f;
        private static float DevelopmentUnlockY(int tier, bool building) =>
            building ? 132f : DevelopmentRowsY + DevelopmentRequirementsHeight(tier) + 8f + 43f + 2f * DevelopmentSectionPadding;

        private float DevelopmentFrameHeight(MerchantState merchant)
        {
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            if (tier == Progression.MaximumTier)
            {

                return 262f;
            }

            bool building = merchant.ConstructionEndsUtcTicks > 0;
            int target = tier + 1;
            float unlockY = DevelopmentUnlockY(tier, building);
            return unlockY + (building ? 0f : DevelopmentRowsY) + (Tuning.Progression.HasGrandBounties(target) || Tuning.Progression.PurchaseDiscount(target) > 0 ? 68f : 32f) + DevelopmentSectionPadding + (Tuning.Progression.HasThrivingEconomy(target) ? 36f : 0f);
        }

        private static bool UnlocksGrandBounties(int tier, int target) => !Tuning.Progression.HasGrandBounties(tier) && Tuning.Progression.HasGrandBounties(target);
        private static bool UnlocksThrivingEconomy(int tier, int target) => !Tuning.Progression.HasThrivingEconomy(tier) && Tuning.Progression.HasThrivingEconomy(target);
        private static bool UnlocksMailOrders(int tier, int target) => !Tuning.Progression.HasRemoteTrading(tier) && Tuning.Progression.HasRemoteTrading(target);

        private const string GrandBountiesDescription = "Occasional larger bounties with better rewards.";
        private string ThrivingEconomyDescription => MenuState?.MarketTuning?.Enabled == false
            ? "Dynamic economy disabled by server configuration."
            : "Prices and quantities adapt to player supply and demand.";
        private const string MailOrdersDescription = "Buy goods and complete bounties remotely through a mailbox.";

        private void BuildDevelopment(Transform root, MerchantState merchant)
        {
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            bool max = tier == Progression.MaximumTier;
            bool building = !max && merchant.ConstructionEndsUtcTicks > 0;
            int target = max ? tier : tier + 1;
            float frameWidth = max ? 450f : 694f;
            Rect frameRect = new Rect((860f - frameWidth) / 2f, max ? 57f : 78f, frameWidth, DevelopmentFrameHeight(merchant));
            Transform frame = AddContainer(root, frameRect, false).transform;
            if (!max)
            {
                AddText(frame, new Rect(15, 5, 163, 34), "Development", 24, true, NativeHeadingColor);
                AddText(frame, new Rect(185, 5, 36, 34), ToRoman(tier), 24, true, NativeHeadingColor, TextAnchor.MiddleCenter);
                AddText(frame, new Rect(224, 5, 30, 34), "→", 22, false, NativeHeadingColor, TextAnchor.MiddleCenter);
                AddText(frame, new Rect(257, 5, 42, 34), ToRoman(target), 24, true, NativeHeadingColor, TextAnchor.MiddleCenter);
            }
            Text tierHint = AddText(frame, new Rect(frameWidth - 364, max ? 22 : 29, 348, 15), "", 13, false, NativeSecondaryText, TextAnchor.MiddleRight);
            if (!max)
            {

                for (int i = 1; i <= Progression.MaximumTier; i++)
                {
                    NativeTierMarker(frame, new Rect(frameWidth - 246 + (i - 1) * 33, 11.5f, NativeTierIndicatorSize, NativeTierIndicatorSize), i, tier, tierHint, highlightNext: true);
                }
            }

            int currentCount = BountyCatalog.CommodityCount(_merchant, tier);
            int targetCount = BountyCatalog.CommodityCount(_merchant, target);
            int discount = Tuning.Progression.PurchaseDiscount(target);
            if (max)
            {
                for (int i = 1; i <= Progression.MaximumTier; i++)
                {
                    NativeTierMarker(frame, new Rect((frameWidth - (6f * 33f + NativeTierIndicatorSize)) / 2f + (i - 1) * 33f, 1.5f, NativeTierIndicatorSize, NativeTierIndicatorSize), i, tier, tierHint);
                }

                AddBenefitRow(frame, 15, 38, 420, "Bounty Tier", ToRoman(tier));
                AddBenefitRow(frame, 15, 74, 420, "Unique Commodities", currentCount.ToString("N0"));
                AddBenefitRow(frame, 15, 110, 420, "Purchase Discount", discount + "%");
                AddBenefitRow(frame, 15, 146, 420, "Grand Bounties", "", GrandBountiesDescription);
                AddBenefitRow(frame, 15, 182, 420, "Thriving Economy", "", ThrivingEconomyDescription);
                AddBenefitRow(frame, 15, 218, 420, MailOrderLabel, "", MailOrdersDescription);
                return;
            }
            float unlockY = DevelopmentUnlockY(tier, building);
            AddOutlinedPanel(frame, new Rect(0, 0, frameWidth, frameRect.height));
            if (building)
            {
                Rect bar = new Rect(15, 64, 664, 43);
                _nativeConstructionProgress = NativeProgress(frame, bar, ConstructionFraction(merchant), ConstructionProgressLabel(merchant));
            }
            else
            {
                bool complete = true;
                bool gated = target > MenuHighestUnlockedTier();
                float fraction = 0f;
                var resources = MerchantUpgradeCatalog.ForLevel(tier);
                int[] order = Enumerable.Range(0, resources.Length).OrderBy(i => resources[i].Prefab == Prefabs.Coins ? 0 : 1).ToArray();
                float height = DevelopmentRequirementsHeight(tier);
                Transform rows = AddScroll(frame, new Rect(11, DevelopmentRowsY, 671, height), (order.Length + 1) * 36 + 4, "upgrade_" + _merchant, false);
                NativeGate(rows, new Rect(4, 2, 653, 32), Progression.GateLabel(target).Replace("defeating ", "Defeat "), !gated, Progression.GateTrophy(target));
                for (int rowIndex = 0; rowIndex < order.Length; rowIndex++)
                {
                    int i = order[rowIndex];
                    int required = resources[i].Amount;
                    int contributed = MenuState.Contributed(merchant, resources[i].Prefab);
                    complete &= contributed >= required;
                    fraction += required <= 0 ? 1f : Mathf.Clamp01((float)contributed / required);
                    AddItemRow(rows, new Rect(4, 38 + rowIndex * 36, 653, 32), resources[i].Prefab, resources[i].Name, NativeRequirementQuantity(contributed, required), fulfilled: contributed >= required);
                }
                fraction = resources.Length == 0 ? 1f : fraction / resources.Length;
                float actionY = DevelopmentRowsY + height + 8;
                bool available = Player.m_localPlayer != null;
                AddButton(frame, new Rect(15, actionY, 327, 43), "Adjust Contributions", OpenContributionPicker, available);
                if (complete)
                {
                    AddPrimaryButton(frame, new Rect(350, actionY, 329, 43), "Upgrade", OpenUpgradeConfirmation, available && !gated, pulseCaption: true);
                }
                else
                {
                    NativeProgressFooter(frame, new Rect(350, actionY, 329, 43), fraction);
                }
            }
            if (!building)
            {
                unlockY -= 4f;
            }

            AddBenefitRow(frame, 15, unlockY, 327, "Unique Commodities", currentCount.ToString("N0") + "  →  " + targetCount.ToString("N0"));
            AddBenefitRow(frame, 350, unlockY, 329, "Bounty Tier", ToRoman(tier) + "  →  " + ToRoman(target));
            float featureY = unlockY + 36f;
            if (discount > 0)
            {
                AddBenefitRow(frame, 15, featureY, 327, "Purchase Discount", Tuning.Progression.PurchaseDiscount(tier) + "%  →  " + discount + "%");
            }

            if (Tuning.Progression.HasGrandBounties(target))
            {
                AddBenefitRow(frame, 350, featureY, 329, "Grand Bounties", UnlocksGrandBounties(tier, target) ? "Unlocked" : "", GrandBountiesDescription);
            }

            if (Tuning.Progression.HasThrivingEconomy(target))
            {
                featureY += 36f;
                bool showMail = Tuning.Progression.HasRemoteTrading(target);
                float featureWidth = showMail ? 327f : 329f;
                float featureX = showMail ? 15f : (frameWidth - featureWidth) / 2f;
                AddBenefitRow(frame, featureX, featureY, featureWidth, "Thriving Economy",
                    UnlocksThrivingEconomy(tier, target) ? "Unlocked" : "", ThrivingEconomyDescription);
                if (showMail)
                {
                    AddBenefitRow(frame, 350, featureY, 329, MailOrderLabel,
                        UnlocksMailOrders(tier, target) ? "Unlocked" : "", MailOrdersDescription);
                }
            }
        }

        private BountySpec _commissionDepositContract;
        private int[] _commissionDepositAmounts = System.Array.Empty<int>();
        private long _commissionDepositToken;

        private int CommissionDepositLimit(BountyItem item, AssignedContract assignment)
        {
            int remaining = BountyValidation.Outstanding(item, assignment);
            return MenuRestrictionsRemoved ? remaining : Math.Min(remaining, MenuInventoryAmount(item.Prefab));
        }

        private void OpenCommissionContributionPicker()
        {
            if (_commissionDepositToken != 0 || SettlementBusy || MenuAssignment() == null)
            {
                return;
            }

            _commissionDepositContract = BountyOffer.Copy(MenuContract());
            if (_commissionDepositContract == null)
            {
                return;
            }

            _commissionDepositAmounts = new int[_commissionDepositContract.Items.Length];
            _navigation.Set(MenuDialog.DepositReview, false);
            _tradeMessage = _buyFeedback = null;
            _navigation.Set(MenuDialog.Contributions, true);
        }

        private void SubmitCommissionDeposit()
        {
            if (GalleryActive || _commissionDepositToken != 0 || SettlementBusy || State == null || Player.m_localPlayer == null)
            {
                return;
            }

            var contract = CurrentContract();
            var assignment = CurrentAssignment();
            var amounts = (int[])_commissionDepositAmounts.Clone();
            if (!BountyOffer.SameContract(contract, _commissionDepositContract) || !BountyValidation.CanAdjustDeposit(assignment, contract, amounts, RestrictionsRemoved))
            {
                _navigation.Set(MenuDialog.Contributions, false);
                _staleOfferRefundFailed = false;
                _navigation.Set(MenuDialog.StaleOffer, true);
                return;
            }
            if (Enumerable.Range(0, amounts.Length).Any(i => amounts[i] > CommissionDepositLimit(contract.Items[i], assignment)))
            {
                _tradeMessage = "Materials changed. Review your contribution.";
                return;
            }
            _navigation.Set(MenuDialog.DepositReview, false);
            _navigation.Set(MenuDialog.Contributions, false);
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    return;
                }

                SendMerchantRequest(MailMode ? Request.MailDepositCommission : Request.DepositCommission, _merchant, BountyOffer.Fingerprint(_commissionDepositContract), 0, amounts);
                _commissionDepositToken = _requestSequence;
                return;
            }
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            if (MailMode)
            {
                string failure = MailLocations.CheckAccess(State, _merchant, Player.m_localPlayer.transform.position, out _, out _, RestrictionsRemoved);
                if (failure != null)
                {
                    _tradeMessage = failure;
                    _nativeDirty = true;
                    return;
                }
            }
            var tx = new PendingMerchantTransaction { Kind = Request.DepositCommission, Items = contract.Items.Select(x => x.Prefab).ToArray(), Amounts = amounts, Free = RestrictionsRemoved };
            TransactionPayment(tx, out var paymentNames, out var paymentAmounts);
            PaymentResult payment = TakePayment(paymentNames, paymentAmounts);
            _tradeMessage = PaymentMessage(payment);
            if (payment != PaymentResult.Paid)
            {
                return;
            }

            int[] refunds = null;
            if (!TryPersist(() => refunds = State.AdjustDeposit(assignment, contract, amounts, Player.m_localPlayer.GetPlayerName(), RestrictionsRemoved)))
            {
                _tradeMessage = ReturnPayment(paymentNames, paymentAmounts);
                return;
            }
            DeliverTransactionRewards(Player.m_localPlayer, refunds.Select((amount, i) => new RewardItemSpec { Prefab = contract.Items[i].Prefab, Amount = amount }),
                "BOUNTY WITHDRAWAL DELIVERY FAILURE: {0}");
            _tradeMessage = _buyFeedback = null;
            _nativeDirty = true;
        }

        private void BuildNativeCommissionDepositConfirmation(Transform root, BountySpec contract)
        {
            var changes = contract.Items.Select((item, i) =>
                new KeyValuePair<string, long>(item.Prefab, -((long)_commissionDepositAmounts[i])));
            NativeAccountingConfirmation(root, "Confirm Contributions", changes,
                () => _navigation.Set(MenuDialog.DepositReview, false), SubmitCommissionDeposit,
                _commissionDepositAmounts.Any(n => n != 0) && _commissionDepositToken == 0,
                includePostage: false);
        }

        private void BuildNativeUpgradeConfirmation(Transform root)
        {
            MerchantState merchant = MenuState.FindMerchant(_merchant);
            int tier = merchant.Level;
            int target = _confirmedUpgradeTarget;
            bool ready = merchant.Level < Progression.MaximumTier && merchant.ConstructionEndsUtcTicks == 0L && merchant.Level + 1 <= MenuHighestUnlockedTier() &&
                MerchantUpgradeCatalog.HasRequiredMaterials(MenuState, merchant);

            var materialEntries = merchant.Contributions.Where(x => x != null && x.Amount > 0)
                .OrderBy(x => x.Prefab == Prefabs.Coins ? 0 : 1).ThenByDescending(x => x.Amount).ThenBy(x => ItemLabel(x.Prefab), StringComparer.OrdinalIgnoreCase).ToArray();
            int discountCurrent = Tuning.Progression.PurchaseDiscount(tier);
            int discountTarget = Tuning.Progression.PurchaseDiscount(target);
            int currentCount = BountyCatalog.CommodityCount(_merchant, tier);
            int targetCount = BountyCatalog.CommodityCount(_merchant, target);
            int metaRows = 3 + (Tuning.Progression.HasGrandBounties(target) ? 1 : 0) + (discountTarget > 0 ? 1 : 0) +
                (Tuning.Progression.HasThrivingEconomy(target) ? 1 : 0) + (Tuning.Progression.HasRemoteTrading(target) ? 1 : 0);
            const float rowPitch = 36f;
            int totalRows = metaRows + materialEntries.Length;
            float listHeight = Mathf.Clamp(totalRows * rowPitch + 4f, 72f, 450f);
            float y = 53f + NativeBorderWidth + NativeDialogContentGap;
            float height = y + listHeight + NativeDialogFooterHeight;
            Transform modal = AddModal(root, "Upgrade", new Rect((860f - ConfirmationWidth) / 2f, 0, ConfirmationWidth, height));
            Transform rows = AddScroll(modal, new Rect(20, y, ConfirmationContentWidth, listHeight), totalRows * rowPitch + 4f, "accounting_upgrade", false);
            int rowIndex = 0;
            Action<string, string, string, string> addMeta = (label, left, right, tooltip) =>
            {
                AddBenefitRow(rows, 4, 2 + rowIndex * rowPitch, ConfirmationRowWidth, label,
                    string.IsNullOrEmpty(right) ? left : left + "  →  " + right, tooltip);
                rowIndex++;
            };
            addMeta("Bounty Tier", ToRoman(tier), ToRoman(target), null);
            addMeta("Unique Commodities", currentCount.ToString("N0"), targetCount.ToString("N0"), null);
            if (discountTarget > 0)
            {
                addMeta("Purchase Discount", discountCurrent + "%", discountTarget + "%", null);
            }

            if (Tuning.Progression.HasGrandBounties(target))
            {
                addMeta("Grand Bounties", UnlocksGrandBounties(tier, target) ? "Unlocked" : "", null, GrandBountiesDescription);
            }

            if (Tuning.Progression.HasThrivingEconomy(target))
            {
                addMeta("Thriving Economy", UnlocksThrivingEconomy(tier, target) ? "Unlocked" : "", null, ThrivingEconomyDescription);
            }

            if (Tuning.Progression.HasRemoteTrading(target))
            {
                addMeta(MailOrderLabel, UnlocksMailOrders(tier, target) ? "Unlocked" : "", null, MailOrdersDescription);
            }

            addMeta("Construction Time", ConstructionDurationLabel(), null, null);
            foreach (var entry in materialEntries)
            {
                NativeConfirmationItem(rows, rowIndex++, entry.Prefab, NativeSignedQuantity(-((long)entry.Amount)), upgrade: true);
            }

            NativeDialogActions(modal, ConfirmationWidth, height, () => _navigation.Set(MenuDialog.Upgrade, false), BeginUpgrade, ready);
        }
    }


}
