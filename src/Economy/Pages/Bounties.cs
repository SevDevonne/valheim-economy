using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void BuildNativeTradeConfirmation(Transform root)
        {
            BountySpec contract = _confirmedContract;
            var changes = new List<KeyValuePair<string, long>>();
            if (contract?.Items != null)
            {

                for (int i = 0; i < contract.Items.Length; i++)
                {
                    BountyItem item = contract.Items[i];
                    if (item == null)
                    {
                        continue;
                    }
                    // Use existing deposits first; confirmed amounts cover unpaid items only.
                    changes.Add(new KeyValuePair<string, long>(item.Prefab, -((long)item.Amount)));
                }
            }

            foreach (RewardItemSpec reward in BountyOffer.AllRewards(contract))
            {

                if (reward != null)
                {
                    changes.Add(new KeyValuePair<string, long>(reward.Prefab, reward.Amount));
                }
            }

            NativeAccountingConfirmation(root, contract != null && contract.Grand ? "Grand Bounty" : "Bounty", changes,
                CancelTradeConfirmation, ExecuteTrade, contract != null && CheckTrade().Ready, includePostage: true);
        }

        private void BuildNativeStaleOffer(Transform root)
        {
            Transform modal = AddModal(root, "Bounty Updated", new Rect(205, 0, 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding));
            AddText(modal, new Rect(26, 57, 398, 78),
                _staleOfferRefundFailed
                    ? "Your trade has been cancelled. Some materials could not be returned. Contact the server admin."
                    : "Your trade has been cancelled and inventory contents returned",
                17, false, Color.white, TextAnchor.MiddleCenter);
            Button view = NativeDialogSingleAction(modal, 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding, () =>
            {
                _navigation.Set(MenuDialog.StaleOffer, false);
                _contract = MenuContract();
                _tradeMessage = null;
            });
            if (view != null)
            {
                foreach (Text label in view.GetComponentsInChildren<Text>(true))
                {
                    label.text = "Okay";
                }

                foreach (TMPro.TMP_Text label in view.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    label.fontStyle &= ~(TMPro.FontStyles.UpperCase | TMPro.FontStyles.SmallCaps);
                    label.text = "Okay";
                }
            }
        }
    }


}