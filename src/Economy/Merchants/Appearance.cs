using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public sealed partial class MerchantVisualController
    {
        private static readonly Dictionary<string, Tuning.AppearanceDefinition> Appearances = Tuning.Appearance.Merchants
            .ToDictionary(row => MerchantIdentity.Name(row.Id), StringComparer.Ordinal);
        private static readonly Vector3[] HairColors = Tuning.Appearance.HairColors
            .Select(row => new Vector3(row.Red, row.Green, row.Blue)).ToArray();

        private static void SetAppearance(ZDO zdo, VisEquipment gear, Tuning.AppearanceDefinition appearance)
        {
            if (zdo == null)
                return;
            // Initialise missing hair colour once, without replacing saved NPC identities.
            if (zdo.GetInt(HairColorKey) != 1)
            {
                Vector3 color = HairColors[UnityEngine.Random.Range(0, HairColors.Length)];
                gear.SetHairColor(color);
                zdo.Set(HairColorKey, 1);
            }
            if (zdo.GetInt(AppearanceKey) == 1)
            {
                // Enforce female-only merchants even for existing NPCs.
                if (appearance.FemaleOnly)
                {
                    if (gear.m_models.Length > 1)
                        gear.SetModel(1);
                    SetItem("", gear.SetBeardItem);
                }
                // Outfit version changes are applied once by the ZDO owner.
                if (zdo.GetInt(ProfessionOutfitKey) != Tuning.Appearance.Revision)
                {
                    ApplyProfessionOutfit(gear, appearance);
                    zdo.Set(ProfessionOutfitKey, Tuning.Appearance.Revision);
                }
                return;
            }
            int model = Mathf.Clamp(appearance.Model, 0, gear.m_models.Length - 1);
            string hair = appearance.Hair;
            string beard = appearance.Beard;
            if (appearance.Randomize)
            {
                model = appearance.FemaleOnly ? Math.Min(1, gear.m_models.Length - 1) :
                    UnityEngine.Random.Range(0, gear.m_models.Length);
                hair = RandomCosmetic("Hair", 40);
                beard = model == 1 ? "" : RandomCosmetic("Beard", 30);
            }
            // Enforce the configured body restriction.
            if (appearance.FemaleOnly)
            {
                model = Math.Min(1, gear.m_models.Length - 1);
                beard = "";
            }

            gear.SetModel(model);
            ApplyProfessionOutfit(gear, appearance);
            SetItem(hair, gear.SetHairItem);
            SetItem(beard, gear.SetBeardItem);
            zdo.Set(ProfessionOutfitKey, Tuning.Appearance.Revision);
            zdo.Set(AppearanceKey, 1);
        }

        private static void ApplyProfessionOutfit(VisEquipment gear, Tuning.AppearanceDefinition appearance)
        {
            SetItem(appearance.Chest, gear.SetChestItem);
            SetItem(appearance.Legs, gear.SetLegItem);
            SetItem(appearance.Helmet, gear.SetHelmetItem);
            SetItem(appearance.Cape, hash => gear.SetShoulderItem(hash, 0, 1));
            SetItem(appearance.RightHand, hash => gear.SetRightItem(hash, 1));
            SetItem(appearance.LeftHand, hash => gear.SetLeftItem(hash, 0, 1));
        }

        // Without Humanoid/ZSyncAnimation, copy the held item’s animation state to the clone’s statef/statei parameters.
        private static void ConfigureHeldItemIdle(Animator animator, Tuning.AppearanceDefinition appearance)
        {
            if (animator == null || ObjectDB.instance == null)
                return;
            if (!appearance.Idle)
                return;
            string itemName = appearance.RightHand;
            if (string.IsNullOrEmpty(itemName))
                return;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(itemName.Trim());
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            if (drop == null || drop.m_itemData == null || drop.m_itemData.m_shared == null)
            {
                Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.MerchantIdleItemUnavailable, itemName));
                return;
            }
            int state = (int)drop.m_itemData.m_shared.m_animationState;
            bool hasFloat = false, hasInteger = false;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.name == "statef" && parameter.type == AnimatorControllerParameterType.Float)
                    hasFloat = true;
                if (parameter.name == "statei" && parameter.type == AnimatorControllerParameterType.Int)
                    hasInteger = true;
            }
            if (hasFloat)
                animator.SetFloat("statef", state);
            if (hasInteger)
                animator.SetInteger("statei", state);
            if (!hasFloat && !hasInteger)
                Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.MerchantIdleParametersMissing, MerchantIdentity.Name(appearance.Id)));
        }

        private static string RandomCosmetic(string prefix, int max)
        {
            if (ObjectDB.instance == null)
                return "";
            var available = new List<string>();
            for (int i = 1; i <= max; i++)
            {
                string name = prefix + i;
                if (ObjectDB.instance.GetItemPrefab(name) != null)
                    available.Add(name);
            }
            return available.Count == 0 ? "" : available[UnityEngine.Random.Range(0, available.Count)];
        }

        private static void SetItem(string prefab, Action<int> setter)
        {
            if (string.IsNullOrWhiteSpace(prefab))
            {
                setter(0);
                return;
            }
            GameObject item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab.Trim()) : null;
            if (item != null)
                setter(prefab.Trim().GetStableHashCode());
            else
                Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.MerchantAppearanceItemUnavailable, prefab));
        }
    }
}
