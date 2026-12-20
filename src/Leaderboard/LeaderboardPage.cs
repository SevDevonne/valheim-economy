using ValeriusUI;
using static ValeriusUI.UI;
using System.Collections.Generic;
using System.Linq;
using System;
using UnityEngine.UI;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void RegisterLeaderboardPage() => _window.RegisterPage((int)MenuPage.Leaderboard,
            MountLeaderboardPage, RefreshLeaderboardData, () => { SaveLeaderboardScroll(); ClearLeaderboardControls(); },
            () => new Vector2(MenuWindowWidth, 700f));

        private void MountLeaderboardPage(Transform root)
        {
            if (BuildEconomyHeader(root, "Leaderboard", new Rect(78, 6, 704, 48), new Rect(792, 14, 50, 38), TextAnchor.MiddleCenter))
                BuildNativeRanking(root);
        }

        private void SaveLeaderboardScroll()
        {
            if (_nativeCommodityList != null)
                _nativeScrollPositions[CommodityScrollId] = _nativeCommodityList.parent.GetComponent<ScrollRect>().verticalNormalizedPosition;
        }



        private static readonly Color NativeRavenTint = new Color(.34f, .36f, .39f, 1f);
        private static Sprite _journalSprite;
        private bool _leaderPercent;
        private Action _nativeRankingValues;
        private Action<LeaderboardRow[]> _updateRankingRows;
        private Text[] _overviewTotals;
        private Text _commodityTitle;
        private Image _commodityIcon;
        private string _commodityIconPrefab;
        private Transform _leaderboardPanel;
        private readonly GameObject[] _leaderboardViews = new GameObject[2];
        private readonly Action<LeaderboardRow[]>[] _leaderboardUpdates = new Action<LeaderboardRow[]>[2];
        private readonly Action[] _leaderboardValueUpdates = new Action[2];

        private static string LeaderValue(long value, long total, bool percent)
        {
            if (percent)
            {
                return total <= 0 ? "0%" : (100.0 * value / total).ToString("0.#") + "%";
            }

            return value.ToString("N0");
        }

        internal static string FavouriteIcon(string merchant)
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

        private const string CommodityScrollId = "commodity_list";

        private void ClearLeaderboardControls()
        {
            _leaderboardPanel = null;
            Array.Clear(_leaderboardViews, 0, _leaderboardViews.Length);
            Array.Clear(_leaderboardUpdates, 0, _leaderboardUpdates.Length);
            Array.Clear(_leaderboardValueUpdates, 0, _leaderboardValueUpdates.Length);
            _nativeRankingValues = null;
            _updateRankingRows = null;
            _overviewTotals = null;
            _commodityTitle = null;
            _commodityIcon = null;
            _commodityIconPrefab = null;
            _nativeCommodityList = null;
            _nativeCommodityTableParent = null;
            _nativeCommodityTable = null;
            _nativeCommodityOptions.Clear();
        }

        private void BuildNativeRanking(Transform root)
        {
            Transform board = _leaderboardPanel = NativeUI.CreatePanel(root, new Rect(18, 78, 824, _leaderCommodities ? 573 : 500)).transform;
            var tabs = CreateTabGroup(board, new Rect(0, 0, 380, 46));
            tabs.Add("Overview", new Rect(9, 6, 177, 40), () =>
                {
                    _leaderCommodities = false;
                    _leaderMetric = LeaderMetric.Coins;
                    _leaderSortDescending = true;
                    _menuUpdatePending = true;
                });
            tabs.Add("Commodities", new Rect(193, 6, 186, 40), () =>
                {
                    _leaderCommodities = true;
                    _leaderMetric = LeaderMetric.Commodity;
                    _leaderSortDescending = true;
                    _menuUpdatePending = true;
                });
            tabs.SetSelected(_leaderCommodities ? 1 : 0);
            Button percentage = null;
            percentage = NativeUI.CreateButton(board, () =>
            {
                _leaderPercent = !_leaderPercent;
                SetButtonText(percentage, _leaderPercent ? "#" : "%");
                _nativeRankingValues?.Invoke();
            }, _leaderPercent ? "#" : "%", new Rect(751, 6, 64, 38));
            NativeUI.NativeHoverLabel(percentage, new Rect(751, 6, 64, 38), "Toggle view between percentage and quantity");
            NativeUI.AddDivider(board, 9, 46, 806);
            RefreshLeaderboardData();
        }

        private void ShowLeaderboardTab()
        {
            int index = _leaderCommodities ? 1 : 0;
            NativeUI.SetRect(_leaderboardPanel.gameObject, new Rect(18, 78, 824, _leaderCommodities ? 573 : 500));
            _leaderboardViews[1 - index]?.SetActive(false);
            if (_leaderboardViews[index] == null)
            {
                GameObject view = _leaderboardViews[index] = NativeUI.CreatePanel(_leaderboardPanel, new Rect(0, 0, 824, 573), false);
                if (_leaderCommodities)
                    BuildNativeCommodityRanking(view.transform);
                else
                    BuildNativeOverviewRanking(view.transform);
                _leaderboardUpdates[index] = _updateRankingRows;
                _leaderboardValueUpdates[index] = _nativeRankingValues;
            }
            _leaderboardViews[index].SetActive(true);
            _updateRankingRows = _leaderboardUpdates[index];
            _nativeRankingValues = _leaderboardValueUpdates[index];
        }

        private static string LeaderPlayerName(IGrouping<long, MerchantLeaderboardEntry> group) =>
            group.Select(entry => entry.PlayerName).FirstOrDefault(name => !string.IsNullOrEmpty(name)) ?? group.Key.ToString();

        private LeaderboardRow[] ReadRankingRows(bool commodity)
        {
            return State.LeaderEntries.GroupBy(e => e.Player).Select(group => new LeaderboardRow
            {
                Player = group.Key,
                Name = LeaderPlayerName(group),
                Coins = group.Sum(e => e.CoinsEarned),
                Items = group.Sum(e => e.TradedItems),
                Trades = group.Sum(e => (long)e.Trades),
                Upgrades = group.Sum(e => (long)e.UpgradesStarted),
                Favourite = commodity ? null : FavouriteMerchant(group),
                Selected = commodity ? (string.IsNullOrEmpty(_leaderCommodity)
                    ? group.Sum(e => e.TradedItems) : group.Sum(e => e.TradedCommodityAmount(_leaderCommodity))) : 0
            }).ToArray();
        }

        private void RefreshLeaderboardData()
        {
            if (State == null || _leaderboardPanel == null)
                return;
            ShowLeaderboardTab();
            if (_leaderCommodities)
            {
                RefreshNativeCommodityOptions();
                RefreshNativeCommodityList();
                RefreshCommodityRankingTable();
                return;
            }
            LeaderboardRow[] rows = ReadRankingRows(false);
            _updateRankingRows(rows);
            long[] totals = { rows.Sum(e => e.Coins), rows.Sum(e => e.Trades), rows.Sum(e => e.Items), rows.Length };
            for (int i = 0; i < totals.Length; i++)
            {
                string caption = totals[i].ToString("N0");
                if (_overviewTotals[i].text != caption)
                    _overviewTotals[i].text = caption;
            }
        }

        private void BuildNativeOverviewRanking(Transform board)
        {
            NativeLeaderboardTable(board, new Rect(8, 56, 808, 436),
                new[] { "Coins", "Items", "Bounties", "Upgrades", "Favourite Merchant" },
                new[] { LeaderMetric.Coins, LeaderMetric.Items, LeaderMetric.Bounties, LeaderMetric.Upgrades, LeaderMetric.Favourite }, "overview");
            string[] names = { "Coins", "Bounties", "Items", "Players" };
            string[] icons = { Prefabs.Coins, "", "Wood", "HelmetPointyHat" };
            _overviewTotals = new Text[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Transform tile = NativeUI.CreatePanel(board, new Rect(i * 209, 507, 197, 66), color: NativeRowColor).transform;
                Image icon = i == 1 ? NativeTextJournalIcon(tile, new Rect(11, 14, 36, 36)) :
                    CreateItemIcon(tile, icons[i], new Rect(11, 14, 36, 36));
                float labelX = icon == null ? 12f : 52f;
                NativeUI.CreateText(tile, names[i], new Rect(labelX, 7, 184 - labelX, 20), 14);
                _overviewTotals[i] = NativeUI.CreateText(tile, "", new Rect(labelX, 29, 184 - labelX, 26), 18);
            }
        }

        private static Image NativeTextJournalIcon(Transform parent, Rect rect)
        {
            Sprite sprite = NativeSprite("texts_icon", ref _journalSprite);
            if (sprite == null)
            {
                return null;
            }

            Sprite enhanced = NativeContrastRaven(sprite);
            Image image = NativeUI.CreateImage(parent, enhanced != null ? enhanced : sprite, rect);
            image.color = enhanced != null ? Color.white : NativeRavenTint;
            return image;
        }

        private static Sprite _nativeRavenContrast;
        private static bool _nativeRavenContrastAttempted;

        // Cache the recoloured sprite to avoid repeated texture reads.
        private static Sprite NativeContrastRaven(Sprite source)
        {
            if (_nativeRavenContrastAttempted)
            {
                return _nativeRavenContrast;
            }

            _nativeRavenContrastAttempted = true;
            _nativeRavenContrast = RecolourSprite(source, "Economy_RavenContrast", pixels =>
            {
                float min = 1f, max = 0f;
                foreach (Color pixel in pixels)
                {
                    if (pixel.a < .75f)
                    {
                        continue;
                    }

                    float luminance = pixel.grayscale;
                    min = Mathf.Min(min, luminance);
                    max = Mathf.Max(max, luminance);
                }
                if (max - min < .01f)
                {
                    return false;
                }

                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    float luminance = Mathf.Clamp01((pixel.grayscale - min) / (max - min));
                    float shade = Mathf.Lerp(.055f, .62f, Mathf.Pow(luminance, 1.25f));
                    pixels[i] = new Color(shade * .91f, shade * .95f, shade, pixel.a);
                }
                return true;
            }, "Could not enhance leaderboard raven contrast; using native artwork: {0}");
            return _nativeRavenContrast;
        }

        private static string FavouriteMerchant(System.Collections.Generic.IEnumerable<MerchantLeaderboardEntry> entries)
        {
            var best = entries.Where(e => e.Trades > 0 && !string.IsNullOrEmpty(e.Merchant))
                .GroupBy(e => e.Merchant).OrderByDescending(g => g.Sum(e => (long)e.Trades))
                .ThenByDescending(g => g.Sum(e => e.TradedItems)).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
            return best == null ? "-" : best.Key;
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
            {
                return;
            }


            Instance.CancelCart();
            Instance._interactionAnchor = anchor;
            Instance._merchant = null;
            Instance._navigation.Open(MenuPage.Leaderboard);
            Instance.InvalidateLeaderboardCache();
            if (Instance.RemoteClient && Instance.NetworkReady)
            {
                Instance.SendMerchantRequest(Request.Sync,
                    "", "", 0, null);
                Instance._nextNetworkSync = Time.unscaledTime + SyncCheckSeconds;
            }
        }

        private sealed class LeaderboardRow
        {
            internal string Name, Favourite;
            internal long Player;
            internal long Coins, Items, Trades, Upgrades, Selected;
        }

        private void InvalidateLeaderboardCache()
        {
            _menuUpdatePending = true;
        }

        private void SelectLeaderboardMetric(LeaderMetric metric)
        {
            if (_leaderMetric == metric)
            {
                _leaderSortDescending = !_leaderSortDescending;
            }
            else
            {
                _leaderMetric = metric;
                _leaderSortDescending = metric != LeaderMetric.Favourite && metric != LeaderMetric.Player && metric != LeaderMetric.Rank;
            }
        }

        private Transform _nativeCommodityList;
        private Transform _nativeCommodityTableParent;
        private Transform _nativeCommodityTable;
        private bool _restoringCommodityScroll;
        private readonly Dictionary<string, NativeCommodityOptionRow> _nativeCommodityOptions =
            new Dictionary<string, NativeCommodityOptionRow>(StringComparer.Ordinal);

        private sealed class NativeCommodityOptionRow
        {
            internal GameObject Element;
            internal Image Surface;
            internal Text Label;
            internal string Prefab;
            internal string Name;
        }

        private void BuildNativeCommodityRanking(Transform board)
        {
            Transform selector = NativeUI.CreatePanel(board, new Rect(8, 56, 217, 508), false).transform;
            InputField field = CreateInputField(selector, FilterCommodityRanking, _leaderSearch, new Rect(7, 7, 203, 36), textRect: new Rect(9, 0, 184, 36),
                fontSize: 18, font: NativeUI.NativeHeadingFont(), placeholderText: "FILTER");
            _nativeCommodityList = CreateScrollView(selector, new Rect(7, 51, 203, 450), 450, true, wheelStep: 26f, maximumSpeed: 20f).content;
            RefreshNativeCommodityOptions();
            RefreshNativeCommodityList();
            var scroll = _nativeCommodityList.parent.GetComponent<ScrollRect>();
            _restoringCommodityScroll = true;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = _nativeScrollPositions.TryGetValue(CommodityScrollId, out float position) ? position : 1f;
            _restoringCommodityScroll = false;
            scroll.onValueChanged.AddListener(_ =>
            {
                if (!_restoringCommodityScroll && scroll.isActiveAndEnabled)
                {
                    _nativeScrollPositions[CommodityScrollId] = scroll.verticalNormalizedPosition;
                }
            });
            _nativeCommodityTableParent = board;
            RefreshCommodityRankingTable();
        }

        private void FilterCommodityRanking(string value)
        {
            _leaderSearch = value;
            RefreshNativeCommodityList();
            Canvas.ForceUpdateCanvases();
            var filterScroll = _nativeCommodityList.parent.GetComponent<ScrollRect>();
            (filterScroll as ScrollView)?.CancelWheel();
            filterScroll.verticalNormalizedPosition = 1f;
            _nativeScrollPositions[CommodityScrollId] = 1f;
        }

        private void RefreshCommodityRankingTable()
        {
            if (_nativeCommodityTableParent == null || State == null)
            {
                return;
            }

            if (_nativeCommodityTable == null)
            {
                Transform table = _nativeCommodityTable = NativeUI.CreatePanel(_nativeCommodityTableParent, new Rect(233, 56, 583, 508), false).transform;
                _commodityTitle = NativeUI.CreateText(table, "", new Rect(13, 5, 557, 38),
                    22, NativeUI.NativeHeadingFont(), NativeHeadingColor);
                NativeLeaderboardTable(table, new Rect(8, 46, 567, 453),
                    new[] { "Amount" }, new[] { LeaderMetric.Commodity }, "commodity");
            }
            string caption = string.IsNullOrEmpty(_leaderCommodity) ? "All Commodities" : ItemLabel(_leaderCommodity);
            if (_commodityTitle.text != caption)
                _commodityTitle.text = caption;
            if (_commodityIconPrefab != _leaderCommodity)
            {
                if (_commodityIcon != null)
                {
                    _commodityIcon.gameObject.SetActive(false);
                    Destroy(_commodityIcon.gameObject);
                }
                _commodityIcon = CreateItemIcon(_nativeCommodityTable, _leaderCommodity, new Rect(522, 2, 41, 41));
                _commodityIconPrefab = _leaderCommodity;
            }
            _updateRankingRows(ReadRankingRows(true));
        }

        private void RefreshNativeCommodityOptions()
        {
            string[] prefabs = new[] { "" }.Concat(BountyCatalog.ListedCommodities()).ToArray();
            ReconcileRows(_nativeCommodityOptions, prefabs, prefab => prefab,
                (prefab, i) => NativeCommodityOption(prefab, string.IsNullOrEmpty(prefab) ? "Show All" : ItemLabel(prefab)),
                (row, prefab, i) => { }, row => row.Element);
        }

        private void RefreshNativeCommodityList()
        {
            if (_nativeCommodityList == null)
            {
                return;
            }

            string search = (_leaderSearch ?? "").Trim();
            _nativeCommodityList.parent.GetComponent<ScrollView>().LayoutRows(_nativeCommodityOptions.Values.OrderBy(option => option.Prefab.Length == 0 ? 0 : 1)
                    .ThenBy(option => option.Name, StringComparer.OrdinalIgnoreCase),
                option => option.Element, option => search.Length == 0 || option.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0,
                new Rect(2, 2, 190, 25), ScrollView.RowHeight);
            foreach (NativeCommodityOptionRow option in _nativeCommodityOptions.Values)
                NativeStyleCommodityOption(option, option.Prefab == _leaderCommodity);
        }

        private static void NativeStyleCommodityOption(NativeCommodityOptionRow option, bool active)
        {
            option.Surface.color = active ? NativeSelectedRowColor : NativeDimRowColor;
            if (option.Label != null)
            {
                option.Label.color = active ? NativeHeadingColor : Color.white;
            }
        }

        private NativeCommodityOptionRow NativeCommodityOption(string prefab, string label)
        {
            Transform row = NativeUI.CreatePanel(_nativeCommodityList,
                new Rect(2, 2, 190, 25), false).transform;
            Image surface = row.gameObject.AddComponent<Image>();
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(() =>
            {
                _leaderCommodity = prefab;
                _leaderMetric = LeaderMetric.Commodity;
                _leaderSortDescending = true;
                foreach (var option in _nativeCommodityOptions.Values)
                {
                    bool active = option.Prefab == _leaderCommodity;
                    NativeStyleCommodityOption(option, active);
                }
                RefreshCommodityRankingTable();
            });
            if (!string.IsNullOrEmpty(prefab))
            {
                CreateItemIcon(row, prefab, new Rect(5, 2, 21, 21));
            }

            Text text = NativeUI.CreateText(row, label, new Rect(31, 0, 156, 25), 15);
            FitText(text, _nativeCommodityList.parent.parent, 156f);
            return new NativeCommodityOptionRow
            {
                Element = row.gameObject,
                Surface = surface,
                Label = text,
                Prefab = prefab,
                Name = label
            };
        }

        private void NativeLeaderboardTable(Transform parent, Rect rect,
            string[] headings, LeaderMetric[] metrics, string scrollId)
        {
            bool commodity = headings.Length == 1;
            float width = rect.width - 17f;
            float rankWidth = 62f;
            float contributorWidth = commodity ? width - 216f : 145f;
            float dataX = rankWidth + contributorWidth;
            float favouriteWidth = commodity ? 0f : 194f;
            float numericWidth = (width - dataX - favouriteWidth) / (commodity ? 1 : 4);
            float[] columnWidths = commodity ? new[] { numericWidth } :
                new[] { numericWidth - 11f, numericWidth - 11f, numericWidth + 15f, numericWidth + 7f, favouriteWidth };
            float[] columnX = new float[columnWidths.Length];
            columnX[0] = dataX;
            for (int col = 1; col < columnX.Length; col++)
            {
                columnX[col] = columnX[col - 1] + columnWidths[col - 1];
            }

            var columns = new List<Table<long>.Column> { new Table<long>.Column(new Rect(rankWidth + 6, 0, contributorWidth - 14, 33), fit: true) };
            for (int col = 0; col < (commodity ? 1 : 4); col++)
                columns.Add(new Table<long>.Column(new Rect(columnX[col] - 4, 0, columnWidths[col] - 5, 33), alignment: TextAnchor.MiddleRight));
            if (!commodity)
                columns.Add(new Table<long>.Column(new Rect(columnX[4] + 4, 0, favouriteWidth - 17, 33), 15, icon: true));
            var boundaries = new[] { rankWidth, dataX }.Concat(columnX.Skip(1));
            var table = new Table<long>(parent, rect, boundaries, columns.ToArray(),
                (root, bounds, height) => CreateScrollView(root, bounds, height, true, wheelStep: 35f, maximumSpeed: 20f, positions: _nativeScrollPositions, id: scrollId).content, "No trading activity yet.");
            LeaderboardRow[] entries = Array.Empty<LeaderboardRow>();
            void RefreshOrder() => table.SetOrder(RankLeaderboard(entries, commodity).Select(e => e.Player).ToArray(), LeaderRank);
            void AddHeader(Rect bounds, string label, LeaderMetric metric) => table.AddHeader(bounds, label, () =>
            {
                SelectLeaderboardMetric(metric);
                RefreshOrder();
            }, () => _leaderMetric == metric,
                () => (metric == LeaderMetric.Favourite || metric == LeaderMetric.Player || metric == LeaderMetric.Rank)
                    ? _leaderMetric != metric || !_leaderSortDescending
                    : _leaderMetric == metric && !_leaderSortDescending, true);
            AddHeader(new Rect(4, 5, rankWidth - 6, 32), "Rank", LeaderMetric.Rank);
            AddHeader(new Rect(rankWidth + 9, 5, contributorWidth - 14, 32), "Player", LeaderMetric.Player);
            for (int col = 0; col < headings.Length; col++)
                AddHeader(metrics[col] == LeaderMetric.Favourite ? new Rect(columnX[col] + 5, 5, favouriteWidth - 10, 32)
                    : new Rect(columnX[col], 5, columnWidths[col] - 5f, 32f), headings[col], metrics[col]);

            Action updateValues = () =>
            {
                long[] totals = commodity ? new[] { entries.Sum(e => e.Selected) } :
                    new[] { entries.Sum(e => e.Coins), entries.Sum(e => e.Items), entries.Sum(e => e.Trades), entries.Sum(e => e.Upgrades) };
                table.SetRows(entries, entry => entry.Player, (entry, column) =>
                {
                    if (column == 0)
                        return entry.Name;
                    if (!commodity && column == 5)
                        return entry.Favourite;
                    long value = commodity ? entry.Selected : column switch
                    { 1 => entry.Coins, 2 => entry.Items, 3 => entry.Trades, _ => entry.Upgrades };
                    return LeaderValue(value, totals[column - 1], _leaderPercent);
                }, (entry, column) => !commodity && column == 5 ? FavouriteIcon(entry.Favourite) : null);
            };
            _nativeRankingValues = updateValues;
            _updateRankingRows = next =>
            {
                entries = next;
                updateValues();
                RefreshOrder();
            };
        }

        private string LeaderRank(int index, int count) =>
            (_leaderMetric == LeaderMetric.Rank && _leaderSortDescending ? count - index : index + 1).ToString();

        private LeaderboardRow[] RankLeaderboard(LeaderboardRow[] entries, bool commodity)
        {
            LeaderboardRow[] ranked;
            if (_leaderMetric == LeaderMetric.Rank)
            {
                var canonical = entries.OrderByDescending(row => commodity ? row.Selected : row.Coins).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase);
                ranked = (_leaderSortDescending ? canonical.Reverse() : canonical).ToArray();
            }
            else
            {
                var sorted = _leaderMetric == LeaderMetric.Favourite ? entries.OrderBy(row => row.Favourite, StringComparer.OrdinalIgnoreCase) :
                    _leaderMetric == LeaderMetric.Player ? entries.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase) :
                    entries.OrderBy(row => _leaderMetric == LeaderMetric.Items ? row.Items :
                        _leaderMetric == LeaderMetric.Bounties ? row.Trades : _leaderMetric == LeaderMetric.Upgrades ? row.Upgrades :
                        _leaderMetric == LeaderMetric.Commodity ? row.Selected : row.Coins);
                ranked = (_leaderSortDescending ? sorted.Reverse() : sorted).ToArray();
            }
            return ranked;
        }
    }
}
