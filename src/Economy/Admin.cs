namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private long _resetRequestToken;

        private void RegisterEconomyAdminCommands()
        {
            StallHeight.Register();
            new Terminal.ConsoleCommand("yamm_ui_gallery",
                "Preview economy menus (authorized admin mode). Page Down next, Page Up previous, Esc exits.",
                (Terminal.ConsoleEvent)OpenGalleryCommand, isNetwork: true);
            new Terminal.ConsoleCommand("yamm_ui_gallery_export",
                "Export all economy gallery screens to PNG files (authorized admin mode). Close F5 console to start.",
                (Terminal.ConsoleEvent)OpenGalleryExportCommand, isNetwork: true);
            new Terminal.ConsoleCommand("yamm_refresh_ui",
                "Rebuild the economy UI and request current server state without changing inventory or progression.",
                (Terminal.ConsoleEvent)RefreshUiCommand, isNetwork: true);
            new Terminal.ConsoleCommand("yamm_recovery",
                "Inspect or retry local transaction recovery. Usage: yamm_recovery [retry]",
                (Terminal.ConsoleEvent)RecoveryCommand, isNetwork: true);
            new Terminal.ConsoleCommand("yamm_reset_merchants",
                "Reset all merchant upgrades and deposits (admin test mode). Usage: yamm_reset_merchants",
                (Terminal.ConsoleEvent)ResetMerchantsCommand, isNetwork: true);
        }

        private void RefreshUiCommand(Terminal.ConsoleEventArgs args)
        {
            if (!NativeMenuAvailable)
            {
                args.Context.AddString("Economy UI unavailable.");
                return;
            }
            ResetNativeMenu();
            _nativeAvailabilityFingerprint = 0;
            _nextNetworkSync = 0f;
            InvalidateLeaderboardCache();
            args.Context.AddString("Economy UI refreshed.");
        }

        private void RecoveryCommand(Terminal.ConsoleEventArgs args)
        {
            if (Player.m_localPlayer == null || State == null || _mailWorld == 0 || _mailPlayer == 0)
            {
                args.Context.AddString("Load a world and wait for economy synchronization first.");
                return;
            }
            if (args.Length > 2 || (args.Length == 2 && args[1] != "retry"))
            {
                args.Context.AddString("Usage: yamm_recovery [retry]");
                return;
            }
            args.Context.AddString("Payment: " + (_paymentJournal == null ? "no journal" : _paymentJournal.Stage + " token=" + _paymentJournal.Token) + (_paymentBlocked ? " (blocked)" : ""));
            args.Context.AddString("Mail: " + (_mailRecovery == null ? "no journal" : _mailRecovery.Id + (_mailRecovery.Applied ? " applied" : " incomplete")) + (_mailRecoveryBlocked ? " (blocked)" : ""));
            if (_paymentBlocked || _mailRecoveryBlocked)
            {
                args.Context.AddString("Ambiguous inventory mutation. Reconcile the retained journal manually; no replay or deletion performed.");
                if (_paymentBlocked)
                {
                    args.Context.AddString(PaymentPath);
                }

                if (_mailRecoveryBlocked)
                {
                    args.Context.AddString(MailRecoveryPath);
                }
            }
            if (args.Length != 2)
            {
                return;
            }

            if (!_paymentBlocked)
            {
                _nextPaymentRecovery = 0f;
                UpdatePaymentRecovery();
            }
            if (!_mailRecoveryBlocked)
            {
                _nextMailRecovery = 0f;
                UpdateMailRecovery();
            }
            args.Context.AddString("Safe recovery stages retried.");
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
            if (!AdminTestMode.Value || !TestModeActive)
            {
                args.Context.AddString("Merchant reset requires authorized AdminMode. Enable it and allow economy synchronization first.");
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
