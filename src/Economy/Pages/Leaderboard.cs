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
        private static Sprite _journalSprite;
        private Button NativeHammerTab(Transform parent, Rect rect, string label, Action action, bool selected)
        {
            Button button = AddButton(parent, rect, label, action);
            if (button == null || !(button.targetGraphic is Image target))
            {

                return button;
            }

            Sprite[] sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            Sprite FindTabSprite(string name) => Array.Find(sprites, sprite => sprite != null && sprite.name == name);
            Sprite normal = FindTabSprite("button_tab");
            Sprite active = FindTabSprite("button_tab_selected");
            Sprite hover = FindTabSprite("button_tab_hover");
            Sprite disabled = FindTabSprite("button_tab_disabled");
            if (normal == null || active == null)
            {
                return button;
            }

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
            {
                return total <= 0 ? "0%" : (100.0 * value / total).ToString("0.#") + "%";
            }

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
            {
                foreach (Text label in active.GetComponentsInChildren<Text>(true))
                {
                    label.color = NativeHeadingColor;
                }
            }

            Button percentage = AddButton(board, new Rect(751, 6, 64, 38), _leaderPercent ? "#" : "%", () => _leaderPercent = !_leaderPercent);
            NativeHoverLabel(percentage, new Rect(751, 6, 64, 38), "Toggle view between percentage and quantity");
            AddDivider(board, 9, 46, 806);
            if (_leaderCommodities)
            {
                BuildNativeCommodityRanking(board);
            }
            else
            {
                BuildNativeOverviewRanking(root, board, MenuState.LeaderEntries.ToArray());
            }
        }

        private static string LeaderPlayerName(IGrouping<long, MerchantLeaderboardEntry> group) =>
            group.Select(entry => entry.PlayerName).FirstOrDefault(name => !string.IsNullOrEmpty(name)) ?? group.Key.ToString();

        private void BuildNativeOverviewRanking(Transform root, Transform board, MerchantLeaderboardEntry[] entries)
        {
            LeaderboardRow[] rows = entries.GroupBy(e => e.Player).Select(group => new LeaderboardRow
            {
                Name = LeaderPlayerName(group),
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
            Sprite sprite = NativeSprite("texts_icon", ref _journalSprite);
            if (sprite == null)
            {
                return null;
            }

            Sprite enhanced = NativeContrastRaven(sprite);
            Image image = AddSprite(parent, rect, enhanced != null ? enhanced : sprite);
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

            if (Instance.GalleryActive)
            {
                Instance.CloseGallery();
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
            internal long Coins, Items, Trades, Upgrades, Selected;
        }

        private void InvalidateLeaderboardCache()
        {
            _nativeDirty = true;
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
        private readonly System.Collections.Generic.List<NativeCommodityOptionRow> _nativeCommodityOptions =
            new System.Collections.Generic.List<NativeCommodityOptionRow>();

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
            Transform selector = AddContainer(board, new Rect(8, 56, 217, 508), false).transform;
            InputField field = AddInput(selector, new Rect(7, 7, 203, 36),
                new Rect(9, 0, 184, 36), _leaderSearch, 18, TextAnchor.MiddleLeft,
                InputField.ContentType.Standard, true, "FILTER");
            field.onValueChanged.AddListener(value =>
            {
                _leaderSearch = value;
                RefreshNativeCommodityList();
                Canvas.ForceUpdateCanvases();
                var filterScroll = _nativeCommodityList.parent.GetComponent<ScrollRect>();
                (filterScroll as NativeListScroll)?.CancelWheel();
                filterScroll.verticalNormalizedPosition = 1f;
                _nativeScrollPositions[CommodityScrollId] = 1f;
            });
            _nativeSearchField = field;
            _nativeCommodityList = AddScroll(selector, new Rect(7, 51, 203, 450),
                450, CommodityScrollId, style: ScrollStyle.CommodityList);
            BuildNativeCommodityOptions();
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

        private void RefreshCommodityRankingTable()
        {
            if (_nativeCommodityTableParent == null || MenuState == null)
            {
                return;
            }

            if (_nativeCommodityTable != null)
            {
                _nativeCommodityTable.gameObject.SetActive(false);
                Destroy(_nativeCommodityTable.gameObject);
            }
            var entries = MenuState.LeaderEntries.ToArray();
            Transform table = _nativeCommodityTable = AddContainer(_nativeCommodityTableParent, new Rect(233, 56, 583, 508), false).transform;
            AddText(table, new Rect(13, 5, 557, 38),
                string.IsNullOrEmpty(_leaderCommodity) ? "All Commodities" : ItemLabel(_leaderCommodity),
                22, true, NativeHeadingColor);
            if (!string.IsNullOrEmpty(_leaderCommodity))
            {
                AddIcon(table, new Rect(522, 2, 41, 41), _leaderCommodity);
            }

            LeaderboardRow[] rows = entries.GroupBy(e => e.Player).Select(group => new LeaderboardRow
            {
                Name = LeaderPlayerName(group),
                Selected = string.IsNullOrEmpty(_leaderCommodity)
                    ? group.Sum(e => e.TradedItems)
                    : group.Sum(e => e.TradedCommodityAmount(_leaderCommodity))
            }).ToArray();
            NativeLeaderboardTable(table, new Rect(8, 46, 567, 453), rows,
                new[] { "Amount" }, new[] { LeaderMetric.Commodity }, "commodity");
        }

        private void BuildNativeCommodityOptions()
        {
            _nativeCommodityOptions.Clear();
            _nativeCommodityOptions.Add(NativeCommodityOption("", "Show All"));
            foreach (string prefab in BountyCatalog.ListedCommodities()
                .OrderBy(ItemLabel, StringComparer.OrdinalIgnoreCase))
            {
                _nativeCommodityOptions.Add(NativeCommodityOption(prefab, ItemLabel(prefab)));
            }
        }

        private void RefreshNativeCommodityList()
        {
            if (_nativeCommodityList == null)
            {
                return;
            }

            string search = (_leaderSearch ?? "").Trim();
            int visible = 0;
            foreach (NativeCommodityOptionRow option in _nativeCommodityOptions)
            {
                bool show = search.Length == 0 ||
                    option.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                if (option.Element == null)
                {
                    continue;
                }

                option.Element.SetActive(show);
                if (!show)
                {
                    continue;
                }

                SetRect(option.Element, new Rect(2, 2 + visible * NativeListScroll.RowHeight, 190, 25));
                bool active = string.Equals(option.Prefab, _leaderCommodity, StringComparison.Ordinal);
                NativeStyleCommodityOption(option, active);
                visible++;
            }
            RectTransform content = _nativeCommodityList.GetComponent<RectTransform>();
            Vector2 size = content.sizeDelta;
            size.y = Mathf.Max(450f, visible * NativeListScroll.RowHeight + 4f);
            content.sizeDelta = size;
        }

        private static void NativeStyleCommodityOption(NativeCommodityOptionRow option, bool active)
        {
            option.Surface.color = NativeWithAlpha(NativeRowColor, active ? .28f : .20f);
            if (option.Label != null)
            {
                option.Label.color = active ? NativeHeadingColor : Color.white;
            }
        }

        private NativeCommodityOptionRow NativeCommodityOption(string prefab, string label)
        {
            Transform row = AddContainer(_nativeCommodityList,
                new Rect(2, 2, 190, 25), false).transform;
            Image surface = row.gameObject.AddComponent<Image>();
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(() =>
            {
                _leaderCommodity = prefab;
                _leaderMetric = LeaderMetric.Commodity;
                _leaderSortDescending = true;
                foreach (var option in _nativeCommodityOptions)
                {
                    bool active = option.Prefab == _leaderCommodity;
                    NativeStyleCommodityOption(option, active);
                }
                RefreshCommodityRankingTable();
                if (!GalleryActive)
                {
                    _nativeContent = ReadMenuContent();
                }
            });
            if (!string.IsNullOrEmpty(prefab))
            {
                AddIcon(row, new Rect(5, 2, 21, 21), prefab);
            }

            Text text = AddText(row, new Rect(31, 0, 156, 25), label, 15);
            return new NativeCommodityOptionRow
            {
                Element = row.gameObject,
                Surface = surface,
                Label = text,
                Prefab = prefab,
                Name = label
            };
        }

        private void NativeLeaderboardTable(Transform parent, Rect rect, LeaderboardRow[] entries,
            string[] headings, LeaderMetric[] metrics, string scrollId)
        {
            Transform list = AddContainer(parent, rect, false).transform;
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

            Color line = NativeGridLine;
            var headers = new List<Action>();
            var rowObjects = new Dictionary<LeaderboardRow, Transform>();
            var rankLabels = new Dictionary<LeaderboardRow, Text>();
            const float rowPitch = 35f;
            void RefreshOrder()
            {
                LeaderboardRow[] ranked = RankLeaderboard(entries, commodity);
                for (int i = 0; i < ranked.Length; i++)
                {
                    LeaderboardRow entry = ranked[i];
                    SetRect(rowObjects[entry].gameObject, new Rect(1, 2 + i * rowPitch, width - 4, 33));
                    rankLabels[entry].text = LeaderRank(i, ranked.Length);
                }
                foreach (Action update in headers)
                {
                    update();
                }
            }
            void AddHeader(Rect bounds, string label, LeaderMetric metric)
            {
                Action<bool, bool> update = NativeLeaderboardAction(list, bounds, label, () =>
                {
                    SelectLeaderboardMetric(metric);
                    RefreshOrder();
                });
                headers.Add(() => update(_leaderMetric == metric, (metric == LeaderMetric.Favourite || metric == LeaderMetric.Player || metric == LeaderMetric.Rank)
                    ? _leaderMetric != metric || !_leaderSortDescending
                    : _leaderMetric == metric && !_leaderSortDescending));
            }
            AddHeader(new Rect(4, 5, rankWidth - 6, 32), "Rank", LeaderMetric.Rank);
            AddHeader(new Rect(rankWidth + 9, 5, contributorWidth - 14, 32), "Player", LeaderMetric.Player);
            for (int col = 0; col < headings.Length; col++)
            {
                LeaderMetric metric = metrics[col];
                Rect bounds = metric == LeaderMetric.Favourite ? new Rect(columnX[col] + 5, 5, favouriteWidth - 10, 32)
                    : new Rect(columnX[col], 5, columnWidths[col] - 5f, 32f);
                AddHeader(bounds, headings[col], metric);
            }
            AddFill(list, new Rect(3, 39, width - 6, 1), line);
            // Only the header grid stays fixed while rows scroll.
            AddFill(list, new Rect(rankWidth, 4, 1, 37), line);
            AddFill(list, new Rect(dataX, 4, 1, 37), line);
            for (int col = 1; col < headings.Length; col++)
            {
                AddFill(list, new Rect(columnX[col], 4, 1, 37), line);
            }

            const float bodyX = 4f;
            float bodyHeight = Mathf.Max(rect.height - 47f, entries.Length * rowPitch + 4f);
            Transform content = AddScroll(list, new Rect(bodyX, 41, rect.width - 8, rect.height - 47),
                bodyHeight, scrollId, style: ScrollStyle.Ranking);
            AddFill(content, new Rect(rankWidth - bodyX, 0, 1, bodyHeight), line);
            AddFill(content, new Rect(dataX - bodyX, 0, 1, bodyHeight), line);
            for (int col = 1; col < headings.Length; col++)
            {
                AddFill(content, new Rect(columnX[col] - bodyX, 0, 1, bodyHeight), line);
            }

            for (float y = rowPitch + 1f; y < bodyHeight; y += rowPitch)
            {
                AddFill(content, new Rect(0, y, width - 7f, 1), line);
            }

            long[] totals = commodity ? new[] { entries.Sum(e => e.Selected) } : new[] { entries.Sum(e => e.Coins), entries.Sum(e => e.Items), entries.Sum(e => e.Trades), entries.Sum(e => e.Upgrades) };
            for (int i = 0; i < entries.Length; i++)
            {
                LeaderboardRow entry = entries[i];
                Transform row = AddContainer(content, new Rect(1, 2 + i * rowPitch, width - 4, 33), false).transform;
                AddFill(row, new Rect(0, 0, width - 4, 33), NativeWithAlpha(NativeRowColor, .26f));
                rowObjects.Add(entry, row);
                rankLabels.Add(entry, AddText(row, new Rect(7, 0, 51, 33), "", 16, false, Color.white, TextAnchor.MiddleCenter));
                AddText(row, new Rect(rankWidth + 6, 0, contributorWidth - 14, 33), entry.Name, 16);
                long[] values = commodity ? new[] { entry.Selected } :
                    new[] { entry.Coins, entry.Items, entry.Trades, entry.Upgrades };
                for (int col = 0; col < values.Length; col++)
                {
                    AddText(row, new Rect(columnX[col] - 4, 0, columnWidths[col] - 5, 33),
                        LeaderValue(values[col], totals[col], _leaderPercent), 16, false, Color.white,
                        TextAnchor.MiddleRight);
                }

                if (!commodity)
                {
                    float x = columnX[4] + 4;
                    Image icon = AddIcon(row, new Rect(x, 6, 21, 21), FavouriteIcon(entry.Favourite));
                    float offset = icon == null ? 0 : 25;
                    AddText(row, new Rect(x + offset, 0, favouriteWidth - 17 - offset, 33), entry.Favourite, 15, false, Color.white, TextAnchor.MiddleLeft);
                }
            }
            RefreshOrder();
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

        private Action<bool, bool> NativeLeaderboardAction(Transform parent, Rect rect, string label, Action handler)
        {
            GameObject area = AddContainer(parent, rect, false);
            Image surface = area.AddComponent<Image>();
            surface.color = NativeHitArea;
            Button button = area.AddComponent<Button>();
            button.targetGraphic = surface;
            button.interactable = !GalleryActive;
            button.onClick.AddListener(() => handler());
            Text heading = AddText(area.transform, new Rect(0, 0, rect.width - 14f, rect.height),
                label, 16, false, Color.white, TextAnchor.MiddleCenter);
            float textWidth = Mathf.Min(rect.width - 14f, heading.preferredWidth + 2f);
            float left = (rect.width - textWidth - 12f) / 2f;
            SetRect(heading.gameObject, new Rect(left, 0, textWidth, rect.height));
            var triangle = AddContainer(area.transform, new Rect(left + textWidth + 4f, (rect.height - 6f) / 2f, 8f, 6f), false)
                .AddComponent<NativeSortTriangle>();
            triangle.raycastTarget = false;
            return (selected, ascending) =>
            {
                Color tint = selected ? NativeHeadingColor : Color.white;
                heading.color = tint;
                triangle.color = tint;
                triangle.Ascending = ascending;
                triangle.SetVerticesDirty();
            };
        }
    }
}
