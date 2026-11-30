using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public sealed class TransactionReceipt
    {
        public long Player
        {
            get; set;
        }
        public long Token
        {
            get; set;
        }
        public string Kind
        {
            get; set;
        }
        public string Merchant
        {
            get; set;
        }
        public string Prefab
        {
            get; set;
        }
        public int Count
        {
            get; set;
        }
        public int Coins
        {
            get; set;
        }
        public string[] Items
        {
            get; set;
        }
        public int[] Amounts
        {
            get; set;
        }

        internal TransactionReceipt Copy()
        {
            var copy = (TransactionReceipt)MemberwiseClone();
            copy.Items = Items == null ? null : (string[])Items.Clone();
            copy.Amounts = Amounts == null ? null : (int[])Amounts.Clone();
            return copy;
        }
    }

    public sealed class StockReservation
    {
        public long Player
        {
            get; set;
        }
        public long Token
        {
            get; set;
        }
        public long Epoch
        {
            get; set;
        }
        public string Merchant
        {
            get; set;
        }
        public List<MailItem> Items { get; set; } = new List<MailItem>();

        internal StockReservation Copy()
        {
            var copy = (StockReservation)MemberwiseClone();
            copy.Items = Items?.Select(item => item?.Copy()).ToList();
            return copy;
        }
    }

    public partial class EconomyState
    {
        private List<TransactionReceipt> _receipts = new List<TransactionReceipt>();
        private List<StockReservation> _reservations = new List<StockReservation>();

        public TransactionReceipt[] TransactionReceipts
        {
            get => _receipts.Select(record => record?.Copy()).ToArray();
            set => _receipts = value?.Select(record => record?.Copy()).ToList() ?? new List<TransactionReceipt>();
        }

        public StockReservation[] StockReservations
        {
            get => _reservations.Select(record => record?.Copy()).ToArray();
            set => _reservations = value?.Select(record => record?.Copy()).ToList() ?? new List<StockReservation>();
        }

        internal TransactionReceipt Receipt(long player, long token) =>
            _receipts.Find(record => record != null && record.Player == player && record.Token == token)?.Copy();

        internal void AddReceipt(TransactionReceipt receipt) => _receipts.Add(receipt.Copy());

        internal void RemoveReceipt(long player, long token) =>
            _receipts.RemoveAll(record => record != null && record.Player == player && record.Token == token);

        internal StockReservation Reservation(long player, long token) =>
            _reservations.Find(record => record != null && record.Player == player && record.Token == token)?.Copy();

        internal void AddReservation(StockReservation reservation) => _reservations.Add(reservation.Copy());

        internal void RemoveReservation(long player, long token) =>
            _reservations.RemoveAll(record => record != null && record.Player == player && record.Token == token);

        internal void ClearReservations() => _reservations.Clear();

        // Receipt operations replace whole records, so a shallow list copy preserves the original order and contents.
        /// <summary>
        /// Captures receipt, reservation and spending state for rollback.
        /// </summary>
        internal Action ReceiptCheckpoint()
        {
            var receipts = new List<TransactionReceipt>(_receipts);
            var reservations = new List<StockReservation>(_reservations);
            return () =>
            {
                _receipts = receipts;
                _reservations = reservations;
            };
        }
    }

}
