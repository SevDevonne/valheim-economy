using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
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
                    _nativeScrollPositions[CommodityScrollId] = scroll.verticalNormalizedPosition;
            });
            _nativeCommodityTableParent = board;
            RefreshCommodityRankingTable();
        }

        private void RefreshCommodityRankingTable()
        {
            if (_nativeCommodityTableParent == null || MenuState == null)
                return;
            if (_nativeCommodityTable != null)
            {
                _nativeCommodityTable.gameObject.SetActive(false);
                Destroy(_nativeCommodityTable.gameObject);
            }
            var entries = MenuState.LeaderEntries.Where(e => e != null).ToArray();
            Transform table = _nativeCommodityTable = AddContainer(_nativeCommodityTableParent, new Rect(233, 56, 583, 508), false).transform;
            AddText(table, new Rect(13, 5, 557, 38),
                string.IsNullOrEmpty(_leaderCommodity) ? "All Commodities" : ItemLabel(_leaderCommodity),
                22, true, NativeHeadingColor);
            if (!string.IsNullOrEmpty(_leaderCommodity))
                AddIcon(table, new Rect(522, 2, 41, 41), _leaderCommodity);
            LeaderboardRow[] rows = entries.GroupBy(e => e.Player).Select(group => new LeaderboardRow
            {
                Name = group.Select(e => e.PlayerName).FirstOrDefault(n => !string.IsNullOrEmpty(n))
                    ?? group.Key.ToString(),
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
                _nativeCommodityOptions.Add(NativeCommodityOption(prefab, ItemLabel(prefab)));
        }

        private void RefreshNativeCommodityList()
        {
            if (_nativeCommodityList == null)
                return;
            string search = (_leaderSearch ?? "").Trim();
            int visible = 0;
            foreach (NativeCommodityOptionRow option in _nativeCommodityOptions)
            {
                bool show = search.Length == 0 ||
                    option.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                if (option.Element == null)
                    continue;
                option.Element.SetActive(show);
                if (!show)
                    continue;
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
                option.Label.color = active ? NativeHeadingColor : Color.white;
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
                    _nativeContent = ReadMenuContent();
            });
            if (!string.IsNullOrEmpty(prefab))
                AddIcon(row, new Rect(5, 2, 21, 21), prefab);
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
    }
}
