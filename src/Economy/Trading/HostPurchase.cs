using System;
using System.IO;
using UnityEngine;

namespace ValeriusEconomy
{
    internal enum HostPurchaseStatus
    {
        Pending, Delivered, Refunded, PaymentChanged, Blocked
    }

    public partial class Plugin
    {
        private PaymentJournal _hostPurchase;
        private bool _hostPurchaseLoaded;
        private bool _hostPurchaseBlocked;
        private float _nextHostRecovery;
        private string HostPurchasePath => Path.Combine(WorldStorage.Root, "purchase_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private bool HasHostContext => ZNet.instance != null && ZNet.instance.IsServer() &&
            _mailWorld != 0 && _mailWorld == WorldUid && World.IsHost(_mailWorld) &&
            Player.m_localPlayer != null && _mailPlayer != 0 && _mailPlayer == Player.m_localPlayer.GetPlayerID();

        private void ResetHostPurchase()
        {
            _hostPurchase = null;
            _hostPurchaseLoaded = false;
            _hostPurchaseBlocked = false;
            _nextHostRecovery = 0f;
        }

        /// <summary>
        /// Loads unresolved host payment records and blocks ambiguous cross-session recovery.
        /// </summary>
        private bool LoadHostPurchase()
        {
            if (!HasHostContext || _hostPurchaseBlocked)
                return false;
            if (_hostPurchaseLoaded)
                return true;
            _hostPurchaseLoaded = true;
            try
            {
                if (!File.Exists(HostPurchasePath))
                    return true;
                _hostPurchase = XmlFiles.Read<PaymentJournal>(HostPurchasePath, PaymentXml);
                // Valheim saves character inventory and world drops separately from the economy.
                // A journal from a previous session cannot establish which mutations reached disk.
                BlockHostPurchase();
                return false;
            }
            catch (Exception error)
            {
                _hostPurchaseBlocked = true;
                Log.LogError(Diagnostics.Message(Diagnostic.PaymentJournalUnreadable, error));
                return false;
            }
        }

        private void BlockHostPurchase()
        {
            _hostPurchaseBlocked = true;
            Log.LogWarning(Diagnostics.Message(Diagnostic.HostPurchaseReconciliation, HostPurchasePath, _hostPurchase?.Stage));
        }

        /// <summary>
        /// Journals payment, commits the purchase and delivers its recorded outcome.
        /// </summary>
        private HostPurchaseStatus PurchaseHost(BuyListing listing, int quantity, int price)
        {
            if (!HasHostContext)
                return HostPurchaseStatus.Pending;
            if (!LoadHostPurchase())
                return HostPurchaseStatus.Blocked;
            if (_hostPurchase != null || World.SavePending)
                return HostPurchaseStatus.Pending;

            _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
            long token = ++_requestSequence;
            while (State.Receipt(_mailPlayer, token) != null)
                token = ++_requestSequence;
            _hostPurchase = new PaymentJournal
            {
                Token = token,
                Status = PaymentStage.TakingPayment,
                Prefabs = new[] { Prefabs.Coins },
                Amounts = new[] { price }
            };
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;

            PaymentResult payment = TakePayment(_hostPurchase.Prefabs, _hostPurchase.Amounts);
            if (payment == PaymentResult.Interrupted)
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }
            if (payment == PaymentResult.Changed)
                return DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked)
                    ? HostPurchaseStatus.PaymentChanged : HostPurchaseStatus.Blocked;
            _hostPurchase.Status = PaymentStage.Paid;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;

            var receipt = new TransactionReceipt
            {
                Player = _mailPlayer,
                Token = token,
                Kind = Protocol.Name(Request.Buy),
                Merchant = listing.Merchant,
                Prefab = listing.Prefab,
                Count = quantity,
                Coins = price,
                Items = new[] { listing.Prefab },
                Amounts = new[] { quantity }
            };
            try
            {
                if (!PersistPurchase(listing, receipt))
                {
                    // Wait for the rolled-back state to be durable before returning payment.
                    return World.SavePending ? HostPurchaseStatus.Pending : FinishHostPurchase();
                }
            }
            catch (Exception error)
            {
                BlockHostPurchase();
                Log.LogError(Diagnostics.Message(Diagnostic.StateChangeFailed, error));
                return HostPurchaseStatus.Blocked;
            }
            return FinishHostPurchase();
        }

        /// <summary>
        /// Retries safe recovery of an unresolved purchase in the current session.
        /// </summary>
        private void RecoverHostPurchase()
        {
            if (GalleryActive || !LoadHostPurchase() || _hostPurchase == null || World.SavePending ||
                Time.unscaledTime < _nextHostRecovery)
                return;
            _nextHostRecovery = Time.unscaledTime + PaymentRecoverySeconds;
            if (_hostPurchase.Status == PaymentStage.Applied)
            {
                AcknowledgeHostPurchase();
                return;
            }
            HostPurchaseStatus status = FinishHostPurchase();
            if (status == HostPurchaseStatus.Refunded || status == HostPurchaseStatus.Delivered)
            {
                BuyFeedback(status == HostPurchaseStatus.Delivered ? "Pending purchase delivered." : PaymentReturned,
                    status != HostPurchaseStatus.Delivered);
                _nativeDirty = true;
            }
        }

        /// <summary>
        /// Delivers a committed purchase or refunds payment if no receipt exists.
        /// </summary>
        private HostPurchaseStatus FinishHostPurchase()
        {
            if (!HasHostContext || World.SavePending || _hostPurchase == null)
                return HostPurchaseStatus.Pending;
            if (_hostPurchaseBlocked || _hostPurchase.Status != PaymentStage.Paid)
                return HostPurchaseStatus.Blocked;
            TransactionReceipt receipt = State.Receipt(_mailPlayer, _hostPurchase.Token);
            if (receipt != null && (Protocol.ReadRequest(receipt.Kind) != Request.Buy || receipt.Coins != _hostPurchase.Amounts[0] ||
                string.IsNullOrEmpty(receipt.Prefab) || receipt.Count <= 0))
            {
                BlockHostPurchase();
                return HostPurchaseStatus.Blocked;
            }

            // Without a committed receipt, return payment instead of charging for a failed purchase.
            string prefab = receipt == null ? Prefabs.Coins : receipt.Prefab;
            int quantity = receipt == null ? _hostPurchase.Amounts[0] : receipt.Count;
            if (!Compatibility.Registered(prefab) || Player.m_localPlayer.GetInventory() == null)
                return HostPurchaseStatus.Pending;
            _hostPurchase.Status = PaymentStage.ApplyingOutcome;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;
            try
            {
                if (!DeliverReward(Player.m_localPlayer, new RewardItemSpec { Prefab = prefab, Amount = quantity }))
                {
                    // A false result means delivery did not begin. Keep the journal recoverable.
                    _hostPurchase.Status = PaymentStage.Paid;
                    _nextHostRecovery = Time.unscaledTime + PaymentRecoverySeconds;
                    return SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked) ? HostPurchaseStatus.Pending : HostPurchaseStatus.Blocked;
                }
            }
            catch (Exception error)
            {
                BlockHostPurchase();
                Log.LogError(Diagnostics.Message(Diagnostic.PurchaseDeliveryInterrupted, error));
                return HostPurchaseStatus.Blocked;
            }
            _hostPurchase.Status = PaymentStage.Applied;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
                return HostPurchaseStatus.Blocked;
            AcknowledgeHostPurchase();
            return receipt == null ? HostPurchaseStatus.Refunded : HostPurchaseStatus.Delivered;
        }

        private void AcknowledgeHostPurchase()
        {
            if (!AcknowledgeReceipt(_mailPlayer, _hostPurchase.Token))
                return;
            DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked);
        }

        private static string HostPurchaseMessage(HostPurchaseStatus status)
        {
            switch (status)
            {
                case HostPurchaseStatus.Refunded:
                    return PaymentReturned;
                case HostPurchaseStatus.PaymentChanged:
                    return PaymentChanged;
                case HostPurchaseStatus.Blocked:
                    return "Purchase recovery requires attention. Check the log before retrying.";
                default:
                    return "Purchase recovery pending. Wait for the previous transaction to finish.";
            }
        }
    }
}
