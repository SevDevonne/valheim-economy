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
        private bool _paymentLoaded, _paymentBlocked, _resumeCartAfterRecovery;
        private float _nextPaymentRecovery;
        private string PaymentPath => Path.Combine(WorldStorage.Root, "payment_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private void ResetPaymentRecovery()
        {
            ResetHostPurchase();
            _paymentJournal = null;
            _paymentLoaded = _paymentBlocked = _resumeCartAfterRecovery = false;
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
                Log.LogError(string.Format("Payment journal could not be saved: {0}", ex));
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
                        Log.LogWarning(string.Format("Interrupted inventory mutation requires reconciliation: {0}", PaymentPath));
                    }
                }
                catch (Exception ex) { _paymentBlocked = true; Log.LogError(string.Format("Payment journal unreadable: {0}", ex)); }
            }
            if (_paymentBlocked || _paymentJournal == null || Time.unscaledTime < _nextPaymentRecovery)
            {
                return;
            }

            if (_paymentJournal.Status != PaymentStage.Paid && _paymentJournal.Status != PaymentStage.Applied)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("Inventory mutation did not complete. Retained journal {0}", PaymentPath));
                return;
            }
            _nextPaymentRecovery = Time.unscaledTime + PaymentRecoverySeconds;
            SendCommit(_paymentJournal.Status == PaymentStage.Applied ? Request.TxAck : Request.TxRecover, _paymentJournal.Token);
        }

        // Saves the planned payment before changing the local inventory.
        private bool PreparePayment(long token, string[] items, int[] amounts)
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
            _paymentJournal = new PaymentJournal { Token = token, Status = PaymentStage.TakingPayment, Prefabs = items, Amounts = amounts };
            if (!SavePayment(PaymentPath, _paymentJournal, ref _paymentBlocked))
            {
                SendCommit(Request.Abort, token);
                return false;
            }
            PaymentResult payment = TakePayment(items, amounts);
            if (payment == PaymentResult.Interrupted)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("Inventory mutation did not complete. Retained journal {0}", PaymentPath));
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

        private void CompletePaymentOutcome(long token, bool succeeded)
        {
            if (_paymentJournal == null || _paymentJournal.Token != token)
            {
                return;
            }

            if (!succeeded)
            {
                _paymentBlocked = true;
                Log.LogError(string.Format("Transaction payout/refund failed; retained journal {0}", PaymentPath));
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

            if (!BeginPaymentOutcome(token))
            {

                return !_paymentBlocked;
            }

            bool refunded = ReturnNetworkItems(_paymentJournal.Prefabs, _paymentJournal.Amounts);
            CompletePaymentOutcome(token, refunded);
            return refunded;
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
                Log.LogError(string.Format("Payment journal cleanup failed: {0}", ex));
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

            bool resume = _resumeCartAfterRecovery;
            _resumeCartAfterRecovery = false;
            if (resume && _cartActive)
            {
                AdvanceCartCheckout();
            }

            _nativeDirty = true;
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
        private const string TakingPaymentName = "TakingPayment";
        private const string PaidName = "Paid";
        private const string ApplyingOutcomeName = "ApplyingOutcome";
        private const string AppliedName = "Applied";

        public long Token
        {
            get; set;
        }
        public string Stage
        {
            get; set;
        }
        internal PaymentStage Status
        {
            get
            {
                switch (Stage)
                {
                    case TakingPaymentName:
                        return PaymentStage.TakingPayment;
                    case PaidName:
                        return PaymentStage.Paid;
                    case ApplyingOutcomeName:
                        return PaymentStage.ApplyingOutcome;
                    case AppliedName:
                        return PaymentStage.Applied;
                    default:
                        return PaymentStage.Unknown;
                }
            }
            set
            {
                switch (value)
                {
                    case PaymentStage.TakingPayment:
                        Stage = TakingPaymentName;
                        break;
                    case PaymentStage.Paid:
                        Stage = PaidName;
                        break;
                    case PaymentStage.ApplyingOutcome:
                        Stage = ApplyingOutcomeName;
                        break;
                    case PaymentStage.Applied:
                        Stage = AppliedName;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(value));
                }
            }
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
