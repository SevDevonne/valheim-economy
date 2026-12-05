using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Entities;
using Jotunn.Configs;
using UnityEngine;

namespace ValeriusYAMM
{
    public class MerchantTerminal : MonoBehaviour, Hoverable, Interactable
    {
        public string MerchantId;
        public bool Upgrade;
        public string GetHoverName() => MerchantId + (Upgrade ? " Development" : " Trader");
        public float GetHoverOffset() => 0f;
        public string GetHoverText() => GetHoverName() + "\n[<color=yellow><b>E</b></color>] to interact";
        public bool Interact(Humanoid character, bool hold, bool alt)
        {
            if (hold || !(character is Player))
            {

                return false;
            }

            Plugin.OpenInfo(MerchantId, Upgrade, transform);
            return true;
        }
        public bool UseItem(Humanoid character, ItemDrop.ItemData item) => false;
    }
    public class LeaderboardTerminal : MonoBehaviour, Hoverable, Interactable
    {
        public string GetHoverName() => "Economy Leaderboard";
        public float GetHoverOffset() => 0f;
        public string GetHoverText() => "Economy Leaderboard\n[<color=yellow><b>E</b></color>] to view";
        public bool Interact(Humanoid character, bool hold, bool alt)
        {
            if (hold || !(character is Player))
            {

                return false;
            }

            Plugin.OpenLeaderboard(transform);
            return true;
        }
        public bool UseItem(Humanoid character, ItemDrop.ItemData item) => false;
    }
}
