using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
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
                columnX[col] = columnX[col - 1] + columnWidths[col - 1];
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
                    update();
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
            // Keep only the header grid stationary; body lines belong to the scroll content.
            AddFill(list, new Rect(rankWidth, 4, 1, 37), line);
            AddFill(list, new Rect(dataX, 4, 1, 37), line);
            for (int col = 1; col < headings.Length; col++)
                AddFill(list, new Rect(columnX[col], 4, 1, 37), line);
            const float bodyX = 4f;
            float bodyHeight = Mathf.Max(rect.height - 47f, entries.Length * rowPitch + 4f);
            Transform content = AddScroll(list, new Rect(bodyX, 41, rect.width - 8, rect.height - 47),
                bodyHeight, scrollId, style: ScrollStyle.Ranking);
            // Keep row guides inside the viewport mask and aligned with the scrolling entries.
            AddFill(content, new Rect(rankWidth - bodyX, 0, 1, bodyHeight), line);
            AddFill(content, new Rect(dataX - bodyX, 0, 1, bodyHeight), line);
            for (int col = 1; col < headings.Length; col++)
                AddFill(content, new Rect(columnX[col] - bodyX, 0, 1, bodyHeight), line);
            for (float y = rowPitch + 1f; y < bodyHeight; y += rowPitch)
                AddFill(content, new Rect(0, y, width - 7f, 1), line);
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
                    AddText(row, new Rect(columnX[col] - 4, 0, columnWidths[col] - 5, 33),
                        LeaderValue(values[col], totals[col], _leaderPercent), 16, false, Color.white,
                        TextAnchor.MiddleRight);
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
