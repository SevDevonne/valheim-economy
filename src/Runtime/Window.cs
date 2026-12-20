using System.Linq;
using System;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using HarmonyLib;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    internal enum Notice
    {
        OrdersRefreshed, BountyReady, MerchantUpgraded
    }

    internal enum MenuPage
    {
        Closed, Commerce, Development, Leaderboard, Mailbox, PostalTrade, PlayerStock, PlayerAppearance, PlayerTrade, MerchantAppearance
    }

    [Flags]
    internal enum MenuDialog
    {
        None = 0,
        Settlement = 1,
        Upgrade = 2,
        Contributions = 4,
        DepositReview = 8,
        Cart = 16,
        StaleOffer = 32,
        PlayerPurchase = 64,
        ShopkeeperSales = 128
    }

    internal sealed class MenuNavigation
    {
        internal MenuPage Page
        {
            get; private set;
        }
        private MenuDialog _dialogs;
        internal bool IsOpen => Page != MenuPage.Closed;
        internal bool IsCommerce => Page == MenuPage.Commerce || Page == MenuPage.PostalTrade;
        internal bool Has(MenuDialog dialog) => (_dialogs & dialog) != MenuDialog.None;

        // Server warnings can cover other dialogs; dismiss the top one first.
        internal MenuDialog ActiveDialog => Has(MenuDialog.StaleOffer) ? MenuDialog.StaleOffer :
            Has(MenuDialog.ShopkeeperSales) ? MenuDialog.ShopkeeperSales :
            Has(MenuDialog.PlayerPurchase) ? MenuDialog.PlayerPurchase :
            Has(MenuDialog.Cart) ? MenuDialog.Cart : Has(MenuDialog.Contributions) ? MenuDialog.Contributions :
            Has(MenuDialog.Upgrade) ? MenuDialog.Upgrade : Has(MenuDialog.Settlement) ? MenuDialog.Settlement : MenuDialog.None;

        internal void Open(MenuPage page)
        {
            Page = page;
            _dialogs = MenuDialog.None;
        }

        internal void Set(MenuDialog dialog, bool visible)
        {
            if (visible)
            {
                _dialogs |= dialog;
            }
            else
            {
                _dialogs &= ~dialog;
                if ((dialog & MenuDialog.Contributions) != MenuDialog.None)
                {
                    _dialogs &= ~MenuDialog.DepositReview;
                }
            }
        }
    }

    public partial class Plugin
    {
        private Notification _nativeNotice;
        private const string CoinSound = "sfx_coins_placed";
        private const string UpgradeSound = "sfx_build_hammer_wood";
        private const string FallbackSound = "sfx_gui_craftitem_end";

        private string _eventTitle;
        private string _eventDetail;
        private float _eventUntil;

        private void RenderNativeNotice()
        {
            if (_window.Visible || Time.unscaledTime >= _eventUntil || string.IsNullOrEmpty(_eventTitle))
            {
                if (_nativeNotice != null && _nativeNotice.Root != null)
                {
                    Destroy(_nativeNotice.Root);
                }
                _nativeNotice = null;
                return;
            }

            if (_nativeNotice == null || _nativeNotice.Root == null)
            {
                _nativeNotice = CreateNotification(GUIManager.CustomGUIFront.transform, _eventTitle, _eventDetail);
                _nativeNotice.Root.name = "Economy_Notice";
            }
            else
            {
                _nativeNotice.SetTitle(_eventTitle);
                _nativeNotice.SetText(_eventDetail);
            }
        }

        private void PushNotice(Notice notice, string detail, float seconds)
        {
            string sound;
            switch (notice)
            {
                case Notice.OrdersRefreshed:
                    _eventTitle = "ORDERS REFRESHED";
                    sound = CoinSound;
                    break;
                case Notice.BountyReady:
                    _eventTitle = "BOUNTY READY";
                    sound = CoinSound;
                    break;
                case Notice.MerchantUpgraded:
                    _eventTitle = "MERCHANT UPGRADED";
                    sound = UpgradeSound;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(notice));
            }
            _eventDetail = detail;
            _eventUntil = Time.unscaledTime + seconds;
            PlayMerchantSound(sound);
        }

        // Use ZSFX without requiring UnityEngine.AudioModule.
        private static void PlayMerchantSound(string prefabName)
        {
            try
            {
                if (ZNetScene.instance == null || Player.m_localPlayer == null)
                {
                    return;
                }

                string[] candidates = { prefabName, CoinSound, FallbackSound };
                foreach (string candidate in candidates)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(candidate);
                    if (prefab == null)
                    {
                        continue;
                    }

                    Component sfx = prefab.GetComponentInChildren<ZSFX>(true);
                    if (sfx == null)
                    {
                        continue;
                    }

                    var field = sfx.GetType().GetField("m_audioClips", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    Array clips = field == null ? null : field.GetValue(sfx) as Array;
                    if (clips == null || clips.Length == 0)
                    {
                        continue;
                    }

                    Type audio = Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule");
                    if (audio == null)
                    {
                        return;
                    }
                    var play = audio.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "PlayClipAtPoint" && m.GetParameters().Length == 3);
                    if (play == null)
                    {
                        return;
                    }
                    play.Invoke(null, new object[] { clips.GetValue(0), Player.m_localPlayer.transform.position, 0.35f });
                    return;
                }
            }
            catch (Exception) { /* Optional notification audio. */ }
        }

        private const float MenuBodyWidth = 860f;
        private const float MenuWindowWidth = 880f;
        private const float MenuWindowHeight = 670f;
        private const float MenuTopInset = 10f;
        internal static bool IsInfoOpen => Instance != null && Instance.IsMenuOpen;
        internal static bool GuardMenuCamera => IsInfoOpen || (Instance != null && Time.unscaledTime < Instance._cameraReleaseAt);
        private float _cameraReleaseAt;
        internal static void OpenInfo(string merchant, bool upgrade, Transform anchor = null)
        {
            if (Instance != null)
            {
                Instance.ShowInfo(merchant, upgrade, anchor);
            }
        }

        internal static void CloseInfo()
        {
            if (Instance != null)
            {
                Instance.DismissDialog();
            }
        }

        private readonly MenuNavigation _navigation = new MenuNavigation();
        private bool IsMenuOpen => _navigation.IsOpen;
        private bool IsDevelopment => _navigation.Page == MenuPage.Development;
        private bool IsLeaderboard => _navigation.Page == MenuPage.Leaderboard;
        private bool IsMailbox => _navigation.Page == MenuPage.Mailbox;
        private Transform _interactionAnchor;
        private string _tradeMessage;
        private string _merchant;

        private void ShowInfo(string merchant, bool upgrade, Transform anchor)
        {

            if (RemoteClient)
            {
                _nextNetworkSync = 0f; // fetch freshly eligible contracts on open
            }

            _mailShopkeeperId = null;
            _mailDiscard = null;
            _mailSelected.Clear();
            _merchant = merchant;
            _interactionAnchor = anchor;
            if (!upgrade && anchor != null && anchor.GetComponent<EconomyTerminal>() is EconomyTerminal terminal && !terminal.IsLeaderboard && Chat.instance != null)
            {
                MerchantName label = anchor.GetComponent<MerchantName>();
                if (label != null)
                {
                    label.ClearSpeech();
                }
                else
                {
                    Chat.instance.ClearNpcText(anchor.gameObject);
                }
            }
            CancelCart();
            _shopAmounts.Clear();

            _navigation.Open(upgrade ? MenuPage.Development : MenuPage.Commerce);
            _window.InvalidatePage();
            _menuUpdatePending = true;
            _confirmedContract = null;
            _tradeMessage = _buyFeedback = null;
            _staleOfferRefundFailed = false;
            _contract = State == null ? null : CurrentContract();

        }

        private void CheckInteractionDistance()
        {
            if ((IsShopkeeperPage && !ShopkeeperSessionValid) ||
                (_navigation.Page == MenuPage.MerchantAppearance && !MerchantAppearanceSessionValid))
            {
                CloseMerchantWindow();
                return;
            }
            if (!IsMenuOpen || _interactionAnchor == null || Player.m_localPlayer == null)
            {
                return;
            }

            if ((Player.m_localPlayer.transform.position - _interactionAnchor.position).sqrMagnitude > MerchantAccess.InteractionRangeSquared)
            {
                CloseMerchantWindow();
            }
        }

        private void CloseMerchantWindow()
        {
            ResetShopkeeperNameRequest();
            ClearShopkeeperSalesDialog();
            ClearPlayerAppearancePreview();
            ResetPlayerStockEditor();
            Transform trader = _navigation.Page == MenuPage.Commerce ? _interactionAnchor : null;
            string merchant = _merchant;
            _cameraReleaseAt = Time.unscaledTime + .15f;
            _mailQuoteToken = 0;
            _navigation.Open(MenuPage.Closed);
            _interactionAnchor = null;
            _appearanceTerminal = null;
            _shopkeeper = null;
            _mailShopkeeperId = null;
            CancelCart();
            _shopAmounts.Clear();
            if (trader != null)
            {
                MerchantVisualController.SpeakAt(trader, merchant);
            }
        }
        private readonly NativeUI.Window _window = new NativeUI.Window(MenuBodyWidth, MenuWindowHeight + MenuTopInset, MenuTopInset);
        private Button _windowClose;
        private Text _windowTitle;
        private bool _menuUpdatePending = true;
        private int _nativeStateRevision = -1;
        private bool _nativeStatePending;
        private MenuDialog _renderedDialog;
        private bool _renderedReview;
        private readonly Dictionary<string, float> _nativeScrollPositions = new Dictionary<string, float>(StringComparer.Ordinal);

        private bool NativeMenuAvailable => !GUIManager.IsHeadless() && GUIManager.Instance != null && GUIManager.CustomGUIFront != null;

        private IDisposable _windowInput;

        private void InitializeNativeMenu()
        {
            if (!GUIManager.IsHeadless())
                _windowInput = UI.RegisterWindowInput(() => IsInfoOpen, () => GuardMenuCamera, CloseInfo);
            GUIManager.OnCustomGUIAvailable += ResetNativeMenu;
        }

        private void ResetNativeMenu()
        {
            ClearPlayerAppearancePreview();
            _window.Reset();
            if (_nativeNotice != null && _nativeNotice.Root != null)
                Destroy(_nativeNotice.Root);
            _nativeNotice = null;
            ClearOverlayReferences();
            _windowClose = null;
            _windowTitle = null;
            _menuUpdatePending = true;
        }

        private void DisposeNativeMenu()
        {
            _windowInput?.Dispose();
            _windowInput = null;
            GUIManager.OnCustomGUIAvailable -= ResetNativeMenu;
            ResetNativeMenu();
        }

        private void RefreshNativeMenu()
        {
            if (!NativeMenuAvailable)
            {
                if (_window.Root != null)
                    ResetNativeMenu();
                return;
            }
            bool open = IsMenuOpen && Player.m_localPlayer != null && Hud.instance != null;
            if (_window.Show(open, "Economy_Window", new Vector2(MenuWindowWidth, 700f)))
                _menuUpdatePending = true;
            int revision = RemoteClient ? _clientRevision : World.Revision;
            if (_nativeStatePending || _nativeStateRevision != revision)
            {
                _nativeStatePending = false;
                _nativeStateRevision = revision;
                if (open)
                    _menuUpdatePending = true;
            }
            if (open)
            {
                RefreshWindowContent();
                _window.Fit(1.16f, new Vector2(40f, 60f));
                _window.RefreshFrame();
                if (_window.Tick(.35f))
                    RefreshSharedAvailability();
            }
            RenderNativeNotice();
        }

        private void RefreshWindowContent()
        {
            bool ready = IsShopkeeperPage || _navigation.Page == MenuPage.MerchantAppearance || State != null;
            int page = (int)_navigation.Page;
            int variant = IsMailbox ? (int)CurrentMailboxView : ready ? 1 : 0;
            bool pageChanged = _window.NeedsPage(page, _merchant, variant);
            MenuDialog dialog = _navigation.ActiveDialog;
            bool review = _navigation.Has(MenuDialog.DepositReview);
            bool dialogChanged = _renderedDialog != dialog || _renderedReview != review;
            if (!_menuUpdatePending && !pageChanged && !dialogChanged)
                return;
            if (!pageChanged && !dialogChanged && UI.IsInteracting(_window.Root))
                return;
            _menuUpdatePending = false;
            _window.SetSize(_window.PageSize(page), !IsMailbox);
            if (pageChanged)
            { _windowClose = null; _windowTitle = null; }
            _window.RefreshPage(page, _merchant, variant, ready || IsMailbox);
            RefreshConfirmationOverlay(pageChanged, dialogChanged, dialog, review, ready);
            SetButtonEnabled(_windowClose, _navigation.ActiveDialog == MenuDialog.None);
            _renderedDialog = dialog;
            _renderedReview = review;
            _window.ObserveAvailability();
        }

        private void RefreshSharedAvailability()
        {
            bool editing = _navigation.ActiveDialog == MenuDialog.Contributions && !_navigation.Has(MenuDialog.DepositReview);
            if (_contributionInventory.HasValue && editing && _contributionInventory.Value != ContributionInventory())
                _menuUpdatePending = true;
            if (State != null && _navigation.ActiveDialog == MenuDialog.None && _window.ObserveAvailability())
                _menuUpdatePending = true;
        }

        private bool BuildEconomyHeader(Transform root, string title, Rect titleBounds, Rect closeBounds, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            _windowTitle = NativeUI.CreateText(root, title, titleBounds, 30, NativeUI.NativeHeadingFont(), NativeHeadingColor, alignment);
            _windowClose = NativeUI.CreateButton(root, CloseInfo, "X", closeBounds, _navigation.ActiveDialog == MenuDialog.None);
            if (State != null)
                return true;
            NativeUI.CreateText(root, "Connecting to the world economy server...", new Rect(30, 110, 790, 100), 21);
            return false;
        }

        private StepMarker[] AddTierMarkers(Transform parent, float x, float y, int current, Text hint, bool highlightNext = false) =>
            CreateMarkerGroup(parent, Progression.MaximumTier, current, new Vector2(x, y), NativeMarkerPitch, hint,
                tier => "Tier " + ToRoman(tier) + "  " + BountyCatalog.CommodityCount(_merchant, tier) + " commodities", highlightNext);

        private static float TierMarkerGroupWidth => (Progression.MaximumTier - 1) * NativeMarkerPitch + NativeMarkerSize;

        private static readonly string[] RomanTiers = { "?", "I", "II", "III", "IV", "V", "VI", "VII" };
        private static string ToRoman(int n) => n >= 1 && n < RomanTiers.Length ? RomanTiers[n] : "?";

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

    }
}
