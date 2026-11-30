namespace ValeriusEconomy
{
    internal static class TransferLimits
    {
        internal const int MaximumRequestBytes = 1024 * 1024;
        internal const int MaximumItemAmount = 1000000;
        internal const int MaximumItemTypes = 24;
        internal const int MaximumCartQuantity = 10000;
    }

    internal static class ShopLimits
    {
        internal const int MaximumUnitPrice = 1000000;
        internal const int MaximumBaseStock = 10000;

        internal static bool Valid(int price, int stock) =>
            price > 0 && price <= MaximumUnitPrice && stock >= 0 && stock <= MaximumBaseStock;
    }
}
