using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void RegisterMailboxPage() => _window.RegisterPage((int)MenuPage.Mailbox,
            BuildMailbox, RefreshMailboxData, ClearMailboxControls, () => new Vector2(MenuWindowWidth, MenuWindowHeight));

        private const string MailOrderLabel = "Mail Orders";
        private enum MailboxView { Home, Inbox, Receipt, Discard }
        private MailboxView CurrentMailboxView => _mailReceipt.Count > 0 ? MailboxView.Receipt :
            _mailDiscard != null ? MailboxView.Discard : _mailInbox ? MailboxView.Inbox : MailboxView.Home;
        private bool _mailInbox;
        private Action _refreshInbox, _refreshMailboxHome, _refreshDiscard;

        private void ClearMailboxControls() => _refreshInbox = _refreshMailboxHome = _refreshDiscard = null;

        private void RefreshMailboxData()
        {
            switch (CurrentMailboxView)
            {
                case MailboxView.Home:
                    _refreshMailboxHome?.Invoke();
                    break;
                case MailboxView.Inbox:
                    _refreshInbox?.Invoke();
                    break;
                case MailboxView.Discard:
                    _refreshDiscard?.Invoke();
                    break;
                case MailboxView.Receipt:
                    if (_window.Page != null)
                        BuildMailReceipt(_window.Page.transform);
                    break;
            }
        }
        private int _mailFee;
        private float _mailKm;
        private long _mailQuoteToken, _mailCartToken, _mailClaimToken;
        private const float MailResponseTimeout = 10f;
        private float _mailClaimExpires, _mailQuoteExpires;
        private string _mailMessage;
        private readonly HashSet<string> _mailSelected = new HashSet<string>(StringComparer.Ordinal);
        private MailItem[] _mailDiscard;
        private bool _mailDiscardPending;
        private bool MailActionsAvailable => _mailClaimToken == 0 && _mailRecovery == null && !_mailRecoveryBlocked;
        private readonly Dictionary<string, long> _mailReceipt = new Dictionary<string, long>(StringComparer.Ordinal);
        private bool MailMode => _navigation.Page == MenuPage.PostalTrade;
        private int Postage => MailMode ? _mailFee : 0;
        private string PostageLabel => "Postage (" + _mailKm.ToString("0.##") + " km)";
        private bool CanPayPostage => !MailMode || (Postage > 0 && (RestrictionsRemoved || InventoryAmount(Prefabs.Coins) >= Postage));

        internal static void OpenMailbox(Transform anchor)
        {
            if (Instance == null)
            {
                return;
            }

            var plugin = Instance;
            plugin.ShowInfo(EconomyState.Types.First(), false, anchor);
            plugin._navigation.Open(MenuPage.Mailbox);
            plugin._mailMessage = null;
            plugin._mailQuoteToken = 0;
            plugin._menuUpdatePending = true;
            plugin._mailInbox = false;
        }

        private void BuildMailbox(Transform root)
        {
            if (_mailReceipt.Count > 0)
            {
                BuildMailReceipt(root);
                return;
            }
            if (_mailDiscard != null)
            {
                BuildDiscardConfirmation(root);
                return;
            }
            if (_mailInbox)
            {
                BuildMailInbox(root);
                return;
            }
            BuildMailboxHome(root);
        }

        private void BuildMailReceipt(Transform root) =>
            NativeAccountingConfirmation(root, "Mail Received", _mailReceipt, null, DismissMailReceipt, true, receivedOnly: true);

        private void BuildMailboxHome(Transform root)
        {
            const float width = 390f, merchantY = 152f, pitch = 43f;
            Rect bounds = new Rect((MenuBodyWidth - width) / 2f, 0, width, merchantY + pitch + 19f);
            Transform modal = CreateWindowDialog(root, "Mail Box", bounds, !IsMailbox);
            NativeUI.CreateButton(modal, CloseInfo, "X", new Rect(width - 43, 12, 31, 31));
            Button inbox = CreatePrimaryButton(modal, () => { _mailInbox = true; _mailMessage = null; _menuUpdatePending = true; },
                "Open Mail", new Rect(25, 69, width - 50, 37));
            NativeUI.CreateText(modal, "Merchants", new Rect(25, 119, width - 50, 28), 20, NativeUI.NativeHeadingFont(),
                NativeHeadingColor, TextAnchor.MiddleCenter);
            const float listWidth = width - 50f;
            var list = CreateScrollView(modal, new Rect(25, merchantY, listWidth, pitch), pitch, false, wheelStep: pitch);
            Rect rowBounds = new Rect(0, 0, listWidth - 10f, 37);
            var merchants = EconomyState.Types.ToDictionary(merchant => merchant,
                merchant => NativeUI.CreateButton(list.content, () => SelectMailMerchant(merchant), merchant, rowBounds));
            var ownShopkeepers = new Dictionary<string, Button>(StringComparer.Ordinal);
            Text empty = NativeUI.CreateText(modal, "", new Rect(25, merchantY, listWidth, 37), 14, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            Text message = NativeUI.CreateText(modal, "", new Rect(12, merchantY, width - 24, 34), 14, null,
                NativeSecondaryText, TextAnchor.MiddleCenter);
            _refreshMailboxHome = () =>
            {
                bool available = _mailQuoteToken == 0 && _mailCartToken == 0 && _mailClaimToken == 0;
                SetButtonEnabled(inbox, available && ReadyMail > 0);
                int row = 0;
                foreach (string merchant in EconomyState.Types)
                {
                    Button button = merchants[merchant];
                    bool unlocked = State != null && DevelopmentTuning.HasRemoteTrading(State.Tier(merchant));
                    button.gameObject.SetActive(unlocked);
                    if (!unlocked)
                        continue;
                    NativeUI.SetRect(button.gameObject, new Rect(0, row++ * pitch, listWidth - 10f, 37));
                    SetButtonEnabled(button, available);
                }
                var shops = MailShopkeeperEntries.Where(entry => entry.Id.StartsWith("zdo:", StringComparison.Ordinal))
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Id).ToArray();
                var wanted = new HashSet<string>(shops.Select(entry => entry.Id), StringComparer.Ordinal);
                foreach (string id in ownShopkeepers.Keys.ToArray())
                {
                    if (wanted.Contains(id)) continue;
                    ownShopkeepers[id].gameObject.SetActive(false);
                    Destroy(ownShopkeepers[id].gameObject);
                    ownShopkeepers.Remove(id);
                }
                foreach (var shopkeeper in shops)
                {
                    if (!ownShopkeepers.TryGetValue(shopkeeper.Id, out var button))
                    {
                        string id = shopkeeper.Id.Substring(4);
                        button = NativeUI.CreateButton(list.content, () => OpenMailShopkeeper(id), shopkeeper.Name, rowBounds);
                        ownShopkeepers.Add(shopkeeper.Id, button);
                    }
                    SetButtonText(button, shopkeeper.Name);
                    NativeUI.SetRect(button.gameObject, new Rect(0, row++ * pitch, listWidth - 10f, 37));
                    SetButtonEnabled(button, available);
                }
                float listHeight = Math.Min(7, Math.Max(1, row)) * pitch;
                list.gameObject.SetActive(row > 0);
                ResizeScroll(list, new Rect(25, merchantY, listWidth, listHeight), Math.Max(listHeight, row * pitch));
                empty.gameObject.SetActive(row == 0);
                empty.text = State == null ? "Loading merchants..." : "No merchants have unlocked Mail Orders.";
                bool feedback = !string.IsNullOrEmpty(_mailMessage);
                float bottom = merchantY + listHeight;
                message.gameObject.SetActive(feedback);
                message.text = _mailMessage ?? "";
                NativeUI.SetRect(message.gameObject, new Rect(12, bottom, width - 24, 34));
                bounds.height = bottom + 19f + (feedback ? 36f : 0f);
                ResizeWindowDialog(root, modal, bounds);
            };
            _refreshMailboxHome();
        }

        private void SelectMailMerchant(string merchant)
        {
            if (RemoteClient)
            {
                if (!NetworkReady || WorldUid == 0L)
                {
                    _mailMessage = "World economy is still loading; retrying.";
                    _menuUpdatePending = true;
                    return;
                }
                _mailMessage = "Opening merchant...";
                SendMerchantRequest(Request.MailQuote, merchant, "", 0, null);
                _mailQuoteToken = _requestSequence;
                _mailQuoteExpires = Time.unscaledTime + MailResponseTimeout;
                _menuUpdatePending = true;
                return;
            }
            if (Player.m_localPlayer == null)
            {
                _mailMessage = "Economy: waiting for player character initialization.";
                _menuUpdatePending = true;
                return;
            }
            string failure = QuotePostage(merchant, Player.m_localPlayer.transform.position, out float km, out int fee, RestrictionsRemoved);
            if (failure != null)
            {
                _mailMessage = failure;
                _menuUpdatePending = true;
                return;
            }
            EnterMailMerchant(merchant, km, fee);
        }

        private void EnterMailMerchant(string merchant, float km, int fee)
        {
            Transform anchor = _interactionAnchor;
            ShowInfo(merchant, false, anchor);
            _navigation.Open(MenuPage.PostalTrade);
            _mailFee = fee;
            _mailKm = km;
            _menuUpdatePending = true;
        }

        private void BuildMailInbox(Transform root)
        {
            const float width = 640f, height = 530f, rowWidth = width - 49f, rowHeight = 38f, pitch = rowHeight + NativeRowGap;
            var selection = _mailSelected;
            Transform modal = CreateWindowDialog(root, "Mail", new Rect((MenuBodyWidth - width) / 2f, 0, width, height), !IsMailbox, true);
            NativeUI.AddDivider(modal, 22, 53, width - 44);
            var cells = new Dictionary<string, (ItemRow Row, Toggle Toggle, bool Registered)>(StringComparer.Ordinal);
            string[] available = Array.Empty<string>();
            Button selectAll = null, collect = null;
            Text status = null;
            bool AllSelected() => available.Length > 0 && available.All(selection.Contains);
            void RefreshSelection()
            {
                bool enabled = MailActionsAvailable;
                SetButtonText(selectAll, AllSelected() ? "Deselect All" : "Select All");
                SetButtonEnabled(selectAll, enabled && available.Length > 0);
                bool hasSelection = available.Any(selection.Contains);
                bool fits = !hasSelection || CanFitSelectedMail();
                bool canCollect = hasSelection && (fits || CanCollectSelectedMail());
                SetButtonEnabled(collect, enabled && canCollect);
                if (status != null && enabled)
                {
                    if (!fits) { status.text = canCollect ? PartialMailMessage : InventorySpaceMessage; status.gameObject.SetActive(true); }
                    else if (status.text == InventorySpaceMessage || status.text == PartialMailMessage)
                    { status.text = ""; status.gameObject.SetActive(false); if (_mailMessage == InventorySpaceMessage) _mailMessage = null; }
                }
                foreach (var pair in cells)
                {
                    pair.Value.Toggle.interactable = enabled && pair.Value.Registered;
                    pair.Value.Toggle.SetIsOnWithoutNotify(selection.Contains(pair.Key));
                }
            }
            selectAll = NativeUI.CreateButton(modal, () =>
            {
                if (!MailActionsAvailable)
                    return;
                bool select = !AllSelected();
                selection.Clear();
                if (select)
                    selection.UnionWith(available);
                RefreshSelection();
            }, "Select All", new Rect(width - 220, 15, 135, 32), false);
            CreateRefreshButton(modal, RefreshMail, new Rect(width - 79, 15, 32, 32));
            NativeUI.CreateButton(modal, CloseInfo, "X", new Rect(width - 41, 15, 31, 32));
            float buttonY = height - NativeDialogBottomPadding - NativeDialogButtonHeight;
            float maxListHeight = buttonY - 65f - 46f;
            Transform rows = CreateScrollView(modal, new Rect(20, 65, width - 40, maxListHeight), maxListHeight, false, positions: _nativeScrollPositions, id: "mail_inbox").content;
            ScrollView scroll = rows.parent.GetComponent<ScrollView>();
            Text empty = NativeUI.CreateText(rows, "No arrived items.", new Rect(0, 0, rowWidth, 40), 17, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            status = NativeUI.CreateText(modal, "", new Rect(20, buttonY - 39f, width - 40, 32), 14, null, NativeSecondaryText, TextAnchor.MiddleCenter);
            collect = CreatePrimaryButton(modal, CollectSelected, "Collect", new Rect(20, buttonY, width - 40, NativeDialogButtonHeight), false);
            _refreshInbox = () =>
            {
                MailItem[] items = VisibleMail();
                available = items.Where(item => Compatibility.Registered(item.Prefab)).Select(item => item.Prefab).ToArray();
                var registered = new HashSet<string>(available, StringComparer.Ordinal);
                selection.IntersectWith(registered);
                ReconcileRows<string, (ItemRow Row, Toggle Toggle, bool Registered), MailItem>(cells, items, item => item.Prefab, (item, i) =>
                {
                    string prefab = item.Prefab;
                    bool exists = registered.Contains(prefab);
                    ItemRow row = CreateItemRowHandle(rows, prefab, ItemLabel(prefab) + (exists ? "" : " (Unavailable)"), item.Amount.ToString(),
                        new Rect(0, i * pitch, rowWidth, rowHeight), rightPadding: 41f);
                    Toggle toggle = AddRowSelection(row.Content, new Rect(rowWidth - 30f, (rowHeight - NativeMarkerSize) / 2f,
                        NativeMarkerSize, NativeMarkerSize), selection.Contains(prefab), false);
                    toggle.onValueChanged.AddListener(value =>
                    {
                        if (MailActionsAvailable && exists)
                        {
                            if (value)
                                selection.Add(prefab);
                            else
                                selection.Remove(prefab);
                        }
                        RefreshSelection();
                    });
                    return (Row: row, Toggle: toggle, Registered: exists);
                }, (cell, item, i) =>
                {
                    NativeUI.SetRect(cell.Row.Root, new Rect(0, i * pitch, rowWidth, rowHeight));
                    cell.Row.SetQuantity(item.Amount.ToString());
                }, cell => cell.Row.Root, (cell, item) => cell.Registered == registered.Contains(item.Prefab));
                string message = _mailRecoveryBlocked ? "Interrupted collection. Contact the server admin." :
                    _mailDiscardPending ? "Discard pending..." :
                    _mailRecovery != null || _mailClaimToken != 0 ? "Collection pending..." : _mailMessage;
                if (MailActionsAvailable && selection.Count > 0 && !CanFitSelectedMail())
                    message = CanCollectSelectedMail() ? PartialMailMessage : InventorySpaceMessage;
                bool showMessage = !string.IsNullOrEmpty(message);
                status.text = message ?? "";
                status.gameObject.SetActive(showMessage);
                empty.gameObject.SetActive(items.Length == 0);
                float listHeight = maxListHeight;
                ResizeScroll(scroll, new Rect(20, 65, width - 40, listHeight), Mathf.Max(listHeight, items.Length * pitch));
                RefreshSelection();
            };
            _refreshInbox();
        }

        private void RefreshMail()
        {
            if (RemoteClient && NetworkReady)
            {
                SendMerchantRequest(Request.Sync, "", "", _clientRevision, null);
                _nextNetworkSync = Time.unscaledTime + SyncCheckSeconds;
            }
            _menuUpdatePending = true;
        }

        private void BuildDiscardConfirmation(Transform root)
        {
            MailItem[] items = _mailDiscard;
            var rows = items.Select(item => new ConfirmationEntry(item.Prefab, ItemLabel(item.Prefab),
                item.Amount.ToString("N0"), item.Prefab)).ToArray();
            var confirmation = new ListDialog(root, "Discard Mail", rows, _nativeScrollPositions, !IsMailbox,
                () => { _mailDiscard = null; _menuUpdatePending = true; }, DiscardMail, false,
                scrollId: "mail_discard", confirmLabel: "Discard", width: 480f, minimumListHeight: 40f,
                maximumListHeight: 280f, warning: "These items will be permanently lost.");
            _refreshDiscard = () =>
            {
                var current = VisibleMail().ToDictionary(item => item.Prefab, item => item.Amount, StringComparer.Ordinal);
                SetButtonEnabled(confirmation.Confirm, MailActionsAvailable && items.Length > 0 && items.All(item => current.TryGetValue(item.Prefab, out int amount) && amount == item.Amount));
            };
            _refreshDiscard();
        }

        private void DismissMailReceipt()
        {
            _mailReceipt.Clear();
            _mailInbox = ReadyMail > 0;
            _mailMessage = null;
            _menuUpdatePending = true;
        }
    }
}
