using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private GameObject _nativeRoot;
        private GameObject _nativeBody;
        private GameObject _nativeBackdrop;
        private GameObject _nativeNotice;
        private InputField _nativeSearchField;
        private bool _nativeDirty = true;
        private bool _nativeVisible;
        private float _nativeNextRefresh;
        private int _nativeStateRevision = -1;
        private int _nativeAvailabilityFingerprint;
        private bool _nativeStatePending;
        private bool _nativeStockDirty;
        private List<object> _nativeContent;
        private NativeProgressBar _nativeConstructionProgress;
        private Text _nativeRefreshTimer;
        private NativeCoinAmount _nativeWallet;
        private Text _nativeCommissionTimer;
        private NativeCoinAmount _nativeCartSummary;
        private Button _nativeCartButton;
        private Text _purchaseFeedback;
        private MenuPage _renderedPage;
        private MenuDialog _renderedDialog;
        private bool _renderedReview;
        private int? _contributionInventory;

        private string _nativeNoticeText;
        private readonly Dictionary<string, float> _nativeScrollPositions =
            new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _shopAmounts =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<InputField> _nativeQuantityFields = new List<InputField>();

        private const string CommodityScrollId = "commodity_list";

        private enum ScrollStyle
        {
            Default, Shop, Contributions, Ranking, CommodityList
        }

        // Creates a scroll area that remembers its position.
        private Transform AddScroll(Transform parent, Rect rect, float contentHeight, string id,
     bool backgroundVisible = true, ScrollStyle style = ScrollStyle.Default)
        {
            float step = style switch
            {
                ScrollStyle.Shop => ShopRowPitch,
                ScrollStyle.Contributions => ContributionStride,
                ScrollStyle.Ranking => 35f,
                ScrollStyle.CommodityList => 26f,
                _ => 36f
            };

            float speed = style is ScrollStyle.Ranking or ScrollStyle.CommodityList ? 20f : 6f;

            NativeListScroll scroll = CreateScroll(parent, rect, contentHeight,
                backgroundVisible, step, speed, style == ScrollStyle.Shop);

            scroll.gameObject.name = "Economy_Scroll_" + id;

            if (style != ScrollStyle.CommodityList)
            {
                if (_nativeScrollPositions.TryGetValue(id, out float position))
                {
                    scroll.verticalNormalizedPosition = position;
                }

                scroll.onValueChanged.AddListener(_ =>
                    _nativeScrollPositions[id] = scroll.verticalNormalizedPosition);
            }

            return scroll.content;
        }

        private Button AddButton(Transform parent, Rect rect, string caption, Action handler,
            bool enabled = true, bool rebuild = true, ButtonKind kind = ButtonKind.Normal)
        {
            Action callback = null;
            if (handler != null && !GalleryActive)
            {
                callback = () =>
                {
                    handler();
                    if (rebuild)
                    {
                        _nativeDirty = true;
                    }
                };
            }

            return CreateButton(parent, rect, caption, callback, enabled,
                kind != ButtonKind.Normal && !rebuild, kind);
        }

        private NativeQuantityStepper AddStepper(Transform parent, Rect rect, bool showStock,
            int amount, int minimum, int maximum, bool enabled, Action<int> changed)
        {
            var stepper = CreateStepper(parent, rect, showStock,
                amount, minimum, maximum, enabled, changed, GalleryActive);
            _nativeQuantityFields.Add(stepper.Field);
            return stepper;
        }

        private bool NativeMenuAvailable => !GUIManager.IsHeadless() &&
            GUIManager.Instance != null && GUIManager.CustomGUIFront != null;

        private void InitializeNativeMenu()
        {
            GUIManager.OnCustomGUIAvailable += ResetNativeMenu;
        }

        private void ResetNativeMenu()
        {
            if (_nativeRoot != null)
            {
                _nativeRoot.SetActive(false);
                Destroy(_nativeRoot);
            }
            if (_nativeNotice != null)
            {
                Destroy(_nativeNotice);
            }

            _nativeRoot = null;
            _nativeBackdrop = null;
            _nativeBody = null;
            _nativeNotice = null;
            ClearNativeContentReferences();
            _nativeVisible = false;
            _nativeContent = null;
            _nativeStockDirty = false;
            _nativeDirty = true;
            _nativeNoticeText = null;
        }

        private void ClearNativeContentReferences()
        {
            _nativeSearchField = null;
            _nativeCommodityList = null;
            _nativeCommodityTableParent = null;
            _nativeCommodityTable = null;
            _nativeCommodityOptions.Clear();
            _nativeRefreshTimer = null;
            _nativeWallet = null;
            _nativeCommissionTimer = null;
            _nativeConstructionProgress = null;
            _nativeCartSummary = null;
            _nativeCartButton = null;
            _nativeCartReset = null;
            _purchaseFeedback = null;
            _nativeCartConfirm = null;
            _contributionInventory = null;
            _nativeQuantityFields.Clear();
            _nativeStockRows.Clear();
        }

        private void DisposeNativeMenu()
        {
            GUIManager.OnCustomGUIAvailable -= ResetNativeMenu;
            ResetNativeMenu();
        }

        // Updates controls and delays rebuilds during input unless navigating.
        private void RefreshNativeMenu()
        {
            if (!NativeMenuAvailable)
            {
                if (_nativeRoot != null)
                {
                    ResetNativeMenu();
                }

                return;
            }
            bool open = IsMenuOpen && Player.m_localPlayer != null && Hud.instance != null;
            if (!open && _nativeRoot != null && _nativeRoot.activeSelf)
            {
                _nativeRoot.SetActive(false);
            }

            if (open && _nativeRoot == null)
            {
                CreateNativeRoot();
            }

            if (open && _nativeRoot != null && !_nativeRoot.activeSelf)
            {
                _nativeRoot.SetActive(true);
            }
            // Allow players to walk away to close the menu.

            if (open != _nativeVisible)
            {
                _nativeVisible = open;
                _nativeDirty = true;
            }
            int revision = RemoteClient ? _clientRevision : World.Revision;
            bool stateChanged = !GalleryActive && (_nativeStatePending || _nativeStateRevision != revision);
            if (stateChanged)
            {
                _nativeStatePending = false;
                _nativeStateRevision = revision;
                if (open && !_nativeDirty)
                {
                    if (_nativeContent == null || !_nativeContent.SequenceEqual(ReadMenuContent()))
                    {

                        _nativeDirty = true;
                    }
                    else if (_navigation.IsTrading)
                    {
                        _nativeStockDirty = true;
                    }
                }
            }
            // Delay row movement and rebuilds while the player is using controls.
            bool editingQuantity = false;
            for (int i = 0; open && i < _nativeQuantityFields.Count; i++)
            {

                if (_nativeQuantityFields[i] != null && _nativeQuantityFields[i].isFocused)
                {
                    editingQuantity = true;
                    break;
                }
            }

            bool navigationChanged = _renderedPage != _navigation.Page ||
                _renderedDialog != _navigation.ActiveDialog ||
                _renderedReview != _navigation.Has(MenuDialog.DepositReview);
            bool interacting = editingQuantity || (_nativeSearchField != null && _nativeSearchField.isFocused) ||
                Input.GetMouseButton(0);
            if (open && (_nativeDirty || navigationChanged) && (GalleryActive || navigationChanged || !interacting))
            {
                _nativeDirty = false;
                _nativeStockDirty = false;
                RebuildNativeWindow();
            }
            else if (open && _nativeStockDirty && !_nativeDirty && !interacting)
            {
                _nativeStockDirty = false;
                RefreshShopStock();
            }
            if (open)
            {
                FitWindow();
                RefreshPurchaseFeedback();
            }
            if (open && !GalleryActive && Time.unscaledTime >= _nativeNextRefresh)
            {
                _nativeNextRefresh = Time.unscaledTime + 0.35f;
                if (_nativeRefreshTimer != null && State != null)
                {
                    _nativeRefreshTimer.text = "Refresh in " + ShortRemaining(
                        Math.Max(0L, State.NextGlobalOfferRefreshUtcTicks - DateTime.UtcNow.Ticks));
                }

                if (_nativeCommissionTimer != null && State != null && Player.m_localPlayer != null)
                {
                    _nativeCommissionTimer.text = FormatCooldown(State.CooldownRemainingTicks(
                        _merchant, Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks,
                        ContractCooldownMinutes.Value));
                }

                if (_nativeConstructionProgress != null && State != null)
                {
                    MerchantState construction = State.FindMerchant(_merchant);
                    _nativeConstructionProgress.Set(ConstructionFraction(construction), ConstructionProgressLabel(construction));
                }
                RefreshCartFooter();
                if (_contributionInventory.HasValue && _navigation.ActiveDialog == MenuDialog.Contributions &&
                    !_navigation.Has(MenuDialog.DepositReview) && _contributionInventory.Value != ContributionInventory())
                {
                    _nativeDirty = true;
                }

                if (State != null && !IsMailbox && !IsLeaderboard && _navigation.ActiveDialog == MenuDialog.None)
                {
                    int fingerprint = AvailabilityFingerprint();
                    if (fingerprint != _nativeAvailabilityFingerprint)
                    {
                        _nativeAvailabilityFingerprint = fingerprint;
                        _nativeDirty = true;
                    }
                }
            }
            RenderNativeNotice();
        }

        private void FitWindow()
        {
            if (_nativeRoot == null)
            {
                return;
            }

            RectTransform rect = _nativeRoot.GetComponent<RectTransform>();
            RectTransform parent = rect.parent as RectTransform;
            if (parent == null || parent.rect.width <= 0f || parent.rect.height <= 0f)
            {
                return;
            }

            float scale = Mathf.Min(1.16f, Mathf.Min(parent.rect.width / (rect.rect.width + 40f),
                parent.rect.height / (rect.rect.height + 60f)));
            Vector3 target = Vector3.one * scale;
            if (rect.localScale != target)
            {
                rect.localScale = target;
            }
        }

        private void CreateNativeRoot()
        {
            Transform parent = GUIManager.CustomGUIFront.transform;
            _nativeRoot = new GameObject("Economy_Window", typeof(RectTransform));
            _nativeRoot.layer = parent.gameObject.layer;
            _nativeRoot.transform.SetParent(parent, false);
            RectTransform rect = _nativeRoot.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(880f, 700f);
        }

        private void RebuildNativeWindow()
        {
            if (_nativeRoot == null)
            {
                return;
            }

            if (_nativeBody != null)
            {
                if (_nativeCommodityList != null)
                {
                    var oldScroll = _nativeCommodityList.parent.GetComponent<ScrollRect>();
                    _nativeScrollPositions[CommodityScrollId] = oldScroll.verticalNormalizedPosition;
                }
                _nativeBody.SetActive(false);
                Destroy(_nativeBody);
            }
            ClearNativeContentReferences();
            bool development = IsDevelopment;
            float height = IsLeaderboard ? 700f : 670f;
            MerchantState merchant = development && MenuState != null ? MenuState.FindMerchant(_merchant) : null;
            bool maxDevelopment = merchant != null && merchant.Level >= Progression.MaximumTier;
            if (merchant != null)
            {
                height = (maxDevelopment ? 57f : 78f) + DevelopmentFrameHeight(merchant) + 30f;
                if (_navigation.Has(MenuDialog.Contributions) || _navigation.Has(MenuDialog.Upgrade))
                {
                    height = Mathf.Max(height, 670f);
                }

                if (!string.IsNullOrEmpty(_tradeMessage))
                {
                    height += 22f;
                }
            }
            float rootWidth = development && !_navigation.Has(MenuDialog.Contributions)
                ? (maxDevelopment ? 500f : 740f) : 880f;
            _nativeRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(rootWidth, height);
            if (IsMailbox)
            {
                if (_nativeBackdrop != null)
                {
                    _nativeBackdrop.SetActive(false);
                    Destroy(_nativeBackdrop);
                    _nativeBackdrop = null;
                }
            }
            else
            {
                if (_nativeBackdrop == null)
                {
                    _nativeBackdrop = GUIManager.Instance.CreateWoodpanel(_nativeRoot.transform,
                        new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, rootWidth, height, false);
                    _nativeBackdrop.name = "Economy_Backdrop";
                    _nativeBackdrop.transform.SetAsFirstSibling();
                }
                _nativeBackdrop.GetComponent<RectTransform>().sizeDelta = new Vector2(rootWidth, height);
            }
            _nativeBody = AddContainer(_nativeRoot.transform, new Rect(0f, 0f, 860f, 680f), false);
            _nativeBody.name = "Economy_Content";
            RectTransform rect = _nativeBody.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -10f);
            BuildWindow(_nativeBody.transform);
            _renderedPage = _navigation.Page;
            _renderedDialog = _navigation.ActiveDialog;
            _renderedReview = _navigation.Has(MenuDialog.DepositReview);
            if (GalleryActive)
            {
                MakeGalleryReadOnly(_nativeBody);
            }

            else
            {
                _nativeContent = ReadMenuContent();
                _nativeAvailabilityFingerprint = AvailabilityFingerprint();
            }
        }

        private void RenderNativeNotice()
        {
            if (_nativeVisible)
            {
                if (_nativeNotice != null)
                {
                    Destroy(_nativeNotice);
                }

                _nativeNotice = null;
                _nativeNoticeText = null;
                return;
            }
            if (_nativeNotice != null && Time.unscaledTime >= _eventUntil)
            {
                Destroy(_nativeNotice);
                _nativeNotice = null;
                _nativeNoticeText = null;
            }
            if (string.IsNullOrEmpty(_eventTitle) || Time.unscaledTime >= _eventUntil)
            {
                return;
            }

            string display = _eventTitle + "\n" + _eventDetail;
            if (_nativeNotice != null && _nativeNoticeText == display)
            {
                return;
            }

            if (_nativeNotice != null)
            {
                Destroy(_nativeNotice);
            }

            _nativeNotice = GUIManager.Instance.CreateWoodpanel(
                GUIManager.CustomGUIFront.transform,
                new Vector2(0.5f, 0.86f), new Vector2(0.5f, 0.86f),
                Vector2.zero, 560f, 90f, false);
            _nativeNotice.name = "Economy_Notice";
            AddText(_nativeNotice.transform, new Rect(12, 9, 536, 35), _eventTitle, 23, true, NativeHeadingColor);
            AddText(_nativeNotice.transform, new Rect(12, 44, 536, 33), _eventDetail, 16);
            _nativeNoticeText = display;
        }

        private static string ShortRemaining(long ticks)
        {
            long seconds = (long)Math.Ceiling(Math.Max(0L, ticks) / (double)TimeSpan.TicksPerSecond);
            if (seconds >= 3600)
            {

                return (seconds / 3600) + "h " + (seconds % 3600 / 60) + "m";
            }

            if (seconds >= 60)
            {
                long minutes = (seconds + 59) / 60;
                return minutes + (minutes == 1 ? " minute" : " minutes");
            }
            return seconds + (seconds == 1 ? " second" : " seconds");
        }

        private List<object> ReadMenuContent()
        {
            var content = new List<object> { _navigation.Page, _merchant, MenuState != null };
            if (MenuState == null || Player.m_localPlayer == null)
            {
                return content;
            }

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
                    {
                        content.Add(Tuning.Progression.HasRemoteTrading(MenuState.Tier(merchant)));
                    }
                }
                return content;
            }
            if (IsLeaderboard)
            {
                foreach (var entry in MenuState.LeaderEntries)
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
            {
                ReadTradingContent(content);
            }

            return content;
        }

        private void ReadTradingContent(List<object> content)
        {
            int tier = MenuState.Tier(_merchant);
            content.Add(tier);
            BountySpec contract = MenuPurchaseContract(_merchant);
            BountyOffer.AppendContent(content, contract);
            long player = Player.m_localPlayer.GetPlayerID();
            content.Add(!MenuRestrictionsRemoved && MenuState.CooldownRemainingTicks(_merchant, player,
                DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) > 0);
            content.Add(MenuRestrictionsRemoved);
            content.Add(SettlementBusy);
            content.Add(_commissionDepositToken != 0);
            if (contract?.Items != null)
            {
                AssignedContract assignment = MenuAssignment();
                foreach (BountyItem item in contract.Items)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    content.Add(assignment?.Deposited(item.Prefab) ?? 0);
                    if (_navigation.Has(MenuDialog.Contributions))
                    {
                        content.Add(assignment?.WithdrawableDeposit(item.Prefab, MenuRestrictionsRemoved) ?? 0);
                    }
                }
            }
            // Rebuild rows only when catalogue items change, not prices or stock.
            foreach (BuyListing listing in MerchantBuyCatalog.Eligible(_merchant, tier, MenuState))
            {
                content.Add(listing.Key);
                content.Add(listing.Premium);
            }
        }

        private void ReadDevelopmentContent(List<object> content)
        {
            MerchantState merchant = MenuState.FindMerchant(_merchant);
            content.Add(merchant.Level);
            content.Add(merchant.ConstructionEndsUtcTicks);
            content.Add(merchant.ConstructionStartedUtcTicks);
            content.Add(merchant.ConstructionTargetLevel);
            content.Add(MenuHighestUnlockedTier());
            content.Add(MenuRestrictionsRemoved);
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks > 0)
            {
                return;
            }

            bool editing = _navigation.Has(MenuDialog.Contributions);
            long player = Player.m_localPlayer.GetPlayerID();
            var items = editing
                ? MerchantUpgradeCatalog.AdjustmentItems(MenuState, merchant, player, merchant.Level, MenuRestrictionsRemoved)
                : MerchantUpgradeCatalog.ForLevel(merchant.Level);
            foreach (var item in items)
            {
                content.Add(item.Prefab);
                content.Add(EconomyState.ContributionTotal(merchant, item.Prefab));
                if (editing)
                {
                    content.Add(MenuState.AvailableContribution(merchant, player, item.Prefab, MenuRestrictionsRemoved));
                }
            }
            if (_navigation.Has(MenuDialog.Upgrade))
            {
                content.Add(ConstructionDurationLabel());
                foreach (Contribution entry in merchant.Contributions)
                {
                    if (entry == null || entry.Amount <= 0)
                    {
                        continue;
                    }

                    content.Add(entry.Prefab);
                    content.Add(entry.Amount);
                }
            }
        }

        private int AvailabilityFingerprint()
        {
            if (State == null || Player.m_localPlayer == null || IsMailbox || IsLeaderboard)
            {
                return 0;
            }

            if (IsDevelopment)
            {

                return HighestUnlockedTier(MenuRestrictionsRemoved);
            }

            int fingerprint = MailMode && CanPayPostage ? 2 : 0;
            if (_nativeCommissionTimer != null && State.CooldownRemainingTicks(_merchant,
                Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) <= 0)
            {

                fingerprint += 1;
            }

            return fingerprint;
        }
    }
}
