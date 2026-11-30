using UnityEngine;

namespace ValeriusEconomy
{
    internal enum PurchaseStatus
    {
        Waiting, InvalidListing, NotOffered, BountyReserved, OutOfStock, QuantityTooLarge, MissingCoins, InsufficientCoins, Ready
    }

    public partial class Plugin
    {
        private string _buyFeedback;
        private const float ErrorFeedbackSeconds = 2f;
        private const float SuccessFeedbackSeconds = 4.5f;
        private float _buyFeedbackUntil;
        private bool _buyError;

        /// <summary>
        /// Records temporary purchase feedback using the success or error duration.
        /// </summary>
        private void BuyFeedback(string message, bool error = true)
        {
            _buyFeedback = message;
            _buyError = error;
            _buyFeedbackUntil = Time.unscaledTime + (error ? ErrorFeedbackSeconds : SuccessFeedbackSeconds);
        }

        private bool CanBuyHere => State != null && Player.m_localPlayer != null && ZNet.instance != null;

        private void EnsurePlayerCommissionAssignments()
        {
            if (!CanBuyHere || RemoteClient)
                return;
            if (BountyOffers.Ensure(State, Player.m_localPlayer.GetPlayerID(), ContractCooldownMinutes.Value, requireRefreshSchedule: true))
                Save();
        }

        private bool ItemRequestedByCurrentCommission(string merchant, string prefab)
        {
            return State != null && Player.m_localPlayer != null &&
                ItemRequestedByActiveCommission(merchant, Player.m_localPlayer.GetPlayerID(), prefab, TestModeActive);
        }

        /// <summary>
        /// Validates eligibility, stock, quantity and payment before a purchase.
        /// </summary>
        private PurchaseStatus CheckPurchase(BuyListing listing, int quantity, out int unitPrice)
        {
            unitPrice = 0;
            if (!CanBuyHere)
                return PurchaseStatus.Waiting;
            if (listing == null || listing.Merchant != _merchant || quantity <= 0 ||
                !MerchantBuyCatalog.IsRegistered(listing))
                return PurchaseStatus.InvalidListing;
            int level = State.Tier(_merchant);
            if (!MerchantBuyCatalog.IsUnlocked(listing, level, State))
                return PurchaseStatus.NotOffered;
            if (ItemRequestedByCurrentCommission(listing.Merchant, listing.Prefab))
                return PurchaseStatus.BountyReserved;
            if (State.AvailableStock(listing.Merchant, listing.Prefab, listing.BaseStock) < quantity)
                return PurchaseStatus.OutOfStock;
            unitPrice = MerchantBuyCatalog.DiscountedUnitPrice(listing, level, State);
            long cost = (long)unitPrice * quantity;
            if (cost > int.MaxValue)
                return PurchaseStatus.QuantityTooLarge;
            GameObject coinPrefab = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(Prefabs.Coins);
            ItemDrop coins = coinPrefab == null ? null : coinPrefab.GetComponent<ItemDrop>();
            if (coins == null || coins.m_itemData == null)
                return PurchaseStatus.MissingCoins;
            if (CountLocal(Player.m_localPlayer.GetInventory(), coins.m_itemData.m_shared.m_name) < cost)
                return PurchaseStatus.InsufficientCoins;
            return PurchaseStatus.Ready;
        }

        /// <summary>
        /// Submits a remote purchase or processes a local purchase at the quoted price.
        /// </summary>
        private bool ExecutePurchase(BuyListing listing, int count, int expectedUnit)
        {
            if (GalleryActive)
                return false;

            EnsurePlayerCommissionAssignments();
            PurchaseStatus status = CheckPurchase(listing, count, out int unit);
            if (status != PurchaseStatus.Ready)
            {
                BuyFeedback(PurchaseMessage(status));
                return false;
            }
            if (unit != expectedUnit)
            {
                BuyFeedback(Rejections.Message(Rejection.PricesChanged));
                return false;
            }
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    BuyFeedback(PurchaseMessage(PurchaseStatus.Waiting));
                    return false;
                }
                SendMerchantRequest(Request.Buy, listing.Merchant, listing.Prefab, count, new[] { expectedUnit });
                BuyFeedback("Purchase submitted to server.", false);
                return true;
            }
            int price = checked(unit * count);
            HostPurchaseStatus result = PurchaseHost(listing, count, price);
            if (result == HostPurchaseStatus.Delivered)
                BuyFeedback("Purchased " + count + " × " + listing.Prefab + " for " + price + " Coins.", false);
            else
                BuyFeedback(HostPurchaseMessage(result));
            return result == HostPurchaseStatus.Delivered;
        }

    }
}
