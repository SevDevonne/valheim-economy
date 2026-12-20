using UnityEngine;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Collections;
    using global::System.Linq;
    using global::System;

    public sealed partial class MerchantVisualController : MonoBehaviour
    {
        private static readonly System.Random DialogueRng = new System.Random();
        internal static void SpeakAt(Transform target, string merchant)
        {
            if (target == null || Chat.instance == null)
            {
                return;
            }

            if (!MerchantIdentity.TryParse(merchant, out MerchantId id))
            {
                return;
            }

            var lines = MerchantTuning.Dialogue[id];
            string line = lines[DialogueRng.Next(lines.Count)];
            MerchantName label = target.GetComponent<MerchantName>();
            if (label != null)
            {
                label.Speak(line);
            }
            else
            {
                Chat.instance.SetNpcText(target.gameObject, Vector3.up * 1.45f, 15f, 4.5f,
                    MerchantIdentity.DisplayName(merchant), line, false);
            }
        }


        public string MerchantId;
        public bool Upgrade;
        public bool IsShopkeeper;
        private const string AppearanceKey = "YAMM_Appearance";
        private const string ProfessionOutfitKey = "YAMM_ProfessionOutfit";
        private const string HairColorKey = "YAMM_HairColor";
        internal const string CustomAppearanceKey = "YAMM_CustomAppearance";

        private void Awake()
        {
            // Keep placement colliders as triggers so they cannot push players.
            if (!ZNetView.m_forceDisableInit)
            {
                return;
            }

            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {

                if (collider != null)
                {
                    collider.isTrigger = true;
                }
            }
        }

        private IEnumerator Start()
        {
            // Start runs on placed instances only; do not change prefabs or spawn ZNetViews.
            for (int i = 0; i < 80; i++)
            {
                if (ZNetScene.instance != null && (Upgrade || ObjectDB.instance != null))
                {
                    break;
                }

                yield return new WaitForSeconds(0.25f);
            }
            try
            {
                if (Upgrade)
                {
                    CreateUpgradeStation();
                }
                else
                {
                    CreateNpc();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(string.Format("Could not display merchant {0}: {1}", MerchantId, e));
            }
        }

        private static void StripVisualLogic(GameObject visual)
        {
            RegisterMerchantPrefabs.StripWear(visual);
            foreach (MonoBehaviour script in visual.GetComponentsInChildren<MonoBehaviour>(true))
            {

                if (script != null)
                {
                    UnityEngine.Object.DestroyImmediate(script);
                }
            }

            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(collider);
            }

            foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true))
            {
                UnityEngine.Object.DestroyImmediate(body);
            }
        }

        private static int CountActiveRenderers(GameObject node)
        {
            return node.GetComponentsInChildren<Renderer>(true)
                .Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
        }

        private bool HideOriginalSign(GameObject replacement, float maxRadius)
        {
            // Check bounds before hiding the sign; visibility flags miss displaced meshes.
            Renderer[] renderers = replacement.GetComponentsInChildren<Renderer>(true);
            int validCount = 0;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Bounds b = renderer.bounds;
                if (float.IsNaN(b.center.x) || float.IsNaN(b.center.y) || float.IsNaN(b.center.z) ||
                    float.IsInfinity(b.center.x) || float.IsInfinity(b.center.y) || float.IsInfinity(b.center.z) ||
                    b.size.sqrMagnitude < 0.000001f)
                {
                    continue;
                }
                // Ignore particle bounds when checking visual placement.

                if (Vector3.Distance(b.center, transform.position) > maxRadius)
                {
                    continue;
                }

                validCount++;
            }
            if (validCount == 0)
            {
                Plugin.Log.LogError(string.Format("Could not show the model for merchant {0}{1} at {2}. The original sign will remain visible.", MerchantId, (Upgrade ? " station" : " NPC"), transform.position));
                return false;
            }
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {

                if (renderer != null && !renderer.transform.IsChildOf(replacement.transform))
                {
                    renderer.enabled = false;
                }
            }

            return true;
        }

        private static void BottomAlign(Transform visual, float offset, float originY)
        {
            float bottom = float.PositiveInfinity;
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude > 0.000001f)
                {
                    bottom = Mathf.Min(bottom, bounds.min.y);
                }
            }
            if (!float.IsInfinity(bottom))
            {
                visual.position += Vector3.up * (originY + offset - bottom);
            }
        }

        private void CreateUpgradeStation()
        {
            GameObject source = ZNetScene.instance.GetPrefab("piece_cartographytable");
            if (source == null)
            {
                Plugin.Log.LogError(string.Format("Merchant {0}: could not find the cartography table in the game.", MerchantId));
                return;
            }

            // Clone inactive so gameplay scripts cannot run before removal.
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
                {
                    UnityEngine.Object.Destroy(anchor);
                }
            }
            else
            {
                UnityEngine.Object.Destroy(anchor);
            }
        }

        private static T Remap<T>(Transform original, Transform copy, T source) where T : Component
        {
            if (source == null)
            {
                return null;
            }

            var path = new Stack<string>();
            Transform t = source.transform;
            while (t != null && t != original)
            {
                path.Push(t.name);
                t = t.parent;
            }
            if (t != original)
            {

                return null;
            }

            Transform found = copy;
            while (path.Count > 0 && found != null)
            {
                found = found.Find(path.Pop());
            }

            return found != null ? found.GetComponent<T>() : null;
        }

        // Reuse the same stripped vanilla character visual as world merchants. This rig
        // has no Player, persistent ZDO, colliders, or gameplay components.
        internal static GameObject CreateAppearancePreview(out VisEquipment gear)
        {
            gear = null;
            GameObject source = ZNetScene.instance?.GetPrefab("Player");
            Transform sourceVisual = source != null ? source.transform.Find("Visual") : null;
            VisEquipment original = source != null ? source.GetComponent<VisEquipment>() : null;
            if (sourceVisual == null || original == null || original.m_models == null || original.m_models.Length == 0)
                return null;

            var anchor = new GameObject("ShopkeeperAppearancePreview");
            anchor.SetActive(false);
            anchor.transform.position = new Vector3(0f, -10000f, 0f);
            try
            {
                GameObject model = UnityEngine.Object.Instantiate(sourceVisual.gameObject, anchor.transform, false);
                model.name = "Visual";
                model.transform.localPosition = sourceVisual.localPosition;
                model.transform.localRotation = sourceVisual.localRotation;
                StripVisualLogic(model);
                model.SetActive(true);
                var body = Remap(sourceVisual, model.transform, original.m_bodyModel);
                if (body == null)
                    throw new InvalidOperationException("Shopkeeper preview model is unavailable.");

                // Vanilla character selection also suppresses ZNetView initialization.
                // VisEquipment uses its local fields when GetZDO() returns null.
                var view = anchor.AddComponent<ZNetView>();
                gear = anchor.AddComponent<VisEquipment>();
                gear.enabled = false;
                gear.m_nViewOverride = view;
                gear.m_bodyModel = body;
                gear.m_models = original.m_models;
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
                bool oldForce = ZNetView.m_forceDisableInit;
                try
                {
                    ZNetView.m_forceDisableInit = true;
                    anchor.SetActive(true);
                }
                finally { ZNetView.m_forceDisableInit = oldForce; }
                gear.m_isPlayer = true;
                // The preview is driven explicitly rather than joining the world updater.
                foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
                {
                    animator.enabled = true;
                    animator.updateMode = AnimatorUpdateMode.Normal;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (LODGroup lod in model.GetComponentsInChildren<LODGroup>(true))
                    lod.ForceLOD(0);
                body.updateWhenOffscreen = true;
                CapsuleCollider capsule = source.GetComponent<CapsuleCollider>();
                float foot = capsule != null && capsule.direction == 1
                    ? capsule.center.y - Mathf.Max(capsule.height * .5f, capsule.radius) : 0f;
                model.transform.localPosition += Vector3.up * -foot;
                return anchor;
            }
            catch (Exception ex)
            {
                UnityEngine.Object.Destroy(anchor);
                gear = null;
                Plugin.LogWarningOnce("Could not create Shopkeeper preview: " + ex.Message);
                return null;
            }
        }

        private void CreateNpc()
        {
            GameObject source = ZNetScene.instance.GetPrefab("Player");
            if (source == null)
            {
                Plugin.Log.LogError(string.Format("Merchant {0}: could not find the player model.", MerchantId));
                return;
            }
            Transform sourceVisual = source.transform.Find("Visual");
            VisEquipment original = source.GetComponent<VisEquipment>();
            MerchantTuning.AppearanceDefinition config = IsShopkeeper
                ? ShopkeeperRegistration.DefaultAppearance
                : MerchantId != null && Appearances.TryGetValue(MerchantId, out var appearance) ? appearance : null;
            if (sourceVisual == null || original == null || config == null)
            {
                Plugin.Log.LogError(string.Format("Merchant {0}: the player model is missing equipment or appearance components.", MerchantId));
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
            {
                idleAnimator.enabled = true;
            }

            SkinnedMeshRenderer body = Remap(sourceVisual, model.transform, original.m_bodyModel);
            ZNetView rootView = GetComponentInParent<ZNetView>();
            if (body == null || rootView == null || original.m_models == null || original.m_models.Length == 0)
            {
                Plugin.Log.LogError(string.Format("Merchant {0}: the copied player model has no usable body.", MerchantId));
                UnityEngine.Object.Destroy(anchor);
                return;
            }

            // Set equipment before OnEnable or Backpacks registration.
            VisEquipment gear = anchor.AddComponent<VisEquipment>();
            gear.enabled = false;
            gear.m_nViewOverride = rootView;
            gear.m_bodyModel = body;
            gear.m_models = original.m_models;
            // Skip player facial-hair setup for NPCs, then enable player-style visuals.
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
            // Enable after setup so Backpacks registers the copied equipment.
            gear.m_isPlayer = true;
            gear.enabled = true;

            // Use the player root for standing height, not animated equipment bounds.
            CapsuleCollider capsule = source.GetComponent<CapsuleCollider>();
            float foot = capsule != null && capsule.direction == 1
                ? capsule.center.y - Mathf.Max(capsule.height * 0.5f, capsule.radius) : 0f;
            anchor.transform.localPosition = Vector3.up * (config.HeightOffset - foot);
            int active = CountActiveRenderers(anchor);
            if (active == 0)
            {
                Plugin.Log.LogError(string.Format("Merchant {0}: the player model has no visible parts.", MerchantId));
                UnityEngine.Object.Destroy(anchor);
                return;
            }

            ConfigureHeldItemIdle(idleAnimator, config);
            if (!HideOriginalSign(anchor, 4f))
            {
                UnityEngine.Object.Destroy(anchor);
                return;
            }
            if (IsShopkeeper && Player.IsPlacementGhost(gameObject))
            {
                gear.SetModel(config.Model);
                ApplyProfessionOutfit(gear, config);
                SetItem(config.Hair, gear.SetHairItem);
                SetItem(config.Beard, gear.SetBeardItem);
                foreach (Transform child in anchor.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = gameObject.layer;
                return;
            }
            StartCoroutine(InitializeAppearance(rootView, gear, config));
            if (rootView.IsValid())
            {
                MerchantName label = gameObject.AddComponent<MerchantName>();
                float height = capsule != null && capsule.direction == 1
                    ? Mathf.Max(capsule.height, capsule.radius * 2f) : 2f;
                label.Initialize(IsShopkeeper ? (GetComponent<ShopkeeperInteraction>()?.MerchantName ?? ShopkeeperRegistration.DisplayName) : NpcMerchantNames.Read(rootView.GetZDO(), MerchantId), height + config.HeightOffset);
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;
    using global::System;

    public sealed partial class MerchantVisualController
    {
        private static readonly Dictionary<string, MerchantTuning.AppearanceDefinition> Appearances = MerchantTuning.Appearance.Merchants
            .ToDictionary(row => MerchantIdentity.Name(row.Id.Value), StringComparer.Ordinal);
        internal static MerchantTuning.AppearanceDefinition DefaultOutfit(string merchant) =>
            merchant != null && Appearances.TryGetValue(merchant, out var appearance) ? appearance : null;

        private static readonly Vector3[] HairColors = MerchantTuning.Appearance.HairColors
            .Select(row => new Vector3(row.Red, row.Green, row.Blue)).ToArray();

        private static global::System.Collections.IEnumerator InitializeAppearance(ZNetView view, VisEquipment gear, MerchantTuning.AppearanceDefinition appearance)
        {
            while (view != null && gear != null)
            {
                if (view.IsValid())
                {
                    ZDO zdo = view.GetZDO();
                    if (view.IsOwner() && ObjectDB.instance != null)
                    {
                        SetAppearance(zdo, gear, appearance);
                        yield break;
                    }

                    if (zdo.GetInt(AppearanceKey) == 1 &&
                        zdo.GetInt(HairColorKey) == 1 &&
                        zdo.GetInt(ProfessionOutfitKey) == MerchantTuning.Appearance.Revision)
                    {
                        yield break;
                    }
                }

                yield return new WaitForSeconds(0.25f);
            }
        }

        private static void SetAppearance(ZDO zdo, VisEquipment gear, MerchantTuning.AppearanceDefinition appearance)
        {
            if (zdo == null)
            {
                return;
            }
            // Set missing hair colour without changing saved NPC identities.

            if (zdo.GetInt(HairColorKey) != 1)
            {
                Vector3 color = HairColors[UnityEngine.Random.Range(0, HairColors.Length)];
                gear.SetHairColor(color);
                zdo.Set(HairColorKey, 1);
            }
            if (zdo.GetInt(AppearanceKey) == 1)
            {
                if (!appearance.Id.HasValue)
                {
                    if (zdo.GetInt(ZDOVars.s_chestItem) == 0)
                        zdo.Set(ZDOVars.s_chestItem, appearance.Chest.GetStableHashCode());
                    if (zdo.GetInt(ZDOVars.s_legItem) == 0)
                        zdo.Set(ZDOVars.s_legItem, appearance.Legs.GetStableHashCode());
                    return;
                }
                // An explicitly edited NPC keeps its saved appearance on reload and outfit revisions.
                if (zdo.GetInt(CustomAppearanceKey) == 1)
                {
                    zdo.Set(ProfessionOutfitKey, MerchantTuning.Appearance.Revision);
                    return;
                }
                if (appearance.FemaleOnly)
                {
                    if (gear.m_models.Length > 1)
                    {
                        gear.SetModel(1);
                    }

                    SetItem("", gear.SetBeardItem);
                }
                // Only the ZDO owner applies each outfit update.
                if (zdo.GetInt(ProfessionOutfitKey) != MerchantTuning.Appearance.Revision)
                {
                    ApplyProfessionOutfit(gear, appearance);
                    zdo.Set(ProfessionOutfitKey, MerchantTuning.Appearance.Revision);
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
            if (appearance.FemaleOnly)
            {
                model = Math.Min(1, gear.m_models.Length - 1);
                beard = "";
            }

            gear.SetModel(model);
            ApplyProfessionOutfit(gear, appearance);
            SetItem(hair, gear.SetHairItem);
            SetItem(beard, gear.SetBeardItem);
            zdo.Set(ProfessionOutfitKey, MerchantTuning.Appearance.Revision);
            zdo.Set(AppearanceKey, 1);
        }

        private static void ApplyProfessionOutfit(VisEquipment gear, MerchantTuning.AppearanceDefinition appearance)
        {
            SetItem(appearance.Chest, gear.SetChestItem);
            SetItem(appearance.Legs, gear.SetLegItem);
            SetItem(appearance.Helmet, gear.SetHelmetItem);
            SetItem(appearance.Cape, hash => gear.SetShoulderItem(hash, 0, 1));
            SetItem(appearance.RightHand, hash => gear.SetRightItem(hash, 1));
            SetItem(appearance.LeftHand, hash => gear.SetLeftItem(hash, 0, 1));
        }

        // Copy held-item animation parameters when native animation sync is absent.
        private static void ConfigureHeldItemIdle(Animator animator, MerchantTuning.AppearanceDefinition appearance)
        {
            if (animator == null || ObjectDB.instance == null)
            {
                return;
            }

            if (!appearance.Idle)
            {
                return;
            }

            string itemName = appearance.RightHand;
            if (string.IsNullOrEmpty(itemName))
            {
                return;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(itemName.Trim());
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            if (drop == null || drop.m_itemData == null || drop.m_itemData.m_shared == null)
            {
                return;
            }
            int state = (int)drop.m_itemData.m_shared.m_animationState;
            bool hasFloat = false, hasInteger = false;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.name == "statef" && parameter.type == AnimatorControllerParameterType.Float)
                {
                    hasFloat = true;
                }

                if (parameter.name == "statei" && parameter.type == AnimatorControllerParameterType.Int)
                {
                    hasInteger = true;
                }
            }
            if (hasFloat)
            {
                animator.SetFloat("statef", state);
            }

            if (hasInteger)
            {
                animator.SetInteger("statei", state);
            }

        }

        private static string RandomCosmetic(string prefix, int max)
        {
            if (ObjectDB.instance == null)
            {

                return "";
            }

            var available = new List<string>();
            for (int i = 1; i <= max; i++)
            {
                string name = prefix + i;
                if (ObjectDB.instance.GetItemPrefab(name) != null)
                {
                    available.Add(name);
                }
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
            {
                setter(prefab.Trim().GetStableHashCode());
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::HarmonyLib;
    using global::System.Collections.Generic;

    internal sealed class MerchantName : MonoBehaviour
    {
        private const float DisplayRange = 15f;
        private const float SpeechSeconds = 4.5f;
        private const float RefreshSeconds = .25f;
        private const float HeadPadding = .25f;
        private static readonly HashSet<MerchantName> Names = new HashSet<MerchantName>();
        private static float _nextRefresh;
        private static Chat _chat;
        private Chat.NpcText _label;
        private string _title;
        private string _speech;
        private float _speechEnds;
        private Vector3 _offset;
        private ShopkeeperInteraction _shopkeeper;
        private EconomyTerminal _merchant;

        internal void Initialize(string title, float height)
        {
            _title = title;
            _shopkeeper = GetComponent<ShopkeeperInteraction>();
            _merchant = GetComponent<EconomyTerminal>();
            _offset = Vector3.up * (height + HeadPadding);
        }

        internal void Rename(string title)
        {
            if (_title == title) return;
            _title = title;
            RefreshText();
        }

        internal void Speak(string line)
        {
            _speech = line;
            _speechEnds = Time.time + SpeechSeconds;
            RefreshText();
        }

        internal void ClearSpeech()
        {
            _speech = null;
            _speechEnds = 0f;
            RefreshText();
        }

        private void OnEnable() => Names.Add(this);

        private void OnDisable()
        {
            Names.Remove(this);
            if (_label != null && Chat.instance != null)
            {
                Chat.instance.ClearNpcText(gameObject);
            }

            _label = null;
            _speech = null;
        }

        private void RefreshText()
        {
            if (_label == null || _label.m_gui == null)
            {
                return;
            }

            _label.m_topic = _speech == null ? string.Empty : _title;
            _label.m_text = _speech ?? NameText();
            _label.UpdateText();
        }

        private string NameText() => "<color=orange>" + _title + "</color>";

        private void Refresh(Chat chat, List<Chat.NpcText> labels, Vector3 camera)
        {
            if (_shopkeeper != null && _shopkeeper.Valid)
                Rename(_shopkeeper.MerchantName);
            else if (_merchant != null)
                Rename(_merchant.GetHoverName());
            if (string.IsNullOrEmpty(_title))
            {
                return;
            }

            if (_label != null && !labels.Contains(_label))
            {
                _label = null;
            }

            if (_speech != null && Time.time >= _speechEnds)
            {
                ClearSpeech();
            }

            if (_label != null || (camera - transform.position - _offset).sqrMagnitude > DisplayRange * DisplayRange)
            {
                return;
            }

            string topic = _speech == null ? string.Empty : _title;
            chat.SetNpcText(gameObject, _offset, DisplayRange, 0f, topic, _speech ?? NameText(), false);
            foreach (Chat.NpcText label in labels)
            {
                if (label.m_go != gameObject)
                {
                    continue;
                }

                _label = label;
                break;
            }
        }

        [HarmonyPatch(typeof(Chat), "UpdateNpcTexts")]
        private static class UpdateNames
        {
            private static void Prefix(Chat __instance, List<Chat.NpcText> ___m_npcTexts)
            {
                if (Names.Count == 0 || Player.m_localPlayer == null || Hud.instance == null || Hud.instance.m_userHidden)
                {
                    return;
                }

                if (_chat != __instance)
                {
                    _chat = __instance;
                    _nextRefresh = 0f;
                }
                if (Time.unscaledTime < _nextRefresh)
                {
                    return;
                }

                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                Camera camera = Utils.GetMainCamera();
                if (camera == null)
                {
                    return;
                }

                foreach (MerchantName name in Names)
                {

                    if (name != null)
                    {

                        name.Refresh(__instance, ___m_npcTexts, camera.transform.position);
                    }
                }
            }
        }
    }
}
