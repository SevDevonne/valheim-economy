using System;

namespace ValeriusYAMM
{
    using global::System.IO;
    using global::System.Xml.Serialization;
    using global::UnityEngine;

    public partial class Plugin
    {
        private const float PaymentRecoverySeconds = 5f;
        private static readonly XmlSerializer PaymentXml = new XmlSerializer(typeof(PaymentJournal));
        private PaymentJournal _paymentJournal;
        private bool _paymentLoaded, _paymentBlocked;
        private float _nextPaymentRecovery;
        private string PaymentPath => Path.Combine(WorldStorage.Root, "payment_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private void ResetPaymentRecovery()
        {
            ResetHostPurchase();
            _paymentJournal = null;
            _paymentLoaded = _paymentBlocked = false;
            if (_cartAwaiting) StopCartCheckout();
            _nextPaymentRecovery = 0;
        }

        private static bool SavePayment(string path, PaymentJournal journal, ref bool blocked)
        {
            try
            {
                XmlFiles.Write(path, PaymentXml, journal);
                return true;
            }
            catch (Exception ex)
            {
                blocked = true;
                Log.LogError(string.Format("Could not save the payment recovery file: {0}", ex));
                return false;
            }
        }

        private void UpdatePaymentRecovery()
        {
            if (!RemoteClient)
            {
                RecoverHostPurchase();
                return;
            }
            if (!NetworkReady || State == null || _mailWorld == 0 || _mailPlayer == 0 || _clientWorld != _mailWorld)
            {
                return;
            }

            if (!_paymentLoaded)
            {
                _paymentLoaded = true;
                try
                {
                    if (File.Exists(PaymentPath))
                    {
                        _paymentJournal = XmlFiles.Read<PaymentJournal>(PaymentPath, PaymentXml);
                    }

                    _paymentBlocked = _paymentJournal != null && _paymentJournal.Status != PaymentStage.Paid && _paymentJournal.Status != PaymentStage.Applied;
                    if (_paymentBlocked)
                    {
                        Log.LogWarning(string.Format("A transfer was interrupted. Check the inventory against the recovery file before trading again: {0}", PaymentPath));
                    }
                }
                catch (Exception ex) { _paymentBlocked = true; Log.LogError(string.Format("Could not read the payment recovery file: {0}", ex)); }
            }
            if (_cartAwaiting && Time.unscaledTime >= _cartDeadline &&
                (_paymentJournal == null || _paymentJournal.Token != _cartRequestToken))
            {
                SendCommit(Request.Abort, _cartRequestToken);
                StopCartCheckout();
                BuyFeedback("Cart request timed out. Review your cart.");
            }
            if (_cartAwaiting && _paymentBlocked)
            {
                StopCartCheckout();
                BuyFeedback("Cart recovery requires attention. Do not retry.");
            }
            if (_paymentBlocked || _paymentJournal == null || Time.unscaledTime < _nextPaymentRecovery)
            {
                return;
            }

            if (_paymentJournal.Status != PaymentStage.Paid && _paymentJournal.Status != PaymentStage.Applied)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("An item transfer was interrupted. The recovery file has been kept at {0}.", PaymentPath));
                return;
            }
            _nextPaymentRecovery = Time.unscaledTime + PaymentRecoverySeconds;
            SendCommit(_paymentJournal.Status == PaymentStage.Applied ? Request.TxAck : Request.TxRecover, _paymentJournal.Token);
        }

        // Saves the planned payment before changing the local inventory.
        private bool PreparePayment(long token, string[] items, int[] amounts, bool shopkeeper = false, bool merchantCart = false)
        {
            if (!_paymentLoaded)
            {
                UpdatePaymentRecovery();
            }

            if (!_paymentLoaded || _paymentBlocked)
            {
                SendCommit(Request.Abort, token);
                BuyFeedback("Transaction recovery requires attention.");
                return false;
            }
            if (_paymentJournal != null)
            {
                if (_paymentJournal.Token == token && _paymentJournal.Status == PaymentStage.Paid)
                {
                    SendCommit(Request.Commit, token);
                    return true;
                }
                else if (_paymentJournal.Token != token)
                {
                    SendCommit(Request.Abort, token);
                    BuyFeedback("Previous transaction is still being recovered.");
                }
                return false;
            }
            _paymentJournal = new PaymentJournal { Token = token, Status = PaymentStage.TakingPayment, Prefabs = items, Amounts = amounts, Shopkeeper = shopkeeper, MerchantCart = merchantCart };
            if (!SavePayment(PaymentPath, _paymentJournal, ref _paymentBlocked))
            {
                SendCommit(Request.Abort, token);
                return false;
            }
            bool inventoryChanged = false;
            PaymentResult payment = shopkeeper ? TakeShopkeeperPayment(items, amounts, out inventoryChanged) : TakePayment(items, amounts);
            if (payment == PaymentResult.Interrupted)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("An item transfer was interrupted. The recovery file has been kept at {0}.", PaymentPath));
                SendCommit(Request.Abort, token);
                BuyFeedback(PaymentInterrupted);
                return false;
            }
            if (payment == PaymentResult.Changed)
            {
                SendCommit(Request.Abort, token);
                DeletePayment(PaymentPath, ref _paymentJournal, ref _paymentBlocked);
                BuyFeedback(PaymentChanged);
                return false;
            }
            if ((shopkeeper ? inventoryChanged : amounts.Length > 0) && !SaveTradeProfile())
            {
                _paymentBlocked = true;
                Log.LogError("A merchant payment needs to be checked against its recovery file before trading again: " + PaymentPath);
                SendCommit(Request.Abort, token);
                return false;
            }
            _paymentJournal.Status = PaymentStage.Paid;
            if (!SavePayment(PaymentPath, _paymentJournal, ref _paymentBlocked))
            {

                return false;
            }

            _nextPaymentRecovery = Time.unscaledTime + PaymentRecoverySeconds;
            SendCommit(Request.Commit, token);
            return true;
        }

        // Records that a received transaction result is about to affect inventory.
        private bool BeginPaymentOutcome(long token)
        {
            if (_paymentJournal == null || _paymentJournal.Token != token || _paymentBlocked)
            {
                return false;
            }

            if (_paymentJournal.Status == PaymentStage.Applied)
            {
                SendCommit(Request.TxAck, token);
                return false;
            }
            if (_paymentJournal.Status != PaymentStage.Paid)
            {

                return false;
            }

            _paymentJournal.Status = PaymentStage.ApplyingOutcome;
            return SavePayment(PaymentPath, _paymentJournal, ref _paymentBlocked);
        }

        private void CompletePaymentOutcome(long token, bool succeeded, bool inventoryChanged = true)
        {
            if (_paymentJournal == null || _paymentJournal.Token != token)
            {
                return;
            }

            if (succeeded && inventoryChanged) succeeded = SaveTradeProfile();
            if (!succeeded)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("Could not deliver the items or refund. The recovery file has been kept at {0}.", PaymentPath));
                return;
            }
            _paymentJournal.Status = PaymentStage.Applied;
            if (SavePayment(PaymentPath, _paymentJournal, ref _paymentBlocked))
            {
                SendCommit(Request.TxAck, token);
            }
        }

        private bool RefundPayment(long token)
        {
            if (_paymentJournal == null || _paymentJournal.Token != token)
            {
                return true;
            }

            if (_paymentJournal.Shopkeeper && _paymentJournal.Status == PaymentStage.Paid &&
                !CanReceiveShopkeeper(_paymentJournal.Prefabs, _paymentJournal.Amounts)) return false;
            if (!BeginPaymentOutcome(token))
            {

                return !_paymentBlocked;
            }

            bool purchase = _paymentJournal.Shopkeeper || _paymentJournal.MerchantCart;
            bool refunded = purchase
                ? DeliverPurchaseItems(_paymentJournal.Prefabs, _paymentJournal.Amounts, _paymentJournal.Shopkeeper)
                : ReturnNetworkItems(_paymentJournal.Prefabs, _paymentJournal.Amounts);
            CompletePaymentOutcome(token, refunded, _paymentJournal.Prefabs.Length > 0);
            return refunded && (!purchase || !_paymentBlocked);
        }

        private static bool DeletePayment(string path, ref PaymentJournal journal, ref bool blocked)
        {
            try
            {
                File.Delete(path);
                journal = null;
                return true;
            }
            catch (Exception ex)
            {
                blocked = true;
                Log.LogError(string.Format("Could not remove the payment recovery file: {0}", ex));
                return false;
            }
        }

        private void FinishPaymentRecovery(long token)
        {
            if (_paymentJournal == null || _paymentJournal.Token != token || _paymentJournal.Status != PaymentStage.Applied)
            {
                return;
            }

            DeletePayment(PaymentPath, ref _paymentJournal, ref _paymentBlocked);
            if (_paymentJournal != null)
            {
                return;
            }

            _menuUpdatePending = true;
        }
    }
}

namespace ValeriusYAMM
{
    internal enum PaymentStage
    {
        Unknown, TakingPayment, Paid, ApplyingOutcome, Applied
    }

    public sealed class PaymentJournal
    {
        public long Token { get; set; }
        public bool Shopkeeper { get; set; }
        public bool MerchantCart { get; set; }
        public string Stage { get; set; }
        internal PaymentStage Status
        {
            get => Stage switch
            {
                nameof(PaymentStage.TakingPayment) => PaymentStage.TakingPayment,
                nameof(PaymentStage.Paid) => PaymentStage.Paid,
                nameof(PaymentStage.ApplyingOutcome) => PaymentStage.ApplyingOutcome,
                nameof(PaymentStage.Applied) => PaymentStage.Applied,
                _ => PaymentStage.Unknown
            };
            set => Stage = value switch
            {
                PaymentStage.TakingPayment or PaymentStage.Paid or PaymentStage.ApplyingOutcome or PaymentStage.Applied => value.ToString(),
                _ => throw new ArgumentOutOfRangeException(nameof(value))
            };
        }
        public string[] Prefabs
        {
            get; set;
        }
        public int[] Amounts
        {
            get; set;
        }
    }
}
