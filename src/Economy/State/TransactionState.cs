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
            copy.Items = Items?.Where(item => item != null).Select(item => item.Copy()).ToList() ?? new List<MailItem>();
            return copy;
        }
    }

    public partial class EconomyState
    {
        private RecordIndex<(long Player, long Token), TransactionReceipt> _receipts =
            new RecordIndex<(long Player, long Token), TransactionReceipt>(entry => (entry.Player, entry.Token));
        private RecordIndex<(long Player, long Token), StockReservation> _reservations =
            new RecordIndex<(long Player, long Token), StockReservation>(entry => (entry.Player, entry.Token));

        public TransactionReceipt[] TransactionReceipts
        {
            get => _receipts.Export(entry => entry.Copy());
            set => _receipts = RecordIndex<(long Player, long Token), TransactionReceipt>.Import(value,
                entry => (entry.Player, entry.Token), entry => entry.Copy());
        }

        public StockReservation[] StockReservations
        {
            get => _reservations.Export(entry => entry.Copy());
            set => _reservations = RecordIndex<(long Player, long Token), StockReservation>.Import(value,
                entry => (entry.Player, entry.Token), entry => entry.Copy());
        }

        internal TransactionReceipt Receipt(long player, long token) =>
            _receipts.Find((player, token));

        internal void AddReceipt(TransactionReceipt receipt) => _receipts.Add(receipt.Copy());

        internal void RemoveReceipt(long player, long token) =>
            _receipts.Remove((player, token));

        internal StockReservation Reservation(long player, long token) =>
            _reservations.Find((player, token));

        internal void AddReservation(StockReservation reservation) => _reservations.Add(reservation.Copy());

        internal void RemoveReservation(long player, long token) =>
            _reservations.Remove((player, token));

        internal void ClearReservations() => _reservations.Clear();

        // A shallow copy is safe because receipt records are replaced, not edited.
        internal Action ReceiptCheckpoint()
        {
            var receipts = _receipts.Copy(entry => entry);
            var reservations = _reservations.Copy(entry => entry);
            return () =>
            {
                _receipts = receipts;
                _reservations = reservations;
            };
        }
    }

}
