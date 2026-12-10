namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private long _resetRequestToken;

        private void RegisterEconomyAdminCommands()
        {
            new Terminal.ConsoleCommand("yamm_ui_gallery",
                "Export all economy gallery screens to JPG and Lienzo designs (authorized admin mode). Close F5 console to start.",
                (Terminal.ConsoleEvent)OpenGalleryExportCommand, isNetwork: true);
            new Terminal.ConsoleCommand("yamm_ui_inspect",
                "Toggle UI inspector. Hover, wheel hierarchy, click lock, F9 export, F8 exit.",
                (Terminal.ConsoleEvent)InspectUiCommand, isNetwork: false);
            new Terminal.ConsoleCommand("yamm_reset_merchants",
                "Reset all merchant upgrades and deposits (admin test mode). Usage: yamm_reset_merchants",
                (Terminal.ConsoleEvent)ResetMerchantsCommand, isNetwork: true);
        }

        private static void ReportAdminReset(string message)
        {
            Log.LogInfo(message);
            global::Console.instance?.AddString(message);
        }

        private void RefreshAfterMerchantReset()
        {
            if (GalleryActive)
            {
                CloseGallery();
            }

            CancelCart();
            _navigation.Set(MenuDialog.Settlement | MenuDialog.Upgrade | MenuDialog.Contributions, false);
            _contract = _confirmedContract = null;
            _confirmedAmounts = null;
            _confirmedUpgradeTarget = 0;
            _selectedUpgradeAmounts = System.Array.Empty<int>();
            _pickerItems = System.Array.Empty<MerchantUpgradeResource>();
            _tradeMessage = null;
            _shopAmounts.Clear();
            _nativeAvailabilityFingerprint = 0;
            _nativeDirty = true;
            _worldNotices.ClearTiers();
            InvalidateLeaderboardCache();
            if (_navigation.IsTrading)
            {
                _contract = CurrentContract();
            }
        }

        private void ResetMerchantsCommand(Terminal.ConsoleEventArgs args)
        {
            if (!RestrictionsRemoved)
            {
                args.Context.AddString("Merchant reset requires authorized RemoveRestrictions. Enable it and allow economy synchronization first.");
                return;
            }
            if (args.Length != 1)
            {
                args.Context.AddString("Resets ALL merchant tiers, upgrade deposits and construction without refunds. Upgrade leaderboard counts reset; bounty deposits, normal stock and trade history are retained. Run: yamm_reset_merchants");
                return;
            }
            if (State == null || ZNet.instance == null)
            {
                args.Context.AddString("World economy is not loaded.");
                return;
            }
            if (RemoteClient)
            {
                if (!NetworkReady || Player.m_localPlayer == null)
                {
                    args.Context.AddString("Economy connection is not ready.");
                    return;
                }
                // Only server admins can use this, even without an open merchant menu.
                _resetRequestToken = _requestSequence + 1;
                SendMerchantRequest(Request.ResetUpgrades, "", "", 0, null);
                args.Context.AddString("Merchant reset requested.");
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            if (_pending.Count > 0)
            {
                args.Context.AddString("Finish pending transactions before resetting.");
                return;
            }
            if (!TryPersist(State.ResetMerchantUpgrades))
            {
                args.Context.AddString("Reset could not be saved. No changes committed. Check server log.");
                return;
            }
            RefreshAfterMerchantReset();
            args.Context.AddString("All merchant upgrades reset to Tier I.");
            Log.LogInfo("All merchant upgrades reset to Tier I.");
        }
    }
}
