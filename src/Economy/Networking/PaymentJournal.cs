using System;

namespace ValeriusEconomy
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
