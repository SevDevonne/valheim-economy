using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private EconomyState _galleryState;
        private int _galleryIndex;
        private bool _galleryAwaitConsole;
        private bool _galleryExportRequested, _galleryExportRunning;
        private int _galleryExportGeneration;
        private long _galleryWorld;
        private readonly Dictionary<string, int> _galleryInventory = new Dictionary<string, int>(StringComparer.Ordinal);
        private Dictionary<string, float> _savedGalleryScroll;
        private Dictionary<string, int> _savedGalleryShop;
        private string _savedGallerySearch, _savedGalleryCommodity;
        private bool _savedGalleryCommodityTab, _savedGalleryDescending;
        private LeaderMetric _savedGallerySort;
        private const int GalleryPageCount = 22;
        private readonly MailItem[] _galleryMail = {
            new MailItem { Prefab = Prefabs.Coins, Amount = 1100 },
            new MailItem { Prefab = "Feathers", Amount = 24 },
            new MailItem { Prefab = "Resin", Amount = 52 }
        };
        private readonly HashSet<string> _galleryMailSelected = new HashSet<string>(StringComparer.Ordinal);
        private bool GalleryPostal => GalleryActive && _galleryIndex >= 18 && _galleryIndex <= 20;
        private bool GalleryActive => _galleryState != null;
        private void OpenGalleryCommand(Terminal.ConsoleEventArgs args) => OpenGallery(args, false);
        private void OpenGalleryExportCommand(Terminal.ConsoleEventArgs args) => OpenGallery(args, true);

        private void OpenGallery(Terminal.ConsoleEventArgs args, bool export)
        {
            if (!AdminTestMode.Value || !TestModeActive)
            {
                args.Context.AddString("UI gallery requires authorized AdminMode.");
                return;
            }
            if (!NativeMenuAvailable || State == null || WorldUid == 0L || Player.m_localPlayer == null || Hud.instance == null)
            {
                args.Context.AddString("Load a world and wait for economy synchronization first.");
                return;
            }
            if (_cartActive || _cartAwaiting || (_paymentJournal != null || _paymentBlocked || _mailRecovery != null || _mailRecoveryBlocked || _hostPurchase != null || _hostPurchaseBlocked) || _commissionDepositToken != 0 || _resetRequestToken != 0L || _mailClaimToken != 0 || _mailQuoteToken != 0 || _mailCartToken != 0 || SettlementBusy)
            {
                args.Context.AddString("Finish pending transactions before opening the gallery.");
                return;
            }
            if (GalleryActive)
            {
                CloseGallery();
            }

            if (_nativeRoot != null)
            {
                _nativeRoot.SetActive(false);
            }

            ResetNativeMenu();
            _savedGalleryScroll = new Dictionary<string, float>(_nativeScrollPositions, StringComparer.Ordinal);
            _savedGalleryShop = new Dictionary<string, int>(_shopAmounts, StringComparer.Ordinal);
            _savedGallerySearch = _leaderSearch;
            _savedGalleryCommodity = _leaderCommodity;
            _savedGalleryCommodityTab = _leaderCommodities;
            _savedGallerySort = _leaderMetric;
            _savedGalleryDescending = _leaderSortDescending;
            _galleryWorld = WorldUid;
            _galleryAwaitConsole = global::Console.IsVisible();
            ShowGalleryPage(0);
            _galleryExportRequested = export;
            args.Context.AddString(export ? "Close the console with F5 to export all gallery screenshots. Esc cancels." :
                "UI gallery: close the console with F5. Page Down next, Page Up previous, Esc exits. Preview only.");
        }

        private void UpdateGallery()
        {
            if (!GalleryActive)
            {
                return;
            }

            if (!AdminTestMode.Value || !TestModeActive || State == null || ZNet.instance == null ||
                Player.m_localPlayer == null || WorldUid != _galleryWorld || !NativeMenuAvailable)
            {
                CloseGallery();
                return;
            }
            if (global::Console.IsVisible())
            {
                _galleryAwaitConsole = true;
                return;
            }
            if (_galleryAwaitConsole)
            {
                _galleryAwaitConsole = false;
                return;
            }
            if (_galleryExportRequested && !_galleryExportRunning)
            {
                _galleryExportRequested = false;
                _galleryExportRunning = true;
                StartCoroutine(ExportGalleryScreenshots(++_galleryExportGeneration));
                return;
            }
            if (_galleryExportRunning)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.PageDown))
            {
                ShowGalleryPage((_galleryIndex + 1) % GalleryPageCount);
            }
            else if (Input.GetKeyDown(KeyCode.PageUp))
            {
                ShowGalleryPage((_galleryIndex - 1 + GalleryPageCount) % GalleryPageCount);
            }
        }

        private void CloseGallery()
        {
            if (!GalleryActive)
            {
                return;
            }

            _galleryExportRequested = _galleryExportRunning = false;
            _galleryExportGeneration++;
            if (_nativeRoot != null)
            {
                _nativeRoot.SetActive(false);
            }

            ResetNativeMenu();
            _galleryState = null;
            _galleryInventory.Clear();
            _nativeScrollPositions.Clear();
            if (_savedGalleryScroll != null)
            {

                foreach (var pair in _savedGalleryScroll)
                {
                    _nativeScrollPositions[pair.Key] = pair.Value;
                }
            }

            _shopAmounts.Clear();
            if (_savedGalleryShop != null)
            {

                foreach (var pair in _savedGalleryShop)
                {
                    _shopAmounts[pair.Key] = pair.Value;
                }
            }

            _leaderSearch = _savedGallerySearch;
            _leaderCommodity = _savedGalleryCommodity;
            _leaderCommodities = _savedGalleryCommodityTab;
            _leaderMetric = _savedGallerySort;
            _leaderSortDescending = _savedGalleryDescending;
            _savedGalleryScroll = null;
            _savedGalleryShop = null;
            _navigation.Open(MenuPage.Closed);
            _galleryMailSelected.Clear();
            ClearGalleryPrompts();
            _contract = null;
            _interactionAnchor = null;
            _nativeDirty = true;
            _cameraReleaseAt = Time.unscaledTime + .15f;
        }

        private void ClearGalleryPrompts()
        {
            _navigation.Open(_navigation.Page);
            _staleOfferRefundFailed = false;
            _confirmedContract = null;
            _confirmedAmounts = null;
            _tradeMessage = _buyFeedback = null;
            CancelCart();
        }

        private void ShowGalleryPage(int page)
        {
            // Disable old controls before replacing the preview or resetting layout.
            if (_nativeBody != null)
            {
                _nativeBody.SetActive(false);
            }

            ResetNativeMenu();
            _galleryIndex = page;
            _galleryMailSelected.Clear();
            if (page == 17)
            {
                _galleryMailSelected.UnionWith(new[] { Prefabs.Coins, "Feathers" });
            }

            _nativeScrollPositions.Clear();
            _shopAmounts.Clear();
            _galleryInventory.Clear();
            ClearGalleryPrompts();
            _interactionAnchor = null;
            _merchant = MerchantIdentity.Woodland;
            if (page == 16 || page == 17 || page == 21)
            {
                _navigation.Open(MenuPage.Mailbox);
            }

            else if (page == 9 || page == 10)
            {
                _navigation.Open(MenuPage.Leaderboard);
            }

            else if ((page >= 4 && page <= 8) || page == 12 || page == 14)
            {
                _navigation.Open(MenuPage.Development);
            }
            else
            {
                _navigation.Open(MenuPage.Trading);
            }

            _leaderCommodities = page == 10;
            _leaderMetric = _leaderCommodities ? LeaderMetric.Commodity : LeaderMetric.Coins;
            _leaderSortDescending = true;
            _leaderSearch = "";
            _leaderCommodity = _leaderCommodities ? "Feathers" : "";

            long now = DateTime.UtcNow.Ticks;
            long player = Player.m_localPlayer.GetPlayerID();
            _galleryState = new EconomyState
            {
                ConstructionMinutes = 15,
                NextGlobalOfferRefreshUtcTicks = now + TimeSpan.FromMinutes(42).Ticks
            };
            _galleryState.Normalize();
            int tier = page == 8 || page >= 16 ? Progression.MaximumTier : page == 14 ? 6 : IsDevelopment ? 3 : 4;
            _galleryState.SetPreviewTier(_merchant, tier);
            if (page >= 16)
            {
                _galleryState.SetPreviewTier(MerchantIdentity.Agricultural, Progression.MaximumTier);
            }

            var merchant = _galleryState.FindMerchant(_merchant);
            var premium = MerchantBuyCatalog.All.FirstOrDefault(x => x.Merchant == _merchant && x.Premium &&
                x.UnlockTier <= merchant.Level && x.BaseStock > 0 && MerchantBuyCatalog.IsRegistered(x));
            if (premium != null)
            {
                _galleryState.AddStock(new MerchantStockEntry
                {
                    Merchant = _merchant,
                    Prefab = premium.Prefab,
                    Remaining = premium.BaseStock,
                    PremiumOffered = true
                });
            }

            var offer = new AssignedContract
            {
                Merchant = _merchant,
                Player = player,
                ContractId = "Woodland_Random_Preview",
                Tier = 2,
                RequirementsSnapshot = "Raspberry:36,Feathers:24,Resin:52",
                RewardSnapshot = 1100,
                ItemRewardsSnapshot = BountyCatalog.FormatRewards(
                    BountyCatalog.MakeEnchantingRewards(2, false, 3, new System.Random(42))),
                CommodityValuesSnapshot = "1,1,1",
                AssignedUtcTicks = now,
                ExpiresUtcTicks = _galleryState.NextGlobalOfferRefreshUtcTicks
            };
            if (page == 13)
            {
                _galleryState.SetPreviewTier(_merchant, Tuning.Progression.GrandTier);
                merchant = _galleryState.FindMerchant(_merchant);
                offer.Tier = merchant.Level;
                offer.Grand = true;
                offer.PreferredPrefab = "Feathers";
                offer.RequirementsSnapshot = "Raspberry:36,Resin:52,Honey:42,Blueberries:30,Feathers:24";
                offer.CommodityValuesSnapshot = "1,1,1,1,1";
                _galleryInventory["Blueberries"] = 30;
                offer.RewardSnapshot = 2600;
                offer.ItemRewardsSnapshot = BountyCatalog.FormatRewards(
                    BountyCatalog.MakeEnchantingRewards(offer.Tier, true, 6, new System.Random(42)));
                _galleryInventory["Honey"] = 42;
            }
            var preview = BountyCatalog.FromAssignment(offer);
            if (page == 1 || page == 2 || page == 19)
            {

                foreach (var item in preview.Items)
                {
                    offer.RecordDeposit(item.Prefab, item.Amount, refundable: true);
                }
            }

            else if (page == 0 || page == 13 || page == 15 || page == 20)
            {

                foreach (var item in preview.Items)
                {
                    offer.RecordDeposit(item.Prefab, item.Amount / 3, refundable: true);
                }
            }

            _galleryState.AddAssignment(offer);
            if (page == 0)
            {
                var soldOut = MerchantBuyCatalog.Eligible(_merchant, merchant.Level, MenuState).FirstOrDefault(x => x.Prefab == "PineCone");
                if (soldOut != null)
                {
                    _galleryState.SetStock(_merchant, soldOut.Prefab, 0);
                }

                var selected = MerchantBuyCatalog.Eligible(_merchant, merchant.Level, MenuState).FirstOrDefault(x => x.Prefab == "BirchSeeds");
                if (selected != null)
                {
                    _shopAmounts[selected.Key] = Math.Min(3, BuyLimit(selected));
                }
            }
            _galleryInventory["Raspberry"] = 36;
            _galleryInventory["Feathers"] = page == 0 ? 10 : 24;
            _galleryInventory["Resin"] = page == 0 ? 19 : 52;
            _galleryInventory[Prefabs.Coins] = 2950;
            _contract = MenuContract();
            if (IsDevelopment && merchant.Level < Progression.MaximumTier)
            {
                var items = MerchantUpgradeCatalog.ForLevel(merchant.Level);
                for (int i = 0; i < items.Length; i++)
                {
                    int required = items[i].Amount;
                    int deposited = page == 6 || page == 7 || page == 12 ? required : required / (i + 2);
                    _galleryState.AddContribution(merchant, items[i].Prefab, deposited);
                    _galleryState.RecordOwnedContribution(_merchant, player, merchant.Level, items[i].Prefab, deposited / 2);
                    _galleryInventory[items[i].Prefab] = required / 2;
                }
            }
            if (page == 7)
            {
                _galleryState.SetConstruction(_merchant, merchant.Level + 1,
                    now - TimeSpan.FromMinutes(3).Ticks, now + TimeSpan.FromMinutes(12).Ticks);
            }
            if (page == 2 || page == 19)
            {
                OpenTradeConfirmation();
            }

            if (page == 15 || page == 20)
            {
                OpenCommissionContributionPicker();
                if (_commissionDepositAmounts.Length > 0)
                {
                    _commissionDepositAmounts[0] = Math.Min(8, CommissionDepositLimit(_commissionDepositContract.Items[0], MenuAssignment()));
                }

                _navigation.Set(MenuDialog.DepositReview, page == 20);
            }
            if (page == 3 || page == 18)
            {
                int budget = 2500;
                foreach (var listing in MerchantBuyCatalog.Eligible(_merchant, merchant.Level, MenuState).Where(x => BuyLimit(x) > 0).Take(3))
                {
                    int unit = Math.Max(1, MerchantBuyCatalog.DiscountedUnitPrice(listing, merchant.Level, MenuState));
                    int amount = Math.Min(Math.Min(12, BuyLimit(listing)), budget / unit);
                    _shopAmounts[listing.Key] = amount;
                    budget -= amount * unit;
                }
                var selected = SelectedCart(out long total);
                if (selected.Count == 0)
                {
                    var listing = MerchantBuyCatalog.Eligible(_merchant, merchant.Level, MenuState).Where(x => BuyLimit(x) > 0)
                        .OrderBy(x => MerchantBuyCatalog.DiscountedUnitPrice(x, merchant.Level, MenuState)).FirstOrDefault();
                    if (listing != null)
                    {
                        _shopAmounts[listing.Key] = 1;
                    }

                    selected = SelectedCart(out total);
                }
                _galleryInventory[Prefabs.Coins] = (int)Math.Min(int.MaxValue, Math.Max(2950L, total + Postage + 500L));
                SetCartConfirmation(selected, total);
            }
            if (page == 5)
            {
                OpenContributionPicker();
                if (_selectedUpgradeAmounts.Length > 0)
                {
                    _selectedUpgradeAmounts[0] = 20;
                }

                if (_selectedUpgradeAmounts.Length > 1)
                {
                    _selectedUpgradeAmounts[1] = -10;
                }
            }
            if (page == 6)
            {
                OpenUpgradeConfirmation();
            }

            if (page == 11)
            {
                _navigation.Set(MenuDialog.StaleOffer, true);
            }

            if (IsLeaderboard)
            {
                string[] names = { "Eirik", "Sigrid", "Astrid", "Leif", "Freya", "Runa", "Bjorn", "Ingrid", "Kari", "Torsten", "Hilda", "Liv", "Nils", "Sven", "Saga" };
                for (int i = 0; i < names.Length; i++)
                {
                    var entry = new MerchantLeaderboardEntry
                    {
                        Merchant = EconomyState.Types[i % EconomyState.Types.Length],
                        Player = i + 1,
                        PlayerName = names[i],
                        CoinsEarned = 43850 - i * 2470,
                        Trades = 38 - i * 2,
                        UpgradesStarted = i % 5
                    };
                    entry.RecordTradedCommodity("Feathers", 960 - i * 47);
                    entry.RecordTradedCommodity("Resin", 2200 - i * 89);
                    _galleryState.AddLeader(entry);
                }
            }
            _nativeDirty = true;
        }

        private static void MakeGalleryReadOnly(GameObject root)
        {
            foreach (var selectable in root.GetComponentsInChildren<Selectable>(true))
            {
                var navigation = selectable.navigation;
                navigation.mode = UnityEngine.UI.Navigation.Mode.None;
                selectable.navigation = navigation;
            }
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                button.onClick.RemoveAllListeners();
            }

            foreach (var repeat in root.GetComponentsInChildren<NativeRepeatButton>(true))
            {
                repeat.enabled = false;
            }

            foreach (var field in root.GetComponentsInChildren<InputField>(true))
            {
                field.onValueChanged.RemoveAllListeners();
                field.onEndEdit.RemoveAllListeners();
                field.readOnly = true;
            }
        }
    }
}
