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
        private const string MailOrderLabel = "Mail Orders";
        private bool _mailInbox;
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
        private bool MailMode => _navigation.Page == MenuPage.PostalTrade && !GalleryActive;
        private bool MenuMailMode => MailMode || GalleryPostal;
        private int Postage => GalleryPostal ? 75 : MailMode ? _mailFee : 0;
        private string PostageLabel => "Postage (" + (GalleryPostal ? 7.5f : _mailKm).ToString("0.##") + " km)";
        private bool CanPayPostage => !MenuMailMode || (Postage > 0 && (MenuRestrictionsRemoved || MenuInventoryAmount(Prefabs.Coins) >= Postage));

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
            plugin._nativeDirty = true;
            plugin._mailInbox = false;
        }

        private void BuildMailbox(Transform root)
        {
            if (GalleryActive && _galleryIndex == 21)
            {
                NativeAccountingConfirmation(root, "Mail Received", _galleryMail.ToDictionary(item => item.Prefab, item => (long)item.Amount), null, () => { }, true, receivedOnly: true);
                return;
            }
            if (!GalleryActive && _mailReceipt.Count > 0)
            {
                NativeAccountingConfirmation(root, "Mail Received", _mailReceipt, null, DismissMailReceipt, true, receivedOnly: true);
                return;
            }
            if (!GalleryActive && _mailDiscard != null)
            {
                BuildDiscardConfirmation(root);
                return;
            }
            if (GalleryActive ? _galleryIndex == 17 : _mailInbox)
            {
                BuildMailInbox(root);
                return;
            }
            const float width = 390f;
            const float openY = 69f, headingY = 119f, merchantY = 152f, pitch = 43f;
            string[] unlocked = MenuState == null ? Array.Empty<string>() : EconomyState.Types
                .Where(merchant => MenuRestrictionsRemoved || Tuning.Progression.HasRemoteTrading(MenuState.Tier(merchant))).ToArray();
            float height = merchantY + Math.Max(1, unlocked.Length) * pitch + 19f;
            if (!GalleryActive && !string.IsNullOrEmpty(_mailMessage))
            {
                height += 36f;
            }

            Transform modal = AddModal(root, "Mail Box", new Rect((860f - width) / 2f, 0, width, height));
            AddButton(modal, new Rect(width - 43, 12, 31, 31), "X", CloseInfo);
            bool available = _mailQuoteToken == 0 && _mailCartToken == 0 && _mailClaimToken == 0;
            AddPrimaryButton(modal, new Rect(25, openY, width - 50, 37), "Open Mail",
                () => { _mailInbox = true; _mailMessage = null; }, (GalleryActive ? _galleryMail.Length > 0 : ReadyMail > 0) && available);
            AddText(modal, new Rect(25, headingY, width - 50, 28), "Merchants", 20, true,
                NativeHeadingColor, TextAnchor.MiddleCenter);
            int row = 0;
            foreach (string merchant in unlocked)
            {
                string selected = merchant;
                AddButton(modal, new Rect(25, merchantY + row++ * pitch, width - 50, 37),
                    selected,
                    () => SelectMailMerchant(selected), available);
            }
            if (unlocked.Length == 0)
            {
                AddText(modal, new Rect(25, merchantY, width - 50, 37),
                    MenuState == null ? "Loading merchants..." : "No merchants have unlocked Mail Orders.", 14, false,
                    NativeSecondaryText, TextAnchor.MiddleCenter);
            }

            if (!GalleryActive && !string.IsNullOrEmpty(_mailMessage))
            {
                AddText(modal, new Rect(12, merchantY + Math.Max(1, row) * pitch, width - 24, 34), _mailMessage, 14, false,
                    NativeSecondaryText, TextAnchor.MiddleCenter);
            }
        }

        private void SelectMailMerchant(string merchant)
        {
            if (RemoteClient)
            {
                if (!NetworkReady || WorldUid == 0L)
                {
                    _mailMessage = "World economy is still loading; retrying.";
                    _nativeDirty = true;
                    return;
                }
                _mailMessage = "Opening merchant...";
                SendMerchantRequest(Request.MailQuote, merchant, "", 0, null);
                _mailQuoteToken = _requestSequence;
                _mailQuoteExpires = Time.unscaledTime + MailResponseTimeout;
                _nativeDirty = true;
                return;
            }
            if (Player.m_localPlayer == null)
            {
                _mailMessage = "Economy: waiting for player character initialization.";
                _nativeDirty = true;
                return;
            }
            string failure = QuotePostage(merchant, Player.m_localPlayer.transform.position, out float km, out int fee, RestrictionsRemoved);
            if (failure != null)
            {
                _mailMessage = failure;
                _nativeDirty = true;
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
            _nativeDirty = true;
        }

        private void BuildMailInbox(Transform root)
        {
            const float width = 640f, height = 530f;
            var items = GalleryActive ? _galleryMail : VisibleMail();
            var selection = GalleryActive ? _galleryMailSelected : _mailSelected;
            var available = items.Where(item => Compatibility.Registered(item.Prefab)).ToArray();
            selection.IntersectWith(available.Select(item => item.Prefab));
            bool allSelected = available.Length > 0 && available.All(item => selection.Contains(item.Prefab));
            bool enabled = MailActionsAvailable;
            Transform modal = AddModal(root, "Mail", new Rect((860f - width) / 2f, 0, width, height), true);
            AddDivider(modal, 22, 53, width - 44);
            AddButton(modal, new Rect(width - 220, 15, 135, 32), allSelected ? "Deselect All" : "Select All", () =>
            {
                selection.Clear();
                if (!allSelected)
                {
                    selection.UnionWith(available.Select(item => item.Prefab));
                }
            }, enabled && available.Length > 0);
            NativeResetButton(modal, new Rect(width - 79, 15, 32, 32), RefreshMail, refresh: true);
            AddButton(modal, new Rect(width - 41, 15, 31, 32), "X", CloseInfo);

            string message = GalleryActive ? null : _mailRecoveryBlocked ? "Interrupted collection. Contact the server admin." :
                _mailDiscardPending ? "Discard pending..." :
                _mailRecovery != null || _mailClaimToken != 0 ? "Collection pending..." : _mailMessage;
            float buttonY = height - NativeDialogBottomPadding - NativeDialogButtonHeight;
            float listHeight = buttonY - 65f - (string.IsNullOrEmpty(message) ? 12f : 46f);
            Transform rows = AddScroll(modal, new Rect(20, 65, width - 40, listHeight), Math.Max(listHeight, items.Length * 42), "mail_inbox", false);
            float rowWidth = width - 49f;
            for (int i = 0; i < items.Length; i++)
            {
                MailItem item = items[i];
                bool registered = Compatibility.Registered(item.Prefab);
                bool selected = selection.Contains(item.Prefab);
                Transform row = AddItemRow(rows, new Rect(0, i * 42, rowWidth, 38), item.Prefab,
                    ItemLabel(item.Prefab) + (registered ? "" : " (Unavailable)"), item.Amount.ToString(), rightPadding: 41f);
                Image background = row.GetComponent<Image>();
                background.raycastTarget = true;
                Rect indicator = new Rect(rowWidth - 30f, (38f - NativeTierIndicatorSize) / 2f,
                    NativeTierIndicatorSize, NativeTierIndicatorSize);
                NativeTierDisc(row, indicator, NativeInactiveTierColor, false);
                Graphic checkedFace = NativeTierDisc(row, indicator, NativeActiveTierColor);
                Toggle toggle = row.gameObject.AddComponent<Toggle>();
                toggle.targetGraphic = background;
                toggle.transition = Selectable.Transition.None;
                toggle.toggleTransition = Toggle.ToggleTransition.None;
                toggle.graphic = checkedFace;
                toggle.SetIsOnWithoutNotify(selected);
                toggle.interactable = enabled && registered && !GalleryActive;
                var navigation = toggle.navigation;
                navigation.mode = Navigation.Mode.None;
                toggle.navigation = navigation;
                toggle.onValueChanged.AddListener(value =>
                {
                    if (value)
                    {
                        selection.Add(item.Prefab);
                    }
                    else
                    {
                        selection.Remove(item.Prefab);
                    }

                    _nativeDirty = true;
                });
            }
            if (items.Length == 0)
            {
                AddText(rows, new Rect(0, 0, rowWidth, 40), "No arrived items.", 17, false, NativeSecondaryText, TextAnchor.MiddleCenter);
            }

            if (!string.IsNullOrEmpty(message))
            {
                AddText(modal, new Rect(20, buttonY - 39f, width - 40, 32), message, 14, false, NativeSecondaryText, TextAnchor.MiddleCenter);
            }

            AddPrimaryButton(modal, new Rect(20, buttonY, width - 40, NativeDialogButtonHeight), "Collect", CollectSelected,
                enabled && available.Any(item => selection.Contains(item.Prefab)));
        }

        private void RefreshMail()
        {
            if (RemoteClient && NetworkReady)
            {
                SendMerchantRequest(Request.Sync, "", "", _clientRevision, null);
                _nextNetworkSync = Time.unscaledTime + SyncCheckSeconds;
            }
            _nativeDirty = true;
        }

        private void BuildDiscardConfirmation(Transform root)
        {
            const float width = 480f;
            MailItem[] items = _mailDiscard;
            float rowsHeight = Mathf.Clamp(items.Length * 40f, 40f, 280f);
            float height = 180f + rowsHeight;
            Transform modal = AddModal(root, "Discard Mail", new Rect((860f - width) / 2f, 0, width, height));
            Transform rows = AddScroll(modal, new Rect(20, 65, width - 40, rowsHeight), Math.Max(rowsHeight, items.Length * 40), "mail_discard", false);
            for (int i = 0; i < items.Length; i++)
            {
                AddItemRow(rows, new Rect(0, i * 40, width - 65, 36), items[i].Prefab, ItemLabel(items[i].Prefab), items[i].Amount.ToString());
            }

            AddText(modal, new Rect(20, 69 + rowsHeight, width - 40, 32), "These items will be permanently lost.", 16, false,
                NativeSecondaryText, TextAnchor.MiddleCenter);
            var current = VisibleMail().ToDictionary(item => item.Prefab, item => item.Amount, StringComparer.Ordinal);
            NativeDialogActions(modal, width, height, () => _mailDiscard = null, DiscardMail,
                MailActionsAvailable && items.Length > 0 && items.All(item => current.TryGetValue(item.Prefab, out int amount) && amount == item.Amount), "Discard");
        }

        private void DiscardMail()
        {
            MailItem[] items = _mailDiscard;
            _mailDiscard = null;
            if (items == null || items.Length == 0 || !MailActionsAvailable || Player.m_localPlayer == null)
            {
                return;
            }

            string[] names = items.Select(item => item.Prefab).ToArray();
            int[] amounts = items.Select(item => item.Amount).ToArray();
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    _mailMessage = "Mailbox unavailable.";
                    return;
                }
                SendMerchantRequest(Request.MailDiscard, EconomyState.Types.First(), string.Join("|", names), 0, amounts);
                _mailClaimToken = _requestSequence;
                _mailClaimExpires = Time.unscaledTime + MailResponseTimeout;
                _mailDiscardPending = true;
                _mailMessage = null;
                return;
            }
            if (MailLocations.NearMailbox(Player.m_localPlayer.transform.position, out _) && TryDiscardMail(Player.m_localPlayer.GetPlayerID(), names, amounts))
            {
                _mailSelected.Clear();
                _mailMessage = null;
            }
            else
            {
                _mailMessage = "Mail changed or collection is pending. Review the mailbox.";
            }
        }

        private void CollectSelected()
        {
            string[] selected = VisibleMail().Where(item => _mailSelected.Contains(item.Prefab))
                .Select(item => item.Prefab).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            if (selected.Length == 0)
            {
                return;
            }

            ClaimMail(string.Join("|", selected));
        }

        private void ClaimMail(string selected)
        {
            if (ReadyMail == 0 || !MailActionsAvailable || Player.m_localPlayer == null)
            {
                return;
            }

            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    return;
                }

                SendMerchantRequest(Request.MailClaim, EconomyState.Types.First(), selected, 0, null);
                _mailClaimToken = _requestSequence;
                _mailClaimExpires = Time.unscaledTime + MailResponseTimeout;
                _nativeDirty = true;
                return;
            }
            if (!MailLocations.NearMailbox(Player.m_localPlayer.transform.position, out _) || !TryBeginMailClaim(Player.m_localPlayer.GetPlayerID(), selected, out var claim))
            {
                _mailMessage = "No collectible mail. Retry the previous selection or Select All.";
                _nativeDirty = true;
                return;
            }
            AcceptMailOffer(claim.Id, claim.Items.ToArray());
        }

        private void DismissMailReceipt()
        {
            _mailReceipt.Clear();
            _mailInbox = ReadyMail > 0;
            _mailMessage = null;
            _nativeDirty = true;
        }
    }
}
