using System.Linq;
using System.Collections.Generic;
using System;

namespace ValeriusYAMM
{
    internal sealed class MerchantUpgradeResource
    {
        internal readonly string Prefab;
        internal readonly string Name;
        internal readonly int Amount;
        internal MerchantUpgradeResource(string prefab, string name, int amount)
        {
            Prefab = prefab;
            Name = name;
            Amount = amount;
        }
    }

    internal static partial class MerchantUpgradeCatalog
    {
        private static readonly MerchantUpgradeResource[][] Stages = DevelopmentTuning.UpgradeStages
            .OrderBy(x => x.FromTier)
            .Select(x => x.Materials.Select(m => new MerchantUpgradeResource(
                m.Prefab, m.Name, m.Amount)).ToArray()).ToArray();

        internal static MerchantUpgradeResource[] ForLevel(int currentTier) =>
            currentTier == Progression.MaximumTier
                ? Array.Empty<MerchantUpgradeResource>() : Stages[currentTier - 1];

        private static readonly Dictionary<string, MerchantUpgradeResource>[] Requirements = Stages
            .Select(stage => stage.ToDictionary(resource => resource.Prefab, StringComparer.Ordinal)).ToArray();

        internal static int RequiredAmount(int tier, string prefab) =>
            tier < Progression.MaximumTier && Requirements[tier - 1].TryGetValue(prefab, out var resource)
                ? resource.Amount : 0;

        internal static int RemainingAmount(EconomyState state, MerchantState merchant, string prefab)
        {
            int required = RequiredAmount(merchant.Level, prefab);
            return required == 0 ? 0 : Math.Max(0, required - state.Contributed(merchant, prefab));
        }

        internal static bool HasRequiredMaterials(EconomyState state, MerchantState merchant) =>
            merchant.Level < Progression.MaximumTier && ForLevel(merchant.Level).All(resource => state.Contributed(merchant, resource.Prefab) >= resource.Amount);

        internal static MerchantUpgradeResource[] AdjustmentItems(EconomyState state, MerchantState merchant, long player, int tier, bool test)
        {
            var required = ForLevel(tier);
            var extra = merchant.Contributions.Select(x => x.Prefab).Distinct(StringComparer.Ordinal)
                .Where(prefab => RequiredAmount(tier, prefab) == 0 &&
                    state.AvailableContribution(merchant, player, prefab, test) > 0)
                .OrderBy(prefab => prefab, StringComparer.Ordinal)
                .Select(prefab => new MerchantUpgradeResource(prefab, prefab, 0));
            return required.Concat(extra).ToArray();
        }
    }

    internal static class UpgradeContributions
    {
        internal static bool Validate(EconomyState state, MerchantState merchant, long player, int tier,
            string[] names, int[] amounts, bool test)
        {
            if (merchant == null || merchant.Level != tier || tier < 1 || tier >= Progression.MaximumTier ||
                merchant.ConstructionEndsUtcTicks != 0L || names == null || amounts == null ||
                names.Length != amounts.Length || names.Length == 0 || names.Length > TransferLimits.MaximumItemTypes ||
                !amounts.Any(n => n != 0))
            {
                return false;
            }

            var expected = MerchantUpgradeCatalog.AdjustmentItems(state, merchant, player, tier, test);
            if (!names.SequenceEqual(expected.Select(x => x.Prefab)))
            {

                return false;
            }

            for (int i = 0; i < names.Length; i++)
            {
                int n = amounts[i];
                if (n < -TransferLimits.MaximumItemAmount || n > TransferLimits.MaximumItemAmount)
                {
                    return false;
                }

                if ((n > 0 && n > Math.Max(0, expected[i].Amount - state.Contributed(merchant, names[i]))) ||
                    (n < 0 && -n > state.AvailableContribution(merchant, player, names[i], test)))
                {

                    return false;
                }
            }
            return true;
        }

        // Runs on the main thread after validation, with no duplicate prefabs.
        internal static int[] Apply(EconomyState state, MerchantState merchant, long player,
            string[] names, int[] amounts, bool test)
        {
            var refunds = new int[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int n = amounts[i];
                if (n < 0)
                {
                    WithdrawalResult result = state.Withdraw(merchant, player, names[i], -n, test);
                    if (!result.Success)
                    {

                        throw new System.InvalidOperationException(string.Format("Validated withdrawal failed: {0}", names[i]));
                    }

                    refunds[i] = result.RefundQuantity;
                }
                else if (n > 0)
                {
                    state.AddContribution(merchant, names[i], n);
                    state.RecordOwnedContribution(merchant.Id, player, merchant.Level, names[i], n, test);
                }
            }
            return refunds;
        }
    }
    public partial class Plugin
    {
        private long _resetRequestToken;

        private void RegisterEconomyAdminCommands()
        {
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

            CancelCart();
            _navigation.Set(MenuDialog.Settlement | MenuDialog.Upgrade | MenuDialog.Contributions, false);
            _contract = _confirmedContract = null;
            _confirmedAmounts = null;
            _confirmedUpgradeTarget = 0;
            _selectedUpgradeAmounts = System.Array.Empty<int>();
            _pickerItems = System.Array.Empty<MerchantUpgradeResource>();
            _tradeMessage = null;
            _shopAmounts.Clear();
            _menuUpdatePending = true;
            _worldNotices.ClearTiers();
            InvalidateLeaderboardCache();
            if (_navigation.IsCommerce)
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

        private void RequestUpgrade(long sender, long token, ZNetPeer peer, string merchant, long player, int count, bool isAdmin)
        {
            MerchantState state = State.FindMerchant(merchant);
            if (count != state.Level + 1 || state.ConstructionEndsUtcTicks > 0)
            {
                Reject(sender, token, "Merchant development changed. Review the current upgrade.");
                return;
            }
            if (state.Level >= Progression.MaximumTier)
            {
                Reject(sender, token, "Merchant is already at maximum tier.");
                return;
            }
            if (state.Level + 1 > HighestUnlockedTier(isAdmin))
            {
                Reject(sender, token, "Upgrade locked: requires " + Progression.GateLabel(state.Level + 1));
                return;
            }
            if (!MerchantUpgradeCatalog.HasRequiredMaterials(State, state))
            {
                Reject(sender, token, "Upgrade locked: material contributions are incomplete.");
                return;
            }
            if (!TryPersist(() => State.StartUpgrade(state, count, player, peer.m_playerName,
                isAdmin, BuildMinutes.Value, DateTime.UtcNow.Ticks)))
            {
                Reject(sender, token, SaveRejected);
                return;
            }
            Respond(sender, Reply.Upgraded, token, p => p.Write(merchant));
        }

        private bool TryPrepareContribution(PendingMerchantTransaction tx, string prefab, int count, int[] amounts)
        {
            var m = State.FindMerchant(tx.Merchant);
            string[] names = prefab.Split('|');
            if (!UpgradeContributions.Validate(State, m, tx.Player, count, names, amounts, tx.Free))
            {
                Reject(tx.Peer, tx.Token, "Invalid or stale contribution selection.");
                return false;
            }
            tx.Tier = count;
            tx.Items = names;
            tx.Amounts = amounts;
            return true;
        }

        private void SubmitMaterialAdjustments()
        {

            if (State == null || Player.m_localPlayer == null || ZNet.instance == null)
            {
                return;
            }

            var player = Player.m_localPlayer;
            var merchant = State.FindMerchant(_merchant);
            string[] names = _pickerItems.Select(x => x.Prefab).ToArray();
            int[] amounts = (int[])_selectedUpgradeAmounts.Clone();
            if (!CanFitContributionChanges(names, amounts))
            { _tradeMessage = InventorySpaceMessage; return; }
            if (!UpgradeContributions.Validate(State, merchant, player.GetPlayerID(), _pickerTier, names, amounts, RestrictionsRemoved))
            {
                _tradeMessage = "Contribution records changed. Reopen the materials menu.";
                return;
            }
            if (RemoteClient)
            {
                SendMerchantRequest(Request.AdjustUpgrade, _merchant, string.Join("|", names), _pickerTier, amounts);
                _tradeMessage = "Submitting materials...";
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            string[] paymentNames = names.Where((name, i) => amounts[i] > 0).ToArray();
            int[] paymentAmounts = amounts.Where(n => n > 0).ToArray();
            if (!RestrictionsRemoved)
            {
                PaymentResult payment = TakePayment(paymentNames, paymentAmounts);
                _tradeMessage = PaymentMessage(payment);
                if (payment != PaymentResult.Paid)
                {
                    return;
                }
            }
            int[] refunds = null;
            if (!TryPersist(() => refunds = UpgradeContributions.Apply(State, merchant, player.GetPlayerID(), names, amounts, RestrictionsRemoved)))
            {
                _tradeMessage = RestrictionsRemoved ? SaveRejected : ReturnPayment(paymentNames, paymentAmounts);
                return;
            }
            DeliverTransactionRewards(player, names.Select((name, i) => new RewardItemSpec { Prefab = name, Amount = refunds[i] }),
                "Could not return merchant contribution {0}.");
            _tradeMessage = null;
        }

        private void BeginUpgrade()
        {

            _navigation.Set(MenuDialog.Upgrade, false);
            if (State == null || ZNet.instance == null)
            {
                return;
            }

            MerchantState merchant = State.FindMerchant(_merchant);
            if (!UpgradeConfirmationCurrent(merchant))
            {
                _tradeMessage = "Merchant development changed. Review the current upgrade.";
                _menuUpdatePending = true;
                return;
            }
            if (RemoteClient)
            {
                SendMerchantRequest(Request.Upgrade, _merchant, "", _confirmedUpgradeTarget, null);
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            if (merchant.Level + 1 > HighestUnlockedTier(RestrictionsRemoved))
            {
                _tradeMessage = "Upgrade locked: requires " + Progression.GateLabel(merchant.Level + 1);
                _menuUpdatePending = true;
                return;
            }
            if (!MerchantUpgradeCatalog.HasRequiredMaterials(State, merchant))
            {
                _tradeMessage = "Upgrade locked: material contributions are incomplete.";
                _menuUpdatePending = true;
                return;
            }

            Player player = Player.m_localPlayer;
            bool saved = TryPersist(() => State.StartUpgrade(merchant, _confirmedUpgradeTarget,
                player == null ? 0L : player.GetPlayerID(), player == null ? null : player.GetPlayerName(),
                RestrictionsRemoved, BuildMinutes.Value, DateTime.UtcNow.Ticks));
            _tradeMessage = saved ? null : SaveRejected;
            _menuUpdatePending = true;
        }
    }

    internal static class Progression
    {
        internal const int MaximumTier = 7;

        private static readonly DevelopmentTuning.GateDefinition[] Gates = DevelopmentTuning.Gates
            .OrderBy(gate => gate.Tier).ToArray();

        internal static int HighestUnlockedTier(bool requiresKey)
        {
            if (!requiresKey)
            {
                return MaximumTier;
            }

            if (ZoneSystem.instance == null)
            {
                return 1;
            }

            for (int i = Gates.Length - 1; i >= 0; i--)
            {

                if (ZoneSystem.instance.GetGlobalKey(Gates[i].Key))
                {

                    return Gates[i].Tier;
                }
            }

            return 1;
        }

        private static DevelopmentTuning.GateDefinition ForTier(int tier)
        {
            foreach (DevelopmentTuning.GateDefinition gate in Gates)
            {

                if (gate.Tier == tier)
                {

                    return gate;
                }
            }

            return null;
        }

        internal static string GateLabel(int tier)
        {
            DevelopmentTuning.GateDefinition gate = ForTier(tier);
            return gate == null ? "world progression" : "defeating " + gate.Boss;
        }

        internal static string GateTrophy(int tier)
        {
            string trophy = ForTier(tier)?.Trophy;
            return string.IsNullOrEmpty(trophy) ? null : trophy;
        }


    }
}
