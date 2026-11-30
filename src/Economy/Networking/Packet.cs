namespace ValeriusEconomy
{
    internal static class Packet
    {
        internal static void WriteAmounts(ZPackage pkg, string[] names, int[] amounts)
        {
            pkg.Write(names == null ? 0 : names.Length);
            if (names == null)
                return;
            for (int i = 0; i < names.Length; i++)
            {
                pkg.Write(names[i]);
                pkg.Write(amounts[i]);
            }
        }
        internal static void ReadAmounts(ZPackage pkg, out string[] names, out int[] amounts, int maxItems = TransferLimits.MaximumItemTypes, int maxAmount = TransferLimits.MaximumItemAmount)
        {
            int length = pkg.ReadInt();
            if (length < 0 || length > maxItems)
                throw Errors.Data(Failure.InvalidItemCount);
            names = new string[length];
            amounts = new int[length];
            for (int i = 0; i < length; i++)
            {
                names[i] = pkg.ReadString();
                amounts[i] = pkg.ReadInt();
                if (names[i].Length > 100 || amounts[i] < 0 || amounts[i] > maxAmount)
                    throw Errors.Data(Failure.InvalidItemAmount);
            }
        }
        internal static ZPackage Create(Request request, long token) => Create(Protocol.Name(request), token);
        internal static ZPackage Create(Reply reply, long token) => Create(Protocol.Name(reply), token);

        private static ZPackage Create(string name, long token)
        {
            var packet = new ZPackage();
            packet.Write(name);
            packet.Write(token);
            return packet;
        }
    }
}
