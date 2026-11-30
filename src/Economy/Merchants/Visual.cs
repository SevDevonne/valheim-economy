using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public sealed partial class MerchantVisualController : MonoBehaviour
    {
        public string MerchantId;
        public bool Upgrade;
        private const string AppearanceKey = "ValeriusEconomy_Appearance_v7";
        private const string ProfessionOutfitKey = "ValeriusEconomy_ProfessionOutfit_v14";
        private const string HairColorKey = "ValeriusEconomy_HairColor_v12";

        private void Awake()
        {
            // Keep ghost colliders for Valheim/Infinity Hammer bounds checks, but make them triggers to avoid pushing players.
            if (!ZNetView.m_forceDisableInit)
                return;
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
                if (collider != null)
                    collider.isTrigger = true;
        }

        private IEnumerator Start()
        {
            // A Jotunn template has no active Start; only actual instances reach here. Do not modify the prefab itself or spawn ZNetViews inside this object.
            for (int i = 0; i < 80; i++)
            {
                if (ZNetScene.instance != null && (Upgrade || ObjectDB.instance != null))
                    break;
                yield return new WaitForSeconds(0.25f);
            }
            try
            {
                if (Upgrade)
                    CreateUpgradeStation();
                else
                    CreateNpc();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantVisualFailed, MerchantId, e));
                // Original sign stays visible and interactable.
            }
        }

        private static void StripVisualLogic(GameObject visual)
        {
            // Keep native Renderer, Animator, LODGroup and Transform components. Remove ZNetView, Piece, Sign, cartography gameplay scripts and physics.
            MerchantWear.Strip(visual);
            foreach (MonoBehaviour script in visual.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null)
                    UnityEngine.Object.DestroyImmediate(script);
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(collider);
            foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.DestroyImmediate(body);
        }

        private static int CountActiveRenderers(GameObject node)
        {
            return node.GetComponentsInChildren<Renderer>(true)
                .Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
        }

        private bool HideOriginalSign(GameObject replacement, float maxRadius)
        {
            // Check replacement renderer bounds before hiding the original sign; visible flags alone miss culling or displaced meshes.
            Renderer[] renderers = replacement.GetComponentsInChildren<Renderer>(true);
            int validCount = 0;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;
                Bounds b = renderer.bounds;
                if (float.IsNaN(b.center.x) || float.IsNaN(b.center.y) || float.IsNaN(b.center.z) ||
                    float.IsInfinity(b.center.x) || float.IsInfinity(b.center.y) || float.IsInfinity(b.center.z) ||
                    b.size.sqrMagnitude < 0.000001f)
                    continue;
                // Some particle effects have distant/huge bounds; don't use those to validate an NPC or a station visual.
                if (Vector3.Distance(b.center, transform.position) > maxRadius)
                    continue;
                validCount++;
            }
            if (validCount == 0)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantVisualBoundsInvalid, MerchantId, (Upgrade ? " station" : " NPC"), transform.position));
                return false;
            }
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                if (renderer != null && !renderer.transform.IsChildOf(replacement.transform))
                    renderer.enabled = false;
            return true;
        }

        private static void BottomAlign(Transform visual, float offset, float originY)
        {
            float bottom = float.PositiveInfinity;
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;
                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude > 0.000001f)
                    bottom = Mathf.Min(bottom, bounds.min.y);
            }
            if (!float.IsInfinity(bottom))
                visual.position += Vector3.up * (originY + offset - bottom);
        }

        private void CreateUpgradeStation()
        {
            GameObject source = ZNetScene.instance.GetPrefab("piece_cartographytable");
            if (source == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.CartographyTableMissing, MerchantId));
                return;
            }

            // Instantiate while inactive. This prevents the copied table's gameplay components from initializing before they are removed.
            GameObject anchor = new GameObject("CartographyTableVisual");
            anchor.SetActive(false);
            anchor.transform.SetParent(transform, false);
            GameObject model = UnityEngine.Object.Instantiate(source, anchor.transform, false);
            model.name = "CartographyTableModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            StripVisualLogic(model);
            model.SetActive(true);
            anchor.SetActive(true);
            BottomAlign(anchor.transform, 0f, transform.position.y);
            int active = CountActiveRenderers(anchor);
            if (active > 0)
            {
                if (!HideOriginalSign(anchor, 6f))
                    UnityEngine.Object.Destroy(anchor);
            }
            else
                UnityEngine.Object.Destroy(anchor);
        }

        private static T Remap<T>(Transform original, Transform copy, T source) where T : Component
        {
            if (source == null)
                return null;
            var path = new Stack<string>();
            Transform t = source.transform;
            while (t != null && t != original)
            {
                path.Push(t.name);
                t = t.parent;
            }
            if (t != original)
                return null;
            Transform found = copy;
            while (path.Count > 0 && found != null)
                found = found.Find(path.Pop());
            return found != null ? found.GetComponent<T>() : null;
        }

        private void CreateNpc()
        {
            GameObject source = ZNetScene.instance.GetPrefab("Player");
            if (source == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PlayerPrefabMissing, MerchantId));
                return;
            }
            Transform sourceVisual = source.transform.Find("Visual");
            VisEquipment original = source.GetComponent<VisEquipment>();
            Tuning.AppearanceDefinition config = MerchantId != null && Appearances.TryGetValue(MerchantId, out var appearance)
                ? appearance : null;
            if (sourceVisual == null || original == null || config == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PlayerVisualSettingsMissing, MerchantId));
                return;
            }

            GameObject anchor = new GameObject("CharacterVisual");
            anchor.SetActive(false);
            anchor.transform.SetParent(transform, false);
            anchor.transform.localRotation = Quaternion.Euler(0f, config.Facing, 0f);
            GameObject model = UnityEngine.Object.Instantiate(sourceVisual.gameObject, anchor.transform, false);
            model.name = "Visual";
            model.transform.localPosition = sourceVisual.localPosition;
            model.transform.localRotation = sourceVisual.localRotation;
            StripVisualLogic(model);
            model.SetActive(true);
            Animator idleAnimator = model.GetComponentInChildren<Animator>(true);
            if (idleAnimator != null)
                idleAnimator.enabled = true;

            SkinnedMeshRenderer body = Remap(sourceVisual, model.transform, original.m_bodyModel);
            ZNetView rootView = GetComponentInParent<ZNetView>();
            if (body == null || rootView == null || original.m_models == null || original.m_models.Length == 0)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PlayerModelsMissing, MerchantId));
                UnityEngine.Object.Destroy(anchor);
                return;
            }

            // Configure the copied equipment while disabled. Unity's OnEnable and Backpacks' registration must not run until the visual is ready.
            VisEquipment gear = anchor.AddComponent<VisEquipment>();
            gear.enabled = false;
            gear.m_nViewOverride = rootView;
            gear.m_bodyModel = body;
            gear.m_models = original.m_models;
            // VisEquipment.Awake performs player-specific facial-hair initialization. Suppress it for our NPC, then enable player-style visuals afterward.
            gear.m_isPlayer = false;
            gear.m_randomModelIndex = false;
            gear.m_isArmorStand = false;
            gear.m_leftHand = Remap(sourceVisual, model.transform, original.m_leftHand);
            gear.m_rightHand = Remap(sourceVisual, model.transform, original.m_rightHand);
            gear.m_helmet = Remap(sourceVisual, model.transform, original.m_helmet);
            gear.m_backShield = Remap(sourceVisual, model.transform, original.m_backShield);
            gear.m_backMelee = Remap(sourceVisual, model.transform, original.m_backMelee);
            gear.m_backTwohandedMelee = Remap(sourceVisual, model.transform, original.m_backTwohandedMelee);
            gear.m_backBow = Remap(sourceVisual, model.transform, original.m_backBow);
            gear.m_backTool = Remap(sourceVisual, model.transform, original.m_backTool);
            gear.m_backAtgeir = Remap(sourceVisual, model.transform, original.m_backAtgeir);
            gear.m_overrideHairMaterial = original.m_overrideHairMaterial;
            gear.m_disableHairShadows = original.m_disableHairShadows;
            anchor.SetActive(true);
            // Enable after configuration so Backpacks registers the copied VisEquipment in its OnEnable postfix.
            gear.m_isPlayer = true;
            gear.enabled = true;

            // The player root is the stable standing reference; animated equipment bounds are not.
            CapsuleCollider capsule = source.GetComponent<CapsuleCollider>();
            float foot = capsule != null && capsule.direction == 1
                ? capsule.center.y - Mathf.Max(capsule.height * 0.5f, capsule.radius) : 0f;
            anchor.transform.localPosition = Vector3.up * (config.HeightOffset - foot);
            int active = CountActiveRenderers(anchor);
            if (active == 0)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PlayerRenderersMissing, MerchantId));
                UnityEngine.Object.Destroy(anchor);
                return;
            }

            // Only the ZDO owner initializes equipment; copied VisEquipment reads the normal fields on clients.
            if (rootView.IsValid() && rootView.IsOwner() && ObjectDB.instance != null)
                SetAppearance(rootView.GetZDO(), gear, config);
            ConfigureHeldItemIdle(idleAnimator, config);
            if (!HideOriginalSign(anchor, 4f))
            {
                UnityEngine.Object.Destroy(anchor);
                return;
            }
            if (rootView.IsValid())
            {
                MerchantName label = gameObject.AddComponent<MerchantName>();
                float height = capsule != null && capsule.direction == 1
                    ? Mathf.Max(capsule.height, capsule.radius * 2f) : 2f;
                label.Initialize(MerchantIdentity.DisplayName(MerchantId) + " Trader", height + config.HeightOffset);
            }
        }

    }
}
