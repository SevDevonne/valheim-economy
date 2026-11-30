using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static readonly System.Random DialogueRng = new System.Random();

        internal static bool IsInfoOpen => Instance != null && Instance.IsMenuOpen;
        internal static bool GuardMenuCamera => IsInfoOpen || (Instance != null && Time.unscaledTime < Instance._cameraReleaseAt);
        private float _cameraReleaseAt;
        private static void SpeakAt(Transform target, string merchant)
        {
            if (target == null || Chat.instance == null)
                return;
            if (!MerchantIdentity.TryParse(merchant, out MerchantId id))
                return;
            var lines = Tuning.Dialogue.Lines[id];
            string line = lines[DialogueRng.Next(lines.Count)];
            MerchantName label = target.GetComponent<MerchantName>();
            if (label != null)
                label.Speak(line);
            else
                Chat.instance.SetNpcText(target.gameObject, Vector3.up * 1.45f, 15f, 4.5f,
                    MerchantIdentity.DisplayName(merchant) + " Trader", line, false);
        }

        internal static void OpenInfo(string merchant, bool upgrade, Transform anchor = null)
        {
            if (Instance != null)
                Instance.ShowInfo(merchant, upgrade, anchor);
        }

        internal static void CloseInfo()
        {
            if (Instance != null)
            {
                if (Instance.GalleryActive)
                {
                    if (!Instance._galleryAwaitConsole && !global::Console.IsVisible())
                        Instance.CloseGallery();
                    return;
                }
                Instance.DismissDialog();
            }
        }

        /// <summary>
        /// Dismisses the topmost dialog before closing the merchant window.
        /// </summary>
        private void DismissDialog()
        {
            _nativeDirty = true;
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
                        _navigation.Set(MenuDialog.DepositReview, false);
                    else
                        _navigation.Set(MenuDialog.Contributions, false);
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

        private EconomyState MenuState => _galleryState ?? State;
        private bool MenuTestMode => !GalleryActive && TestModeActive;
        private int MenuMaxUnlockedTier() => GalleryActive ? (_galleryIndex == 4 ? 3 : Progression.MaximumTier) : MaxUnlockedTier();
        private int MenuInventoryAmount(string prefab) => GalleryActive
            ? (_galleryInventory.TryGetValue(prefab, out int amount) ? amount : 0) : InventoryAmount(prefab);
        private AssignedContract MenuAssignment() => GalleryActive
            ? MenuState.Assigned(_merchant, Player.m_localPlayer.GetPlayerID()) : CurrentAssignment();
        private BountySpec MenuContract() => GalleryActive ? BountyCatalog.FromAssignment(MenuAssignment()) : CurrentContract();

        private readonly MenuNavigation _navigation = new MenuNavigation();
        private bool IsMenuOpen => _navigation.IsOpen;
        private bool IsDevelopment => _navigation.Page == MenuPage.Development;
        private bool IsLeaderboard => _navigation.Page == MenuPage.Leaderboard;
        private bool IsMailbox => _navigation.Page == MenuPage.Mailbox;
        private Transform _interactionAnchor;
        private bool _staleOfferRefundFailed;
        private string _tradeMessage;
        private string _merchant;

        /// <summary>
        /// Starts a fresh merchant session and resets its selection and dialogs.
        /// </summary>
        private void ShowInfo(string merchant, bool upgrade, Transform anchor)
        {
            if (GalleryActive)
                CloseGallery();
            if (RemoteClient)
                _nextNetworkSync = 0f; // fetch freshly eligible contracts on open
            _mailDiscard = null;
            _mailSelected.Clear();
            _merchant = merchant;
            _interactionAnchor = anchor;
            if (!upgrade && anchor != null && anchor.GetComponent<MerchantTerminal>() != null && Chat.instance != null)
            {
                MerchantName label = anchor.GetComponent<MerchantName>();
                if (label != null)
                    label.ClearSpeech();
                else
                    Chat.instance.ClearNpcText(anchor.gameObject);
            }
            CancelCart();
            _shopAmounts.Clear();

            _navigation.Open(upgrade ? MenuPage.Development : MenuPage.Trading);
            _nativeDirty = true;
            _confirmedContract = null;
            _tradeMessage = _buyFeedback = null;
            _staleOfferRefundFailed = false;
            _contract = State == null ? null : CurrentContract();

        }

        // Resolved at the time the window is shown; every trade operation reads the same tier definition.
        private BountySpec _contract;
        private BountySpec _confirmedContract;
        private int[] _confirmedAmounts;

        private void CheckInteractionDistance()
        {
            if (!IsMenuOpen || _interactionAnchor == null || Player.m_localPlayer == null)
                return;
            if ((Player.m_localPlayer.transform.position - _interactionAnchor.position).sqrMagnitude > MerchantAccess.InteractionRangeSquared)
                CloseMerchantWindow();
        }

        private void CloseMerchantWindow()
        {
            Transform trader = !GalleryActive && _navigation.Page == MenuPage.Trading ? _interactionAnchor : null;
            string merchant = _merchant;
            _cameraReleaseAt = Time.unscaledTime + .15f;
            _mailQuoteToken = 0;
            _navigation.Open(MenuPage.Closed);
            _interactionAnchor = null;
            CancelCart();
            _shopAmounts.Clear();
            if (trader != null)
                SpeakAt(trader, merchant);
        }

    }
}
