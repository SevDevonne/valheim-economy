namespace ValeriusYAMM
{
    using global::UnityEngine;

    public partial class Plugin
    {
        private static readonly System.Random DialogueRng = new System.Random();

        internal static bool IsInfoOpen => Instance != null && Instance.IsMenuOpen;
        internal static bool GuardMenuCamera => IsInfoOpen || (Instance != null && Time.unscaledTime < Instance._cameraReleaseAt);
        private float _cameraReleaseAt;
        private static void SpeakAt(Transform target, string merchant)
        {
            if (target == null || Chat.instance == null)
            {
                return;
            }

            if (!MerchantIdentity.TryParse(merchant, out MerchantId id))
            {
                return;
            }

            var lines = Tuning.Dialogue.Lines[id];
            string line = lines[DialogueRng.Next(lines.Count)];
            MerchantName label = target.GetComponent<MerchantName>();
            if (label != null)
            {
                label.Speak(line);
            }
            else
            {
                Chat.instance.SetNpcText(target.gameObject, Vector3.up * 1.45f, 15f, 4.5f,
                    merchant + " Trader", line, false);
            }
        }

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
                if (Instance.GalleryActive)
                {
                    if (!Instance._galleryAwaitConsole && !global::Console.IsVisible())
                    {
                        Instance.CloseGallery();
                    }

                    return;
                }
                Instance.DismissDialog();
            }
        }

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
                    {
                        _navigation.Set(MenuDialog.DepositReview, false);
                    }
                    else
                    {
                        _navigation.Set(MenuDialog.Contributions, false);
                    }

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
        private bool MenuRestrictionsRemoved => !GalleryActive && RestrictionsRemoved;
        private int MenuHighestUnlockedTier() => GalleryActive ? (_galleryIndex == 4 ? 3 : Progression.MaximumTier) : HighestUnlockedTier(MenuRestrictionsRemoved);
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

        private void ShowInfo(string merchant, bool upgrade, Transform anchor)
        {
            if (GalleryActive)
            {
                CloseGallery();
            }

            if (RemoteClient)
            {
                _nextNetworkSync = 0f; // fetch freshly eligible contracts on open
            }

            _mailDiscard = null;
            _mailSelected.Clear();
            _merchant = merchant;
            _interactionAnchor = anchor;
            if (!upgrade && anchor != null && anchor.GetComponent<MerchantTerminal>() != null && Chat.instance != null)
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

            _navigation.Open(upgrade ? MenuPage.Development : MenuPage.Trading);
            _nativeDirty = true;
            _confirmedContract = null;
            _tradeMessage = _buyFeedback = null;
            _staleOfferRefundFailed = false;
            _contract = State == null ? null : CurrentContract();

        }

        // Keep the same tier definition for the whole trading session.
        private BountySpec _contract;
        private BountySpec _confirmedContract;
        private int[] _confirmedAmounts;

        private void CheckInteractionDistance()
        {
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
            Transform trader = !GalleryActive && _navigation.Page == MenuPage.Trading ? _interactionAnchor : null;
            string merchant = _merchant;
            _cameraReleaseAt = Time.unscaledTime + .15f;
            _mailQuoteToken = 0;
            _navigation.Open(MenuPage.Closed);
            _interactionAnchor = null;
            CancelCart();
            _shopAmounts.Clear();
            if (trader != null)
            {

                SpeakAt(trader, merchant);
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal enum MenuPage
    {
        Closed, Trading, Development, Leaderboard, Mailbox, PostalTrade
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
        StaleOffer = 32
    }

    internal sealed class MenuNavigation
    {
        internal MenuPage Page
        {
            get; private set;
        }
        private MenuDialog _dialogs;
        internal bool IsOpen => Page != MenuPage.Closed;
        internal bool IsTrading => Page == MenuPage.Trading || Page == MenuPage.PostalTrade;
        internal bool Has(MenuDialog dialog) => (_dialogs & dialog) != MenuDialog.None;

        // Server warnings can cover other dialogs; dismiss the top one first.
        internal MenuDialog ActiveDialog
        {
            get
            {
                if (Has(MenuDialog.StaleOffer))
                {
                    return MenuDialog.StaleOffer;
                }

                if (Has(MenuDialog.Cart))
                {
                    return MenuDialog.Cart;
                }

                if (Has(MenuDialog.Contributions))
                {

                    return MenuDialog.Contributions;
                }

                if (Has(MenuDialog.Upgrade))
                {
                    return MenuDialog.Upgrade;
                }

                if (Has(MenuDialog.Settlement))
                {

                    return MenuDialog.Settlement;
                }

                return MenuDialog.None;
            }
        }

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
}

namespace ValeriusYAMM
{
    using global::System.Collections;
    using global::System.IO;
    using global::System;
    using global::UnityEngine;

    public partial class Plugin
    {
        private static readonly string[] GalleryScreenshotNames = {
            "Commission_Incomplete", "Commission_Complete", "Trade", "Purchase",
            "Development_Locked", "Development_Materials", "Upgrade", "Construction",
            "Fully_Developed", "Leaderboard_Overview", "Leaderboard_Commodities", "Contract_Updated",
            "Development_Ready", "Grand_Commission", "Development_Tier_VII", "Commission_Materials",
            "Mail_Box", "Mail_Selection", "Mail_Purchase", "Mail_Bounty", "Mail_Contributions", "Mail_Received"
        };

        private RectTransform GalleryCapturePanel()
        {
            RectTransform panel = IsMailbox && _nativeBody != null
                ? _nativeBody.transform.Find("Economy_Modal")?.GetComponent<RectTransform>()
                : _nativeRoot == null ? null : _nativeRoot.GetComponent<RectTransform>();
            if (panel == null || !panel.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Gallery panel is not visible.");
            return panel;
        }

        private RectInt GalleryCaptureBounds()
        {
            RectTransform panel = GalleryCapturePanel();
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Canvas rootCanvas = canvas == null ? null : canvas.rootCanvas;
            Camera camera = rootCanvas == null || rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : rootCanvas.worldCamera;
            if (rootCanvas != null && rootCanvas.renderMode == RenderMode.WorldSpace && camera == null)
            {
                camera = Camera.main;
            }

            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            const int padding = 12;
            int left = Mathf.Clamp(Mathf.FloorToInt(min.x) - padding, 0, Screen.width);
            int bottom = Mathf.Clamp(Mathf.FloorToInt(min.y) - padding, 0, Screen.height);
            int right = Mathf.Clamp(Mathf.CeilToInt(max.x) + padding, 0, Screen.width);
            int top = Mathf.Clamp(Mathf.CeilToInt(max.y) + padding, 0, Screen.height);
            if (right <= left || top <= bottom)
            {

                throw new System.InvalidOperationException("Gallery panel is outside the visible screen.");
            }

            return new RectInt(left, bottom, right - left, top - bottom);
        }

        private IEnumerator ExportGalleryScreenshots(int generation)
        {
            string folder = Path.Combine(BepInEx.Paths.ConfigPath, "ValeriusYAMM", "UI Gallery",
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            bool created = false;
            try
            {
                Directory.CreateDirectory(folder);
                created = true;
            }
            catch (Exception ex) { Log.LogError(string.Format("Gallery export failed: {0}", ex)); }
            if (!created)
            {
                CloseGallery();
                yield break;
            }
            var exporter = new GalleryDesignExporter();
            int failedDesigns = 0;
            for (int page = 0; page < GalleryPageCount; page++)
            {
                if (!GalleryActive || generation != _galleryExportGeneration)
                {

                    yield break;
                }

                ShowGalleryPage(page);
                // Wait for the menu rebuild and canvas render before capturing.
                yield return null;
                yield return new WaitForEndOfFrame();
                yield return null;
                yield return new WaitForEndOfFrame();
                while (GalleryActive && generation == _galleryExportGeneration && global::Console.IsVisible())
                {
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                if (!GalleryActive || generation != _galleryExportGeneration)
                {
                    yield break;
                }

                bool captured = false;
                Texture2D image = null;
                try
                {
                    RectInt bounds = GalleryCaptureBounds();
                    image = new Texture2D(bounds.width, bounds.height, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(bounds.x, bounds.y, bounds.width, bounds.height), 0, 0);
                    image.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(folder, (page + 1).ToString("00") + "_" + GalleryScreenshotNames[page] + ".jpg"), image.EncodeToJPG(88));
                    captured = true;
                }
                catch (Exception ex) { Log.LogError(string.Format("Gallery screenshot failed: {0}", ex)); }
                finally
                {
                    if (image != null)
                    {
                        Destroy(image);
                    }
                }
                if (!captured)
                {
                    CloseGallery();
                    yield break;
                }
                try
                {
                    exporter.Export(GalleryCapturePanel(), (page + 1).ToString("00") + "_" + GalleryScreenshotNames[page], folder);
                }
                catch (Exception ex)
                {
                    failedDesigns++;
                    Log.LogError($"Gallery design export failed for {GalleryScreenshotNames[page]}: {ex}");
                }
            }
            string message = "Gallery screenshots and Lienzo designs saved to " + folder + (failedDesigns > 0 ? $" ({failedDesigns} design exports failed; see log)" : "");
            Log.LogInfo(message);
            global::Console.instance?.AddString(message);
            CloseGallery();
        }
    }
}

namespace ValeriusYAMM
{
    using global::HarmonyLib;
    using global::System;
    using global::UnityEngine;

    [HarmonyPatch(typeof(Player), "TakeInput")]
    internal static class MerchantInputGuard
    {
        [HarmonyPrefix]
        private static void Postfix(ref bool __result)
        {
            if (Plugin.IsInfoOpen)
            {

                __result = false;
            }
        }
    }

    // Allow movement but disable mouse look while trading.
    [HarmonyPatch(typeof(PlayerController), "TakeInput", new Type[] { typeof(bool) })]
    internal static class MerchantLookGuard
    {
        [HarmonyPostfix]
        private static void Postfix(bool look, ref bool __result)
        {
            if (look && Plugin.GuardMenuCamera)
            {

                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(GameCamera), "UpdateCamera", new Type[] { typeof(float) })]
    internal static class MerchantCameraGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(float dt, ref float ___m_shakeIntensity)
        {
            if (!Plugin.GuardMenuCamera)
            {

                return true;
            }
            // Keep camera shake timers running to avoid queued shake when closing.

            ___m_shakeIntensity = Mathf.Max(0f, ___m_shakeIntensity - dt);
            return false;
        }
    }

    // Avoid fighting the game’s mouse capture each frame.
    [HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture")]
    internal static class MerchantCursorGuard
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (!Plugin.IsInfoOpen)
            {

                return true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return false;
        }
    }

    // Escape closes the menu without opening the pause menu.
    [HarmonyPatch(typeof(Menu), "Update")]
    internal static class MerchantEscapeGuard
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (!Plugin.IsInfoOpen)
            {

                return true;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {

                Plugin.CloseInfo();
            }

            return false;
        }
    }
}
