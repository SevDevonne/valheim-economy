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
        private void RegisterDevelopmentPage() => _window.RegisterPage((int)MenuPage.Development,
            MountDevelopmentPage, RefreshDevelopmentData, ClearDevelopmentControls, DevelopmentWindowSize,
            tick: RefreshConstructionProgress, availability: () => State == null ? 0 : HighestUnlockedTier(RestrictionsRemoved));

        private void MountDevelopmentPage(Transform root)
        {
            MerchantState merchant = State?.FindMerchant(_merchant);
            bool max = merchant != null && merchant.Level >= Progression.MaximumTier;
            if (!BuildEconomyHeader(root, _merchant ?? "Merchant", new Rect(max ? 205 : 83, 6, 500, 48),
                new Rect(max ? 608 : 720, 14, 50, 38)))
                return;
            BuildDevelopment(root, merchant);
            _developmentFeedback = NativeUI.CreateText(root, "", new Rect(0, 0, 1, 24), 15);
            RefreshDevelopmentFeedback(merchant);
        }

        private int MenuHighestUnlockedTier() => HighestUnlockedTier(RestrictionsRemoved);

        private Vector2 DevelopmentWindowSize()
        {
            float height = MenuWindowHeight;
            MerchantState merchant = State != null ? State.FindMerchant(_merchant) : null;
            bool maxDevelopment = merchant != null && merchant.Level >= Progression.MaximumTier;
            if (merchant != null)
            {
                height = (maxDevelopment ? 57f : 78f) + DevelopmentFrameHeight(merchant) + 30f;
                if (_navigation.Has(MenuDialog.Contributions) || _navigation.Has(MenuDialog.Upgrade))
                {
                    height = Mathf.Max(height, MenuWindowHeight);
                }

                if (!string.IsNullOrEmpty(_tradeMessage))
                {
                    height += 22f;
                }
            }
            float rootWidth = !_navigation.Has(MenuDialog.Contributions)
                ? (maxDevelopment ? 500f : 740f) : MenuWindowWidth;
            return new Vector2(rootWidth, height);
        }

        private bool ValidateUpgradePrompt()
        {
            if (!UpgradeConfirmationCurrent(State.FindMerchant(_merchant)))
            {
                _navigation.Set(MenuDialog.Upgrade, false);
                _tradeMessage = "Merchant development changed. Review the current upgrade.";
                _menuUpdatePending = true;
                return false;
            }
            return true;
        }

        private ProgressBar _nativeConstructionProgress;
        private Transform _developmentFrame;
        private Text _developmentFeedback, _developmentTier, _developmentTarget, _developmentHint;
        private GameObject _developmentHeading, _developmentOutline;
        private StepMarker[] _developmentMarkers;
        private ScrollView _developmentScroll;
        private Checkmark _developmentGate;
        private int _developmentGateTier;
        private Button _developmentAdjust, _developmentUpgrade;
        private ProgressBar _developmentProgress;
        private readonly Dictionary<string, ItemRow> _developmentRequirements = new Dictionary<string, ItemRow>(StringComparer.Ordinal);
        private readonly Dictionary<string, ValueRow> _developmentBenefits = new Dictionary<string, ValueRow>(StringComparer.Ordinal);

        private void ClearDevelopmentControls()
        {
            _nativeConstructionProgress = null;
            _developmentFrame = null;
            _developmentFeedback = _developmentTier = _developmentTarget = _developmentHint = null;
            _developmentHeading = _developmentOutline = null;
            _developmentMarkers = null;
            _developmentScroll = null;
            _developmentAdjust = _developmentUpgrade = null;
            _developmentProgress = null;
            _developmentGate = null;
            _developmentGateTier = 0;
            _developmentRequirements.Clear();
            _developmentBenefits.Clear();
        }

        private void RefreshDevelopmentData()
        {
            MerchantState merchant = State.FindMerchant(_merchant);
            if (_developmentFrame == null || merchant == null)
                return;
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            bool max = tier == Progression.MaximumTier;
            bool building = !max && merchant.ConstructionEndsUtcTicks > 0;
            int target = max ? tier : tier + 1;
            float width = max ? 450f : 694f;
            float height = DevelopmentFrameHeight(merchant);
            if (_windowTitle != null)
                NativeUI.SetRect(_windowTitle.gameObject, new Rect(max ? 205 : 83, 6, 500, 48));
            if (_windowClose != null)
                NativeUI.SetRect(_windowClose.gameObject, new Rect(max ? 608 : 720, 14, 50, 38));
            NativeUI.SetRect(_developmentFrame.gameObject, new Rect((MenuBodyWidth - width) / 2f, max ? 57f : 78f, width, height));
            NativeUI.SetRect(_developmentOutline, new Rect(0, 0, width, height));
            _developmentOutline.SetActive(!max);
            _developmentHeading.SetActive(!max);
            _developmentTier.text = ToRoman(tier);
            _developmentTarget.text = ToRoman(target);
            NativeUI.SetRect(_developmentHint.gameObject, new Rect(width - 364, max ? 22 : 29, 348, 15));
            float markerX = max ? (width - TierMarkerGroupWidth) / 2f : width - 246;
            foreach (StepMarker marker in _developmentMarkers)
            {
                marker.HighlightNext = !max;
                marker.Set(tier);
                NativeUI.SetRect(marker.Root, new Rect(markerX + (marker.Step - 1) * NativeMarkerPitch,
                    max ? 1.5f : 11.5f, NativeMarkerSize, NativeMarkerSize));
                SetTooltipText(marker.Root, "Tier " + ToRoman(marker.Step) + "  " + BountyCatalog.CommodityCount(_merchant, marker.Step) + " commodities");
            }
            _nativeConstructionProgress.Root.SetActive(building);
            bool requirements = !max && !building;
            _developmentScroll.gameObject.SetActive(requirements);
            _developmentAdjust.gameObject.SetActive(requirements);
            if (requirements)
                RefreshDevelopmentRequirements(merchant, tier, target);
            else
            {
                _developmentUpgrade.gameObject.SetActive(false);
                _developmentProgress.Root.SetActive(false);
            }
            if (building)
                RefreshConstructionProgress();
            RefreshDevelopmentBenefits(tier, target, building, max, width);
            RefreshDevelopmentFeedback(merchant);
        }

        private void RefreshDevelopmentFeedback(MerchantState merchant)
        {
            if (_developmentFeedback == null)
                return;
            bool max = merchant.Level >= Progression.MaximumTier;
            NativeUI.SetRect(_developmentFeedback.gameObject, new Rect(max ? 205 : 85,
                (max ? 57 : 78) + DevelopmentFrameHeight(merchant) + 3, max ? 450 : 690, 24));
            _developmentFeedback.text = _tradeMessage ?? "";
            _developmentFeedback.gameObject.SetActive(!string.IsNullOrEmpty(_tradeMessage));
        }

        private void RefreshConstructionProgress()
        {
            if (_nativeConstructionProgress != null && _nativeConstructionProgress.Root.activeSelf && State != null)
            {
                MerchantState construction = State.FindMerchant(_merchant);
                _nativeConstructionProgress.Set(ConstructionFraction(construction), ConstructionProgressLabel(construction));
            }
        }

        internal static int HighestUnlockedTier(bool restrictionsRemoved = false) =>
            Progression.HighestUnlockedTier(!restrictionsRemoved);

        private string ConstructionDurationLabel()
        {
            if (RestrictionsRemoved)
            {

                return "Instant";
            }

            int minutes = State.ConstructionMinutes;
            return minutes + (minutes == 1 ? " minute" : " minutes");
        }

        private int _pickerTier;
        private int[] _selectedUpgradeAmounts = System.Array.Empty<int>();
        private MerchantUpgradeResource[] _pickerItems = System.Array.Empty<MerchantUpgradeResource>();

        private void OpenContributionPicker()
        {
            if (State == null || Player.m_localPlayer == null)
            {
                return;
            }

            var merchant = State.FindMerchant(_merchant);
            _pickerTier = merchant.Level;
            _navigation.Set(MenuDialog.Contributions, true);
            _pickerItems = MerchantUpgradeCatalog.AdjustmentItems(State, merchant,
                Player.m_localPlayer.GetPlayerID(), merchant.Level, RestrictionsRemoved);
            _selectedUpgradeAmounts = new int[_pickerItems.Length];
        }

        private void BuildDevelopmentContributionPicker(Transform root)
        {
            MerchantState merchant = null;
            bool Prepare()
            {
                merchant = State == null || Player.m_localPlayer == null ? null : State.FindMerchant(_merchant);
                if (merchant != null && merchant.Level == _pickerTier && merchant.ConstructionEndsUtcTicks <= 0 &&
                    MerchantUpgradeCatalog.AdjustmentItems(State, merchant, Player.m_localPlayer.GetPlayerID(), merchant.Level, RestrictionsRemoved)
                        .Select(x => x.Prefab).SequenceEqual(_pickerItems.Select(x => x.Prefab)))
                    return true;
                _navigation.Set(MenuDialog.Contributions, false);
                return false;
            }
            BuildContributionPicker(root, _selectedUpgradeAmounts,
                _pickerItems.Select(item => (item.Prefab, item.Name, false)).ToArray(),
                Enumerable.Range(0, _pickerItems.Length).OrderBy(i => _pickerItems[i].Prefab == Prefabs.Coins ? 0 : 1).ToArray(),
                "contributions", Prepare, i =>
                {
                    string prefab = _pickerItems[i].Prefab;
                    return (-UpgradeWithdrawalLimit(merchant, i), UpgradeAmountLimit(merchant, i),
                        State.Contributed(merchant, prefab), MerchantUpgradeCatalog.RequiredAmount(merchant.Level, prefab));
                }, () =>
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    SubmitMaterialAdjustments();
                });
        }

        private int UpgradeAmountLimit(MerchantState merchant, int i)
        {
            string prefab = _pickerItems[i].Prefab;
            int missing = MerchantUpgradeCatalog.RemainingAmount(State, merchant, prefab);
            return RestrictionsRemoved ? missing : Math.Min(missing, InventoryAmount(prefab));
        }

        private int UpgradeWithdrawalLimit(MerchantState merchant, int i) =>
            State.AvailableContribution(merchant, Player.m_localPlayer.GetPlayerID(), _pickerItems[i].Prefab, RestrictionsRemoved);

        private int _confirmedUpgradeTarget;

        private void OpenUpgradeConfirmation()
        {
            if (State == null)
            {
                return;
            }

            MerchantState merchant = State.FindMerchant(_merchant);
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

        private static float DevelopmentRequirementsHeight(int tier) => Mathf.Min(274, (MerchantUpgradeCatalog.ForLevel(tier).Length + 1) * NativeRowPitch + NativeRowGap);

        private const float DevelopmentRowsY = 47f;
        private const float DevelopmentSectionPadding = NativePanelPadding;
        private static float DevelopmentUnlockY(int tier, bool building) =>
            building ? 132f : DevelopmentRowsY + DevelopmentRequirementsHeight(tier) + 8f + NativeActionHeight + 2f * DevelopmentSectionPadding;

        private float DevelopmentFrameHeight(MerchantState merchant)
        {
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            if (tier == Progression.MaximumTier)
            {

                return 298f;
            }

            bool building = merchant.ConstructionEndsUtcTicks > 0;
            int target = tier + 1;
            float unlockY = DevelopmentUnlockY(tier, building);
            return unlockY + (building ? 0f : DevelopmentRowsY) + (DevelopmentTuning.HasGrandBounties(target) || DevelopmentTuning.PurchaseDiscount(target) > 0 ? 68f : 32f) + DevelopmentSectionPadding + (ShowShopkeeperBenefit(target) ? 36f : 0f) + (DevelopmentTuning.HasRemoteTrading(target) ? 36f : 0f);
        }

        private static bool UnlocksGrandBounties(int tier, int target) => !DevelopmentTuning.HasGrandBounties(tier) && DevelopmentTuning.HasGrandBounties(target);
        // The first completed Tier V merchant permanently unlocks Shopkeepers
        // for the entire world. Other settlements then show the existing benefit.
        private static bool ShowShopkeeperBenefit(int target) =>
            State?.ShopkeeperUnlocked == true || DevelopmentTuning.HasShopkeepers(target);
        private static bool UnlocksShopkeeper(int tier, int target) =>
            State?.ShopkeeperUnlocked != true && !DevelopmentTuning.HasShopkeepers(tier) &&
            DevelopmentTuning.HasShopkeepers(target);
        private static bool UnlocksThrivingEconomy(int tier, int target) => !DevelopmentTuning.HasThrivingEconomy(tier) && DevelopmentTuning.HasThrivingEconomy(target);
        private static bool UnlocksMailOrders(int tier, int target) => !DevelopmentTuning.HasRemoteTrading(tier) && DevelopmentTuning.HasRemoteTrading(target);

        private const string GrandBountiesDescription = "Occasional larger bounties with better rewards.";
        private string ThrivingEconomyDescription => State?.MarketTuning?.Enabled == false
            ? "Dynamic economy disabled by server configuration."
            : "Prices and quantities adapt to player supply and demand.";
        private const string ShopkeeperDescription = "Build a Shopkeeper to sell your own items to other players.";
        private const string MailOrdersDescription = "Buy goods and complete bounties remotely through a mailbox.";

        private void BuildDevelopment(Transform root, MerchantState merchant)
        {
            Transform frame = _developmentFrame = NativeUI.CreatePanel(root, new Rect(83, 78, 694, 500), false).transform;
            Transform heading = NativeUI.CreatePanel(frame, new Rect(0, 0, 310, 40), false).transform;
            _developmentHeading = heading.gameObject;
            NativeUI.CreateText(heading, "Development", new Rect(15, 5, 163, 34), 24, NativeUI.NativeHeadingFont(), NativeHeadingColor);
            _developmentTier = NativeUI.CreateText(heading, "", new Rect(185, 5, 36, 34), 24, NativeUI.NativeHeadingFont(), NativeHeadingColor, TextAnchor.MiddleCenter);
            NativeUI.CreateText(heading, "→", new Rect(224, 5, 30, 34), 22, null, NativeHeadingColor, TextAnchor.MiddleCenter);
            _developmentTarget = NativeUI.CreateText(heading, "", new Rect(257, 5, 42, 34), 24, NativeUI.NativeHeadingFont(), NativeHeadingColor, TextAnchor.MiddleCenter);
            _developmentHint = NativeUI.CreateText(frame, "", new Rect(330, 29, 348, 15), 13, null, NativeSecondaryText, TextAnchor.MiddleRight);
            _developmentMarkers = AddTierMarkers(frame, 448, 11.5f, merchant.Level, _developmentHint, highlightNext: true);
            _developmentOutline = CreateOutlinedPanel(frame, new Rect(0, 0, 694, 500));
            _nativeConstructionProgress = CreateProgressBar(frame, 0, new Rect(15, 64, 664, NativeActionHeight), "");
            _developmentScroll = CreateScrollView(frame, new Rect(11, DevelopmentRowsY, 671, 274), 274, false,
                positions: _nativeScrollPositions, id: "upgrade_" + _merchant);
            _developmentAdjust = NativeUI.CreateButton(frame, OpenContributionPicker, "Adjust Contributions", new Rect(15, 0, 327, NativeActionHeight), false);
            Rect footer = new Rect(350, 0, 329, NativeActionHeight);
            _developmentUpgrade = CreatePrimaryButton(frame, OpenUpgradeConfirmation, "Upgrade", footer, false, pulseCaption: true);
            _developmentProgress = CreateProgressBar(frame, 0f, footer, "0% Complete");
            RefreshDevelopmentData();
        }

        private void RefreshDevelopmentRequirements(MerchantState merchant, int tier, int target)
        {
            Transform rows = _developmentScroll.content;
            var resources = MerchantUpgradeCatalog.ForLevel(tier).OrderBy(x => x.Prefab == Prefabs.Coins ? 0 : 1).ToArray();
            if (_developmentGateTier != target)
            {
                if (_developmentGate != null)
                    RemoveRow(_developmentGate.Root);
                _developmentGate = CreateCheckmark(rows, false, Progression.GateLabel(target).Replace("defeating ", "Defeat "),
                    new Rect(4, 2, 653, NativeRowHeight), Progression.GateTrophy(target));
                _developmentGateTier = target;
            }
            bool gated = target > MenuHighestUnlockedTier(), complete = true;
            _developmentGate.Set(!gated);
            float fraction = 0f;
            Rect RowRect(int i) => new Rect(4, 2 + (i + 1) * NativeRowPitch, 653, NativeRowHeight);
            ReconcileRows(_developmentRequirements, resources, resource => resource.Prefab,
                (resource, i) => CreateItemRowHandle(rows, resource.Prefab, resource.Name, "0", RowRect(i)),
                (row, resource, i) =>
                {
                    NativeUI.SetRect(row.Root, RowRect(i));
                    int contributed = State.Contributed(merchant, resource.Prefab), required = resource.Amount;
                    bool fulfilled = contributed >= required;
                    complete &= fulfilled;
                    fraction += required <= 0 ? 1f : Mathf.Clamp01((float)contributed / required);
                    row.Set(NativeRequirementQuantity(contributed, required), fulfilled, fulfilled ? NativeDisabledText : Color.white);
                }, row => row.Root);
            float height = DevelopmentRequirementsHeight(tier);
            ResizeScroll(_developmentScroll, new Rect(11, DevelopmentRowsY, 671, height), (resources.Length + 1) * NativeRowPitch + NativeRowGap);
            float actionY = DevelopmentRowsY + height + 8;
            NativeUI.SetRect(_developmentAdjust.gameObject, new Rect(15, actionY, 327, NativeActionHeight));
            Rect footer = new Rect(350, actionY, 329, NativeActionHeight);
            NativeUI.SetRect(_developmentUpgrade.gameObject, footer);
            NativeUI.SetRect(_developmentProgress.Root, footer);
            bool available = Player.m_localPlayer != null;
            SetButtonEnabled(_developmentAdjust, available);
            _developmentProgress.SetCompletion(resources.Length == 0 ? 1f : fraction / resources.Length, complete, _developmentUpgrade, available && !gated, showProgressWhenBlocked: true);
        }

        private void RefreshDevelopmentBenefits(int tier, int target, bool building, bool max, float width)
        {
            var visible = new HashSet<string>(StringComparer.Ordinal);
            void Row(string label, string value, float x, float y, float rowWidth, string tooltip = null)
            {
                Rect rect = new Rect(x, y, rowWidth, 32f);
                int size = rowWidth >= ConfirmationRowWidth ? 17 : 16;
                if (!_developmentBenefits.TryGetValue(label, out ValueRow row))
                    _developmentBenefits.Add(label, row = CreateValueRowHandle(_developmentFrame, label, value, rect,
                        size, tooltip, ConfirmationLeftPadding, ConfirmationRightPadding));
                else
                    row.Set(value, rect, size, tooltip);
                row.Content.gameObject.SetActive(true);
                visible.Add(label);
            }
            int currentCount = BountyCatalog.CommodityCount(_merchant, tier);
            int targetCount = BountyCatalog.CommodityCount(_merchant, target);
            int discount = DevelopmentTuning.PurchaseDiscount(target);
            if (max)
            {
                Row("Bounty Tier", ToRoman(tier), 15, 38, 420);
                Row("Unique Commodities", currentCount.ToString("N0"), 15, 74, 420);
                Row("Purchase Discount", discount + "%", 15, 110, 420);
                Row("Grand Bounties", "", 15, 146, 420, GrandBountiesDescription);
                Row("Shopkeeper", "", 15, 182, 420, ShopkeeperDescription);
                Row("Thriving Economy", "", 15, 218, 420, ThrivingEconomyDescription);
                Row(MailOrderLabel, "", 15, 254, 420, MailOrdersDescription);
            }
            else
            {
                float y = DevelopmentUnlockY(tier, building) - (building ? 0f : 4f);
                Row("Unique Commodities", currentCount.ToString("N0") + "  →  " + targetCount.ToString("N0"), 15, y, 327);
                Row("Bounty Tier", ToRoman(tier) + "  →  " + ToRoman(target), 350, y, 329);
                y += 36f;
                if (discount > 0)
                    Row("Purchase Discount", DevelopmentTuning.PurchaseDiscount(tier) + "%  →  " + discount + "%", 15, y, 327);
                if (DevelopmentTuning.HasGrandBounties(target))
                    Row("Grand Bounties", UnlocksGrandBounties(tier, target) ? "Unlocked" : "", 350, y, 329, GrandBountiesDescription);
                if (ShowShopkeeperBenefit(target))
                {
                    y += 36f;
                    bool thriving = DevelopmentTuning.HasThrivingEconomy(target);
                    Row("Shopkeeper", UnlocksShopkeeper(tier, target) ? "Unlocked" : "",
                        thriving ? 15f : (width - 329f) / 2f, y, thriving ? 327f : 329f, ShopkeeperDescription);
                    if (thriving)
                        Row("Thriving Economy", UnlocksThrivingEconomy(tier, target) ? "Unlocked" : "", 350, y, 329, ThrivingEconomyDescription);
                    if (DevelopmentTuning.HasRemoteTrading(target))
                        Row(MailOrderLabel, UnlocksMailOrders(tier, target) ? "Unlocked" : "", (width - 329f) / 2f, y + 36f, 329, MailOrdersDescription);
                }
            }
            foreach (var pair in _developmentBenefits)
                pair.Value.Content.gameObject.SetActive(visible.Contains(pair.Key));
        }

        private void BuildNativeUpgradeConfirmation(Transform root)
        {
            MerchantState merchant = State.FindMerchant(_merchant);
            int tier = merchant.Level;
            int target = _confirmedUpgradeTarget;
            bool ready = merchant.Level < Progression.MaximumTier && merchant.ConstructionEndsUtcTicks == 0L && merchant.Level + 1 <= MenuHighestUnlockedTier() &&
                MerchantUpgradeCatalog.HasRequiredMaterials(State, merchant);

            var materialEntries = merchant.Contributions.Where(x => x != null && x.Amount > 0)
                .OrderBy(x => x.Prefab == Prefabs.Coins ? 0 : 1).ThenByDescending(x => x.Amount).ThenBy(x => ItemLabel(x.Prefab), StringComparer.OrdinalIgnoreCase).ToArray();
            int discountCurrent = DevelopmentTuning.PurchaseDiscount(tier);
            int discountTarget = DevelopmentTuning.PurchaseDiscount(target);
            int currentCount = BountyCatalog.CommodityCount(_merchant, tier);
            int targetCount = BountyCatalog.CommodityCount(_merchant, target);
            var rows = new List<ConfirmationEntry>();
            void AddMeta(string label, string left, string right, string tooltip) =>
                rows.Add(new ConfirmationEntry("meta:" + label, label, string.IsNullOrEmpty(right) ? left : left + "  →  " + right,
                    tooltip: tooltip, metadata: true));
            AddMeta("Bounty Tier", ToRoman(tier), ToRoman(target), null);
            AddMeta("Unique Commodities", currentCount.ToString("N0"), targetCount.ToString("N0"), null);
            if (discountTarget > 0)
            {
                AddMeta("Purchase Discount", discountCurrent + "%", discountTarget + "%", null);
            }

            if (DevelopmentTuning.HasGrandBounties(target))
            {
                AddMeta("Grand Bounties", UnlocksGrandBounties(tier, target) ? "Unlocked" : "", null, GrandBountiesDescription);
            }

            if (ShowShopkeeperBenefit(target))
            {
                AddMeta("Shopkeeper", UnlocksShopkeeper(tier, target) ? "Unlocked" : "", null, ShopkeeperDescription);
            }

            if (DevelopmentTuning.HasThrivingEconomy(target))
            {
                AddMeta("Thriving Economy", UnlocksThrivingEconomy(tier, target) ? "Unlocked" : "", null, ThrivingEconomyDescription);
            }

            if (DevelopmentTuning.HasRemoteTrading(target))
            {
                AddMeta(MailOrderLabel, UnlocksMailOrders(tier, target) ? "Unlocked" : "", null, MailOrdersDescription);
            }

            AddMeta("Construction Time", ConstructionDurationLabel(), null, null);
            foreach (var entry in materialEntries)
                rows.Add(new ConfirmationEntry("material:" + entry.Prefab, ItemLabel(entry.Prefab), NativeSignedQuantity(-((long)entry.Amount)), entry.Prefab));
            ShowConfirmation(root, "Upgrade", rows, () => _navigation.Set(MenuDialog.Upgrade, false), BeginUpgrade, ready, "accounting_upgrade");
        }

    }


}
