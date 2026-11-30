using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private BountySpec _commissionDepositContract;
        private int[] _commissionDepositAmounts = new int[0];
        private long _commissionDepositToken;


        private int CommissionDepositLimit(BountyItem item, AssignedContract assignment)
        {
            int remaining = Math.Max(0, item.Amount - (assignment?.Deposited(item.Prefab) ?? 0));
            return MenuTestMode ? remaining : Math.Min(remaining, MenuInventoryAmount(item.Prefab));
        }

        private void OpenCommissionContributionPicker()
        {
            if (_commissionDepositToken != 0 || SettlementBusy || MenuAssignment() == null)
                return;
            _commissionDepositContract = BountyOffer.Copy(MenuContract());
            if (_commissionDepositContract == null)
                return;
            _commissionDepositAmounts = new int[_commissionDepositContract.Items.Length];
            _navigation.Set(MenuDialog.DepositReview, false);
            _tradeMessage = _buyFeedback = null;
            _navigation.Set(MenuDialog.Contributions, true);
        }

        /// <summary>
        /// Validates and applies signed bounty contributions or submits them to the server.
        /// </summary>
        private void SubmitCommissionDeposit()
        {
            if (GalleryActive || _commissionDepositToken != 0 || SettlementBusy || State == null || Player.m_localPlayer == null)
                return;
            var contract = CurrentContract();
            var assignment = CurrentAssignment();
            string fingerprint = BountyOffer.Fingerprint(_commissionDepositContract);
            var amounts = (int[])_commissionDepositAmounts.Clone();
            if (!BountyOffer.Matches(contract, fingerprint) || !BountyValidation.CanAdjustDeposit(assignment, contract, amounts, TestModeActive))
            {
                _navigation.Set(MenuDialog.Contributions, false);
                _staleOfferRefundFailed = false;
                _navigation.Set(MenuDialog.StaleOffer, true);
                return;
            }
            if (Enumerable.Range(0, amounts.Length).Any(i => amounts[i] > CommissionDepositLimit(contract.Items[i], assignment)))
            {
                _tradeMessage = "Materials changed. Review your contribution.";
                return;
            }
            _navigation.Set(MenuDialog.DepositReview, false);
            _navigation.Set(MenuDialog.Contributions, false);
            if (RemoteClient)
            {
                if (!NetworkReady)
                    return;
                SendMerchantRequest(MailMode ? Request.MailDepositCommission : Request.DepositCommission, _merchant, fingerprint, 0, amounts);
                _commissionDepositToken = _requestSequence;
                return;
            }
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return;
            if (MailMode)
            {
                Rejection? failure = MailLocations.CheckAccess(State, _merchant, Player.m_localPlayer.transform.position, out _, out _);
                if (failure.HasValue)
                {
                    _tradeMessage = Rejections.Message(failure.Value);
                    _nativeDirty = true;
                    return;
                }
            }
            var tx = new PendingMerchantTransaction { Kind = Request.DepositCommission, Items = contract.Items.Select(x => x.Prefab).ToArray(), Amounts = amounts, Free = TestModeActive };
            TransactionPayment(tx, out var paymentNames, out var paymentAmounts);
            PaymentResult payment = TakePayment(paymentNames, paymentAmounts);
            _tradeMessage = PaymentMessage(payment);
            if (payment != PaymentResult.Paid)
                return;
            int[] refunds = null;
            if (!TryPersist(() => refunds = State.AdjustDeposit(assignment, contract, amounts, Player.m_localPlayer.GetPlayerName(), TestModeActive)))
            {
                _tradeMessage = ReturnPayment(paymentNames, paymentAmounts);
                return;
            }
            for (int i = 0; i < refunds.Length; i++)
                if (refunds[i] > 0 && !DeliverReward(Player.m_localPlayer, new RewardItemSpec { Prefab = contract.Items[i].Prefab, Amount = refunds[i] }))
                    Log.LogError(Diagnostics.Message(Diagnostic.BountyWithdrawalDeliveryFailed, contract.Items[i].Prefab));
            _tradeMessage = _buyFeedback = null;
            _nativeDirty = true;
        }

        private void BuildNativeCommissionDepositConfirmation(Transform root, BountySpec contract)
        {
            var changes = contract.Items.Select((item, i) =>
                new KeyValuePair<string, long>(item.Prefab, -((long)_commissionDepositAmounts[i])));
            NativeAccountingConfirmation(root, "Confirm Contributions", changes,
                () => _navigation.Set(MenuDialog.DepositReview, false), SubmitCommissionDeposit,
                _commissionDepositAmounts.Any(n => n != 0) && _commissionDepositToken == 0,
                includePostage: false);
        }
    }
}
