using ValeriusUI;
using static ValeriusUI.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void RegisterCommercePages()
        {
            foreach (MenuPage page in new[] { MenuPage.Commerce, MenuPage.PostalTrade })
                _window.RegisterPage((int)page, MountCommercePage, RefreshCommerceData, ClearCommerceControls,
                    () => new Vector2(MenuWindowWidth, MenuWindowHeight),
                    tick: () => { RefreshShopTimer(); RefreshBountyTimer(); RefreshCartFooter(); },
                    frame: RefreshPurchaseFeedback, availability: CommerceAvailability);
        }

        private void MountCommercePage(Transform root)
        {
            var terminal = _interactionAnchor == null ? null : _interactionAnchor.GetComponent<EconomyTerminal>();
            string title = terminal != null && !terminal.Upgrade && !terminal.IsLeaderboard ? terminal.GetHoverName() : _merchant ?? "Merchant";
            if (!BuildEconomyHeader(root, title, new Rect(17, 6, 500, 48), new Rect(792, 14, 50, 38)))
                return;
            MerchantState merchant = State.FindMerchant(_merchant);
            BuildCommerceTierHeader(root, merchant);
            BuildCommerce(root, merchant);
            _purchaseFeedback = NativeUI.CreateText(root, "", new Rect(20, 628, 805, 24), 14);
            RefreshPurchaseFeedback();
        }

        private int CommerceAvailability()
        {
            if (State == null || Player.m_localPlayer == null)
                return 0;
            int fingerprint = MailMode && CanPayPostage ? 2 : 0;
            if (_nativeCommissionTimer != null && _nativeCommissionTimer.gameObject.activeSelf && State.CooldownRemainingTicks(_merchant,
                Player.m_localPlayer.GetPlayerID(), System.DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) <= 0)
                fingerprint += 1;
            return fingerprint;
        }

        private StepMarker[] _commerceTierMarkers;
        private int _commerceRenderedTier;

        private void ClearCommerceControls()
        {
            ClearShopControls();
            ClearBountyControls();
            _commerceTierMarkers = null;
        }

        private void RefreshCommerceData()
        {
            if (_bountyTitle == null || _shopScroll == null || _commerceTierMarkers == null)
                return;
            int tier = State.Tier(_merchant);
            if (tier != _commerceRenderedTier)
            {
                foreach (StepMarker marker in _commerceTierMarkers)
                    marker.Set(tier);
                _commerceRenderedTier = tier;
            }
            RefreshBountyPanel();
            RefreshShopStock();
        }

        private void BuildCommerceTierHeader(Transform root, MerchantState merchant)
        {
            int current = merchant.Level;
            Text hint = NativeUI.CreateText(root, "", new Rect(440, 48, 340, 19), 13, null, NativeSecondaryText, TextAnchor.MiddleRight);
            _commerceTierMarkers = AddTierMarkers(root, 555f, 22.5f, current, hint);
            _commerceRenderedTier = current;
        }

        private void BuildCommerce(Transform root, MerchantState merchant)
        {
            EnsurePlayerCommissionAssignments();

            Transform left = CreateOutlinedPanel(root, new Rect(17, 78, 344, 549)).transform;
            Transform right = NativeUI.CreatePanel(root, new Rect(373, 78, 470, 549), false).transform;
            CreateOutlinedPanel(root, new Rect(373, 78, 470, 549));
            BuildBountyPanel(left);
            BuildShopPanel(right);
        }
    }
}
