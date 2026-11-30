using System;

namespace ValeriusEconomy
{
    internal enum MenuPage
    {
        Closed, Trading, Development, Leaderboard, Mailbox, PostalTrade
    }

    [Flags]
    internal enum MenuDialog
    {
        None = 0,
        Settlement = 1,
        Upgrade = 2,
        Contributions = 4,
        DepositReview = 8,
        Cart = 16,
        StaleOffer = 32
    }

    internal sealed class MenuNavigation
    {
        internal MenuPage Page
        {
            get; private set;
        }
        private MenuDialog _dialogs;
        internal bool IsOpen => Page != MenuPage.Closed;
        internal bool IsTrading => Page == MenuPage.Trading || Page == MenuPage.PostalTrade;
        internal bool Has(MenuDialog dialog) => (_dialogs & dialog) != MenuDialog.None;

        // A server warning can temporarily cover another dialog. Draw and dismiss in the same order.
        internal MenuDialog ActiveDialog
        {
            get
            {
                if (Has(MenuDialog.StaleOffer))
                    return MenuDialog.StaleOffer;
                if (Has(MenuDialog.Cart))
                    return MenuDialog.Cart;
                if (Has(MenuDialog.Contributions))
                    return MenuDialog.Contributions;
                if (Has(MenuDialog.Upgrade))
                    return MenuDialog.Upgrade;
                if (Has(MenuDialog.Settlement))
                    return MenuDialog.Settlement;
                return MenuDialog.None;
            }
        }

        internal void Open(MenuPage page)
        {
            Page = page;
            _dialogs = MenuDialog.None;
        }

        internal void Set(MenuDialog dialog, bool visible)
        {
            if (visible)
                _dialogs |= dialog;
            else
            {
                _dialogs &= ~dialog;
                if ((dialog & MenuDialog.Contributions) != MenuDialog.None)
                    _dialogs &= ~MenuDialog.DepositReview;
            }
        }
    }
}
