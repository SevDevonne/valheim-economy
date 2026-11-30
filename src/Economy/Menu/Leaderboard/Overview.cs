using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private Button NativeHammerTab(Transform parent, Rect rect, string label, Action action, bool selected)
        {
            Button button = AddButton(parent, rect, label, action);
            if (button == null || !(button.targetGraphic is Image target))
                return button;
            Sprite[] sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            Sprite FindTabSprite(string name) => Array.Find(sprites, sprite => sprite != null && sprite.name == name);
            Sprite normal = FindTabSprite("button_tab");
            Sprite active = FindTabSprite("button_tab_selected");
            Sprite hover = FindTabSprite("button_tab_hover");
            Sprite disabled = FindTabSprite("button_tab_disabled");
            if (normal == null || active == null)
                return button;
            target.sprite = selected ? active : normal;
            target.type = Image.Type.Sliced;
            target.color = Color.white;
            button.transition = Selectable.Transition.SpriteSwap;
            var state = button.spriteState;
            state.highlightedSprite = selected ? active : hover ?? normal;
            state.pressedSprite = active;
            state.disabledSprite = disabled ?? normal;
            button.spriteState = state;
            return button;
        }

        private bool _leaderPercent;

        private static string LeaderValue(long value, long total, bool percent)
        {
            if (percent)
                return total <= 0 ? "0%" : (100.0 * value / total).ToString("0.#") + "%";
            return value.ToString("N0");
        }

        private static string FavouriteIcon(string merchant)
        {
            switch (merchant)
            {
                case MerchantIdentity.Woodland:
                    return "Raspberry";
                case MerchantIdentity.Agricultural:
                    return "Carrot";
                case MerchantIdentity.Industrial:
                    return "Hammer";
                case MerchantIdentity.Mountaineer:
                    return "Crystal";
                case MerchantIdentity.Beastmaster:
                    return "TrophyBoar";
                default:
                    return null;
            }
        }

        private void BuildNativeRanking(Transform root)
        {
            Transform board = AddMainPanel(root, new Rect(18, 78, 824, _leaderCommodities ? 573 : 500)).transform;
            Button overview = NativeHammerTab(board, new Rect(9, 6, 177, 40),
                "Overview", () =>
                {
                    _leaderCommodities = false;
                    _leaderMetric = LeaderMetric.Coins;
                    _leaderSortDescending = true;
                }, !_leaderCommodities);
            Button commodity = NativeHammerTab(board, new Rect(193, 6, 186, 40),
                "Commodities", () =>
                {
                    _leaderCommodities = true;
                    _leaderMetric = LeaderMetric.Commodity;
                    _leaderSortDescending = true;
                }, _leaderCommodities);
            Button active = _leaderCommodities ? commodity : overview;
            if (active != null)
                foreach (Text label in active.GetComponentsInChildren<Text>(true))
                    label.color = NativeHeadingColor;

            Button percentage = AddButton(board, new Rect(751, 6, 64, 38), _leaderPercent ? "#" : "%", () => _leaderPercent = !_leaderPercent);
            NativeHoverLabel(percentage, new Rect(751, 6, 64, 38), "Toggle view between percentage and quantity");
            AddDivider(board, 9, 46, 806);
            if (_leaderCommodities)
                BuildNativeCommodityRanking(board);
            else
                BuildNativeOverviewRanking(root, board, MenuState.LeaderEntries.Where(e => e != null).ToArray());
        }

        private void BuildNativeOverviewRanking(Transform root, Transform board, MerchantLeaderboardEntry[] entries)
        {
            LeaderboardRow[] rows = entries.GroupBy(e => e.Player).Select(group => new LeaderboardRow
            {
                Name = group.Select(e => e.PlayerName).FirstOrDefault(n => !string.IsNullOrEmpty(n))
                    ?? group.Key.ToString(),
                Coins = group.Sum(e => e.CoinsEarned),
                Items = group.Sum(e => e.TradedItems),
                Trades = group.Sum(e => (long)e.Trades),
                Upgrades = group.Sum(e => (long)e.UpgradesStarted),
                Favourite = FavouriteMerchant(group)
            }).ToArray();
            NativeLeaderboardTable(board, new Rect(8, 56, 808, 436), rows,
                new[] { "Coins", "Items", "Bounties", "Upgrades", "Favourite Merchant" },
                new[] { LeaderMetric.Coins, LeaderMetric.Items, LeaderMetric.Bounties, LeaderMetric.Upgrades, LeaderMetric.Favourite }, "overview");

            string[] names = { "Coins", "Bounties", "Items", "Players" };
            string[] icons = { Prefabs.Coins, "", "Wood", "HelmetPointyHat" };
            long[] totals = { rows.Sum(e => e.Coins), rows.Sum(e => e.Trades), rows.Sum(e => e.Items), rows.Length };
            for (int i = 0; i < names.Length; i++)
            {
                Transform tile = AddContainer(root, new Rect(18 + i * 209, 585, 197, 66)).transform;
                Image icon = i == 1 ? NativeTextJournalIcon(tile, new Rect(11, 14, 36, 36)) :
                    AddIcon(tile, new Rect(11, 14, 36, 36), icons[i]);
                float labelX = icon == null ? 12f : 52f;
                AddText(tile, new Rect(labelX, 7, 184 - labelX, 20), names[i], 14, false, Color.white, TextAnchor.MiddleLeft);
                AddText(tile, new Rect(labelX, 29, 184 - labelX, 26), totals[i].ToString("N0"), 18, false, Color.white, TextAnchor.MiddleLeft);
            }
        }

        private static Image NativeTextJournalIcon(Transform parent, Rect rect)
        {
            // Vanilla Texts UI sprite, verified in the supplied Unity asset registry.
            Sprite sprite = NativeSprite("texts_icon", ref _journalSprite);
            if (sprite == null)
                return null;
            Image image = AddContainer(parent, rect, false).AddComponent<Image>();
            Sprite enhanced = NativeContrastRaven(sprite);
            image.sprite = enhanced != null ? enhanced : sprite;
            image.color = enhanced != null ? Color.white : NativeRavenTint;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite _nativeRavenContrast;
        private static bool _nativeRavenContrastAttempted;

        // Cache the recoloured raven sprite to avoid repeated readback; preserve its silhouette and alpha.
        private static Sprite NativeContrastRaven(Sprite source)
        {
            if (_nativeRavenContrastAttempted)
                return _nativeRavenContrast;
            _nativeRavenContrastAttempted = true;
            _nativeRavenContrast = RecolourSprite(source, "Economy_RavenContrast", pixels =>
            {
                float min = 1f, max = 0f;
                foreach (Color pixel in pixels)
                {
                    if (pixel.a < .75f)
                        continue;
                    float luminance = pixel.grayscale;
                    min = Mathf.Min(min, luminance);
                    max = Mathf.Max(max, luminance);
                }
                if (max - min < .01f)
                    return false;
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    float luminance = Mathf.Clamp01((pixel.grayscale - min) / (max - min));
                    float shade = Mathf.Lerp(.055f, .62f, Mathf.Pow(luminance, 1.25f));
                    pixels[i] = new Color(shade * .91f, shade * .95f, shade, pixel.a);
                }
                return true;
            }, Diagnostic.LeaderboardArtworkFallback);
            return _nativeRavenContrast;
        }

        private static string FavouriteMerchant(System.Collections.Generic.IEnumerable<MerchantLeaderboardEntry> entries)
        {
            var best = entries.Where(e => e.Trades > 0 && !string.IsNullOrEmpty(e.Merchant))
                .GroupBy(e => e.Merchant).OrderByDescending(g => g.Sum(e => (long)e.Trades))
                .ThenByDescending(g => g.Sum(e => e.TradedItems)).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
            return best == null ? "-" : MerchantIdentity.DisplayName(best.Key);
        }

        private bool _leaderCommodities;
        private enum LeaderMetric
        {
            Coins, Items, Bounties, Upgrades, Commodity, Favourite, Player, Rank
        }
        private LeaderMetric _leaderMetric;
        private bool _leaderSortDescending = true;
        private string _leaderCommodity = "";
        private string _leaderSearch = "";

        internal static void OpenLeaderboard(Transform anchor = null)
        {
            if (Instance == null)
                return;
            if (Instance.GalleryActive)
                Instance.CloseGallery();
            Instance.CancelCart();
            Instance._interactionAnchor = anchor;
            Instance._merchant = null;
            Instance._navigation.Open(MenuPage.Leaderboard);
            Instance.InvalidateLeaderboardCache();
            if (Instance.RemoteClient && Instance.NetworkReady)
            {
                Instance.SendMerchantRequest(Request.Sync,
                    Protocol.AdminPreference(AdminTestMode.Value), "", 0, null);
                Instance._nextNetworkSync = Time.unscaledTime + SyncCheckSeconds;
            }
        }

        private sealed class LeaderboardRow
        {
            internal string Name, Favourite;
            internal long Coins, Items, Trades, Upgrades, Selected;
        }

        private void InvalidateLeaderboardCache()
        {
            _nativeDirty = true;
        }

        private void SelectLeaderboardMetric(LeaderMetric metric)
        {
            if (_leaderMetric == metric)
                _leaderSortDescending = !_leaderSortDescending;
            else
            {
                _leaderMetric = metric;
                _leaderSortDescending = metric != LeaderMetric.Favourite && metric != LeaderMetric.Player && metric != LeaderMetric.Rank;
            }
        }
    }
}
