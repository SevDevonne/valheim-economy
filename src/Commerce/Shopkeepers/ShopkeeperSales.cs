using System;
using System.IO;

namespace ValeriusYAMM
{
    // Server-only history. Records are created at commit and never changed afterwards.
    public sealed class ShopkeeperSale
    {
        public long UtcTicks { get; set; }
        public ShopkeeperSaleLine[] Lines { get; set; }
    }

    public sealed class ShopkeeperSaleLine
    {
        public string Prefab { get; set; }
        public int Quantity { get; set; }
        public int UnitPrice { get; set; }
        internal long Total => (long)Quantity * UnitPrice;
    }

    public partial class Plugin
    {
        private static void WriteShopkeeperSales(ZPackage packet, ShopkeeperSale[] sales)
        {
            packet.Write(sales.Length);
            foreach (var sale in sales)
            {
                packet.Write(sale.UtcTicks);
                packet.Write(sale.Lines.Length);
                foreach (var line in sale.Lines)
                {
                    packet.Write(line.Prefab);
                    packet.Write(line.Quantity);
                    packet.Write(line.UnitPrice);
                }
            }
        }

        private static ShopkeeperSale[] ReadShopkeeperSales(ZPackage packet)
        {
            int count = packet.ReadInt();
            // Each transaction contains at least a timestamp, a count, and one item.
            if (count < 0 || count > (packet.Size() - packet.GetPos()) / 21)
                throw new InvalidDataException("Invalid shopkeeper sales history.");
            var sales = new ShopkeeperSale[count];
            for (int i = 0; i < count; i++)
            {
                long ticks = packet.ReadLong();
                int lines = packet.ReadInt();
                if (ticks < 0 || ticks > DateTime.MaxValue.Ticks || lines < 1 || lines > TransferLimits.MaximumItemTypes)
                    throw new InvalidDataException("Invalid shopkeeper sale.");
                var entries = new ShopkeeperSaleLine[lines];
                for (int j = 0; j < lines; j++)
                {
                    string prefab = packet.ReadString();
                    int quantity = packet.ReadInt(), price = packet.ReadInt();
                    if (string.IsNullOrEmpty(prefab) || prefab.Length > 128 || quantity <= 0 || price <= 0 ||
                        !ShopkeeperState.Bounded(quantity) || !ShopkeeperState.Bounded(price))
                        throw new InvalidDataException("Invalid shopkeeper sale item.");
                    entries[j] = new ShopkeeperSaleLine { Prefab = prefab, Quantity = quantity, UnitPrice = price };
                }
                sales[i] = new ShopkeeperSale { UtcTicks = ticks, Lines = entries };
            }
            return sales;
        }

        // The request has already passed the creator/range (or mailbox) check.
        private void SendShopkeeperHistory(long peer, long token, string id, ShopkeeperLedgerRecord record)
        {
            var sales = record.Sales ?? Array.Empty<ShopkeeperSale>();
            if (peer == 0)
            {
                AcceptShopkeeperHistory(token, id, sales);
                return;
            }

            // Use the existing bulk transfer RPC rather than the ordinary routed request.
            var p = Packet.Create(Reply.ShopkeeperHistory, token);
            p.Write(id);
            WriteShopkeeperSales(p, sales);
            _snapshotRpc.SendPackage(peer, p);
        }

        private void ReceiveShopkeeperHistory(long token, ZPackage packet)
        {
            if (token == 0 || token != _shopkeeperToken) return;
            string id = packet.ReadString();
            var sales = ReadShopkeeperSales(packet);
            AcceptShopkeeperHistory(token, id, sales);
        }

        private void AcceptShopkeeperHistory(long token, string id, ShopkeeperSale[] sales)
        {
            if (token == 0 || token != _shopkeeperToken) return;
            FinishShopkeeperRequest("");
            if (!CanShowShopkeeperSales(id)) return;
            OpenShopkeeperSalesDialog(sales, history: true);
        }

    }
}
