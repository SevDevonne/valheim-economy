using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private const float MaxAppearanceWindowWidth = EquipmentPanelX + EquipmentPanelWidth + 38f;
        private float AppearanceWindowWidth = MaxAppearanceWindowWidth;
        private Camera _merchantPreviewCamera;
        private RenderTexture _merchantPreviewTexture;
        private Light _merchantPreviewLight;
        private GameObject _merchantPreviewRig;
        private VisEquipment _merchantPreviewGear;

        private void MountPlayerAppearancePage(Transform root)
        {
            _shopkeeperEquipmentGridTick = null;
            AppearanceWindowWidth = MaxAppearanceWindowWidth;
            _window.SetSize(new Vector2(AppearanceWindowWidth, 520f), true);
            // Window mounts pages at its default 860-unit width even on a wider frame.
            var pageBounds = (RectTransform)root;
            pageBounds.sizeDelta = new Vector2(AppearanceWindowWidth - 20f, 500f);
            bool npc = _navigation.Page == MenuPage.MerchantAppearance;
            var terminal = _appearanceTerminal;
            var merchant = _shopkeeper;
            bool Active() => npc
                ? _navigation.Page == MenuPage.MerchantAppearance && _appearanceTerminal == terminal && MerchantAppearanceSessionValid
                : _navigation.Page == MenuPage.PlayerAppearance && _shopkeeper == merchant && ShopkeeperSessionValid;
            if (!Active()) return;
            var data = npc ? terminal.GetComponentInParent<ZNetView>().GetZDO() : merchant.Data;
            var outfit = npc ? MerchantVisualController.DefaultOutfit(terminal.MerchantId) : null;
            if (npc)
            {
                _windowTitle = null;
                _windowClose = NativeUI.CreateButton(root, CloseInfo, "X", new Rect(AppearanceWindowWidth - 88, 8, 50, 36));
            }
            else if (!ShopkeeperHeader(root)) return;
            if (data.GetInt("YAMM_Appearance") != 1 || ObjectDB.instance == null)
            {
                NativeUI.CreateButton(root, () => RedrawShopkeeper(), "Refresh", new Rect(18, 65, 180, 34));
                return;
            }

            var defaults = npc ? MerchantAppearanceDefaults.Read(data, outfit) : null;
            string defaultName = npc ? MerchantIdentity.DisplayName(terminal.MerchantId) : "";
            var name = MerchantField(root, npc ? NpcMerchantNames.Read(data, terminal.MerchantId) : merchant.MerchantName,
                new Rect(18, 57, 312, 36));
            string EditedName() => npc ? NpcMerchantNames.Normalize(name.text, terminal.MerchantId) : ShopkeeperNames.Clean(name.text);

            // PlayerCustomizaton's GetPlayer() targets the local player. Reuse its catalogue,
            // ordering and native VisEquipment ZDO values instead of invoking it on a real player.
            int[] hairStyles = CosmeticStyles("Hair");
            int[] beardStyles = CosmeticStyles("Beard");
            NativeUI.CreateText(root, "Body", new Rect(18, 107, 135, 35), 18);
            var body = NativeUI.CreateText(root, "", new Rect(189, 107, 101, 35), 18, null, NativeHeadingColor, TextAnchor.MiddleCenter);
            var hair = NativeUI.CreateText(root, "", new Rect(189, 153, 101, 35), 18, null, NativeHeadingColor, TextAnchor.MiddleCenter);
            var beard = NativeUI.CreateText(root, "", new Rect(189, 199, 101, 35), 18, null, NativeHeadingColor, TextAnchor.MiddleCenter);

            int model = Mathf.Clamp(data.GetInt(ZDOVars.s_modelIndex), 0, 1);
            int hairHash = data.GetInt(ZDOVars.s_hairItem);
            int beardHash = model == 0 ? data.GetInt(ZDOVars.s_beardItem) : 0;
            int hairIndex = Math.Max(0, Array.IndexOf(hairStyles, hairHash));
            int beardIndex = Math.Max(0, Array.IndexOf(beardStyles, beardHash));
            var barber = PlayerCustomizaton.m_barberInstance;
            Color skin0 = barber != null && barber.m_skinColor0 != barber.m_skinColor1 ? barber.m_skinColor0 : new Color(.37f, .23f, .17f);
            Color skin1 = barber != null && barber.m_skinColor0 != barber.m_skinColor1 ? barber.m_skinColor1 : new Color(1f, .87f, .75f);
            Color hair0 = barber != null && barber.m_hairColor0 != barber.m_hairColor1 ? barber.m_hairColor0 : new Color(.30f, .16f, .08f);
            Color hair1 = barber != null && barber.m_hairColor0 != barber.m_hairColor1 ? barber.m_hairColor1 : new Color(1f, .84f, .55f);
            float low = barber != null ? barber.m_hairMinLevel : .1f;
            float high = barber != null ? barber.m_hairMaxLevel : 1f;
            if (high <= low) { low = .1f; high = 1f; }

            Vector3 sc = data.GetVec3(ZDOVars.s_skinColor, Vector3.one);
            Vector3 hc = data.GetVec3(ZDOVars.s_hairColor, Vector3.one);
            int skin = ClosestTone(sc, skin0, skin1);
            float brightness = Mathf.Max(hc.x, hc.y, hc.z);
            int level = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(low, high, brightness) * 20), 0, 20);
            int tone = ClosestTone(hc / Mathf.Max(.001f, brightness), hair0 / Mathf.Max(.001f, hair0.maxColorComponent),
                hair1 / Mathf.Max(.001f, hair1.maxColorComponent));

            var draft = new ShopkeeperEquipment.Draft(data, outfit);
            if (!draft.Valid)
            {
                NativeUI.CreateText(root, "Equipment data unavailable.", new Rect(18, 465, AppearanceWindowWidth - 56f, 36), 15);
                return;
            }
            string originalName = EditedName();
            int originalModel = model, originalHair = hairHash, originalBeard = beardHash;
            int originalSkin = skin, originalTone = tone, originalLevel = level;
            Vector3 originalSkinColor = sc, originalHairColor = hc;
            Button save = null, discard = null, restoreDefaults = null;
            bool saving = false;
            bool HasChanges() => EditedName() != originalName ||
                model != originalModel || hairHash != originalHair || beardHash != originalBeard ||
                (npc ? sc != originalSkinColor || hc != originalHairColor :
                    skin != originalSkin || tone != originalTone || level != originalLevel) || draft.HasChanges;
            bool CanRestoreDefaults() => npc && ( EditedName() != defaultName || model != defaults.Model ||
                hairHash != defaults.Hair || beardHash != (defaults.Model == 0 ? defaults.Beard : 0) ||
                sc != defaults.Skin || hc != defaults.HairColor);
            void UpdateActions()
            {
                bool enabled = !saving && HasChanges();
                if (save != null) SetButtonEnabled(save, enabled);
                if (discard != null) SetButtonEnabled(discard, enabled);
                if (restoreDefaults != null) SetButtonEnabled(restoreDefaults, !saving && CanRestoreDefaults());
            }

            CreateMerchantPreview(root, draft);
            Action preview = () =>
            {
                UpdateAppearancePreview(model, hairHash, beardHash, sc, hc);
                UpdateActions();
            };
            Button beardBack = null, beardNext = null;
            Action paint = () =>
            {
                body.text = model == 0 ? "Male" : "Female";
                hair.text = CosmeticLabel(hairHash);
                beard.text = model == 1 ? "None" : CosmeticLabel(beardHash);
                SetButtonEnabled(beardBack, model == 0);
                SetButtonEnabled(beardNext, model == 0);
                preview();
            };

            Action<int> setBody = delta =>
            {
                model = 1 - model;
                if (model == 1)
                {
                    beardIndex = 0;
                    beardHash = 0;
                }
                paint();
            };
            AppearanceArrows(root, 107, setBody, out _, out _);
            NativeUI.CreateText(root, "Hair", new Rect(18, 153, 135, 35), 18);
            AppearanceArrows(root, 153, delta =>
            {
                hairIndex = (hairIndex + delta + hairStyles.Length) % hairStyles.Length;
                hairHash = hairStyles[hairIndex];
                paint();
            }, out _, out _);
            NativeUI.CreateText(root, "Beard", new Rect(18, 199, 135, 35), 18);
            AppearanceArrows(root, 199, delta =>
            {
                if (model != 0) return;
                beardIndex = (beardIndex + delta + beardStyles.Length) % beardStyles.Length;
                beardHash = beardStyles[beardIndex];
                paint();
            }, out beardBack, out beardNext);
            paint();

            // Vanilla's skin interpolation, and hair tone multiplied by a brightness level.
            NativeUI.CreateText(root, "Skin tone", new Rect(18, 251, 135, 35), 18);
            var skinSlider = CreateSlider(root, value =>
            {
                if (skin == value) return;
                skin = value;
                sc = skin == originalSkin ? originalSkinColor : Utils.ColorToVec3(Color.Lerp(skin0, skin1, skin / 20f));
                preview();
            }, skin, 0, 20, new Rect(155, 251, 175, 35));
            Action updateHair = () =>
            {
                hc = tone == originalTone && level == originalLevel ? originalHairColor :
                    Utils.ColorToVec3(Color.Lerp(hair0, hair1, tone / 20f) * Mathf.Lerp(low, high, level / 20f));
                preview();
            };
            NativeUI.CreateText(root, "Hair tone", new Rect(18, 297, 135, 35), 18);
            var toneSlider = CreateSlider(root, value => { if (tone != value) { tone = value; updateHair(); } },
                tone, 0, 20, new Rect(155, 297, 175, 35));
            NativeUI.CreateText(root, "Hair brightness", new Rect(18, 343, 135, 35), 18);
            var levelSlider = CreateSlider(root, value => { if (level != value) { level = value; updateHair(); } },
                level, 0, 20, new Rect(155, 343, 175, 35));

            Text feedback = NativeUI.CreateText(root, "", new Rect(18, 465, AppearanceWindowWidth - 56f, 36), 15);
            save = NativeUI.CreateButton(root, () =>
            {
                if (saving || !HasChanges()) return;
                if (!Active() || !(npc ? TryEditMerchantAppearance(terminal) : TryMerchantEdit()))
                {
                    feedback.text = "Unable to save. Try again.";
                    return;
                }

                void SaveCosmetics()
                {
                    data.Set(ZDOVars.s_modelIndex, model);
                    data.Set(ZDOVars.s_hairItem, hairHash);
                    data.Set(ZDOVars.s_noHair, hairHash == 0);
                    data.Set(ZDOVars.s_beardItem, model == 0 ? beardHash : 0);
                    data.Set(ZDOVars.s_noBeard, model != 0 || beardHash == 0);
                    data.Set(ZDOVars.s_skinColor, sc);
                    data.Set(ZDOVars.s_hairColor, hc);
                }

                string proposedName = EditedName();
                saving = true;
                UpdateActions();
                feedback.text = "Checking name...";
                void FinishSave(string nameError)
                {
                    if (feedback == null || !Active()) return;
                    saving = false;
                    UpdateActions();
                    if (!string.IsNullOrEmpty(nameError))
                    {
                        feedback.text = nameError;
                        return;
                    }
                    if (!(npc ? TryEditMerchantAppearance(terminal) : TryMerchantEdit()))
                    {
                        feedback.text = "Unable to save. Try again.";
                        return;
                    }
                    if (npc)
                    {
                        defaults.Remember(data);
                        draft.CommitAppearance(data);
                        SaveCosmetics();
                        data.Set(NpcMerchantNames.Key, proposedName == defaultName ? "" : proposedName);
                        data.Set(MerchantVisualController.CustomAppearanceKey, 1);
                        terminal.GetComponent<MerchantName>()?.Rename(proposedName);
                    }
                    else
                    {
                        if (!draft.Commit(merchant, Player.m_localPlayer, out string error))
                        {
                            feedback.text = error;
                            return;
                        }
                        SaveCosmetics();
                        merchant.Rename(proposedName);
                    }
                    ZDOMan.instance?.ForceSendZDO(data.m_uid);
                    CloseInfo();
                }
                if (npc) RequestMerchantName(terminal, proposedName, FinishSave);
                else RequestShopkeeperName(merchant, proposedName, FinishSave);
            }, "Save", new Rect(18, 418, AppearanceWindowWidth - 56f, 36), false);
            discard = CreateResetButton(root, () =>
            {
                if (saving || !Active() || !HasChanges()) return;
                RedrawShopkeeper("");
            }, new Rect(AppearanceWindowWidth - 132f, 8, 36, 36), false);
            var discardTooltip = CreateRoundedTooltip(discard.gameObject, discard.transform,
                "Discard changes", new Rect(-124f, 38f, 160f, 24f));
            discardTooltip.Label.raycastTarget = false;

            if (npc) restoreDefaults = NativeUI.CreateButton(root, () =>
            {
                if (saving || !Active() || !CanRestoreDefaults()) return;

                // Restore cosmetic defaults as an unsaved edit; retain equipment.
                model = defaults.Model;
                hairHash = defaults.Hair;
                beardHash = model == 0 ? defaults.Beard : 0;
                hairIndex = Math.Max(0, Array.IndexOf(hairStyles, hairHash));
                beardIndex = Math.Max(0, Array.IndexOf(beardStyles, beardHash));
                sc = defaults.Skin;
                hc = defaults.HairColor;
                skin = ClosestTone(sc, skin0, skin1);
                brightness = Mathf.Max(hc.x, hc.y, hc.z);
                level = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(low, high, brightness) * 20), 0, 20);
                tone = ClosestTone(hc / Mathf.Max(.001f, brightness), hair0 / Mathf.Max(.001f, hair0.maxColorComponent),
                    hair1 / Mathf.Max(.001f, hair1.maxColorComponent));
                skinSlider.Set(skin);
                toneSlider.Set(tone);
                levelSlider.Set(level);
                name.text = defaultName;
                paint();
                feedback.text = "";
            }, "Restore Defaults", new Rect(18, 8, 180, 36), false);
            if (name != null) name.onValueChanged.AddListener(_ => UpdateActions());
            UpdateActions();

            // Fit the wooden frame and its footer to the occupied inventory width,
            // without remounting the page or discarding unsaved appearance edits.
            MountShopkeeperEquipmentGrid(root, Active, draft, feedback, preview, inventoryWidth =>
            {
                AppearanceWindowWidth = EquipmentPanelX + inventoryWidth + 38f;
                _window.SetSize(new Vector2(AppearanceWindowWidth, 520f), true);
                pageBounds.sizeDelta = new Vector2(AppearanceWindowWidth - 20f, 500f);
                NativeUI.SetRect(_windowClose.gameObject, new Rect(AppearanceWindowWidth - 88f, 8, 50, 36));
                NativeUI.SetRect(discard.gameObject, new Rect(AppearanceWindowWidth - 132f, 8, 36, 36));
                NativeUI.SetRect(save.gameObject, new Rect(18, 418, AppearanceWindowWidth - 56f, 36));
                NativeUI.SetRect(feedback.gameObject, new Rect(18, 465, AppearanceWindowWidth - 56f, 36));
                UpdateActions();
            });
        }

        private static int[] CosmeticStyles(string prefix) => new[] { 0 }.Concat(ObjectDB.instance
            .GetAllItems(ItemDrop.ItemData.ItemType.Customization, prefix)
            .Where(item => item != null && !item.name.Contains("_") && !item.name.EndsWith("None", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => ItemLabel(item.name))
            .Select(item => item.name.GetStableHashCode())).Distinct().ToArray();

        private static string CosmeticLabel(int hash)
        {
            if (hash == 0) return "None";
            var item = ObjectDB.instance.GetItemPrefab(hash)?.GetComponent<ItemDrop>();
            return item == null ? "None" : ItemLabel(item.name);
        }

        private static int ClosestTone(Vector3 value, Color from, Color to)
        {
            Vector3 a = Utils.ColorToVec3(from), b = Utils.ColorToVec3(to), delta = b - a;
            return delta.sqrMagnitude < .00001f ? 0 :
                Mathf.Clamp(Mathf.RoundToInt(Vector3.Dot(value - a, delta) / delta.sqrMagnitude * 20), 0, 20);
        }

        private static void AppearanceArrows(Transform root, int y, Action<int> action,
            out Button back, out Button next)
        {
            back = NativeUI.CreateButton(root, () => action(-1), "<", new Rect(155, y, 34, 35));
            next = NativeUI.CreateButton(root, () => action(1), ">", new Rect(296, y, 34, 35));
        }

        // The preview rig is local-only and independent of the actual merchant.
        private void CreateMerchantPreview(Transform root, ShopkeeperEquipment.Draft draft)
        {
            ClearPlayerAppearancePreview();
            _merchantPreviewRig = MerchantVisualController.CreateAppearancePreview(out _merchantPreviewGear);
            if (_merchantPreviewRig == null)
            {
                NativeUI.CreateText(root, "Preview unavailable.", new Rect(344, 57, 250, 350), 18,
                    null, NativeSecondaryText, TextAnchor.MiddleCenter);
                return;
            }
            try
            {
                ApplyPreviewEquipment(draft);
            }
            catch (Exception ex)
            {
                LogWarningOnce("Could not show equipment on the shopkeeper preview: " + ex.Message);
                ClearPlayerAppearancePreview();
                NativeUI.CreateText(root, "Preview unavailable.", new Rect(344, 57, 250, 350), 18,
                    null, NativeSecondaryText, TextAnchor.MiddleCenter);
                return;
            }
            var image = new GameObject("MerchantPreview", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(root, false);
            NativeUI.SetRect(image, new Rect(344, 57, 250, 350));
            var raw = image.GetComponent<RawImage>();
            raw.raycastTarget = false;
            _merchantPreviewTexture = new RenderTexture(250, 350, 16);
            _merchantPreviewTexture.Create();
            raw.texture = _merchantPreviewTexture;
            var cameraObject = new GameObject("MerchantPreviewCamera");
            _merchantPreviewCamera = cameraObject.AddComponent<Camera>();
            _merchantPreviewCamera.enabled = false;
            _merchantPreviewCamera.targetTexture = _merchantPreviewTexture;
            _merchantPreviewCamera.clearFlags = CameraClearFlags.SolidColor;
            _merchantPreviewCamera.backgroundColor = new Color(.08f, .09f, .10f);
            _merchantPreviewCamera.nearClipPlane = .05f;
            _merchantPreviewCamera.farClipPlane = 5f;
            // Use a separate render pass for the merchant's renderers only.
            // Unity's built-in UI layer is not a gameplay character layer.
            const int previewLayer = 5;
            _merchantPreviewCamera.cullingMask = 1 << previewLayer;
            _merchantPreviewLight = cameraObject.AddComponent<Light>();
            _merchantPreviewLight.type = LightType.Directional;
            _merchantPreviewLight.cullingMask = 1 << previewLayer;
            _merchantPreviewLight.intensity = 1f;
            _merchantPreviewLight.shadows = LightShadows.None;
            _merchantPreviewLight.enabled = false;
            _merchantPreviewCamera.orthographic = true;
            _merchantPreviewCamera.orthographicSize = 1.2f;
            Transform target = _merchantPreviewRig.transform;
            Vector3 focus = target.position + Vector3.up * 1.05f;
            cameraObject.transform.position = focus + target.forward * 3.1f + target.right * .25f;
            cameraObject.transform.rotation = Quaternion.LookRotation(focus - cameraObject.transform.position);
            // Render manually after visual updates; the main camera never sees the temporary layer.
        }

        private void ApplyPreviewEquipment(ShopkeeperEquipment.Draft draft)
        {
            int Hash(VisSlot slot) =>
                draft.Item(slot)?.m_dropPrefab?.name.GetStableHashCode() ?? draft.DefaultHash(slot);
            int Quality(VisSlot slot) => draft.Item(slot)?.m_quality ?? 1;
            int Variant(VisSlot slot) => draft.Item(slot)?.m_variant ?? 0;
            _merchantPreviewGear.SetChestItem(Hash(VisSlot.Chest));
            _merchantPreviewGear.SetLegItem(Hash(VisSlot.Legs));
            _merchantPreviewGear.SetHelmetItem(Hash(VisSlot.Helmet));
            _merchantPreviewGear.SetShoulderItem(Hash(VisSlot.Shoulder), Variant(VisSlot.Shoulder), Quality(VisSlot.Shoulder));
            _merchantPreviewGear.SetRightItem(Hash(VisSlot.HandRight), Quality(VisSlot.HandRight));
            _merchantPreviewGear.SetLeftItem(Hash(VisSlot.HandLeft), Variant(VisSlot.HandLeft), Quality(VisSlot.HandLeft));
            _merchantPreviewGear.SetLeftBackItem(Hash(VisSlot.BackLeft), Variant(VisSlot.BackLeft), Quality(VisSlot.BackLeft));
            _merchantPreviewGear.SetRightBackItem(Hash(VisSlot.BackRight), Quality(VisSlot.BackRight));
            _merchantPreviewGear.SetUtilityItem(Hash(VisSlot.Utility));
        }

        private void UpdateAppearancePreview(int model, int hair, int beard, Vector3 skin, Vector3 hairColor)
        {
            if (_merchantPreviewGear == null) return;
            bool oldForce = ZNetView.m_forceDisableInit;
            try
            {
                // Never create a network object, even if a modded accessory contains a view.
                ZNetView.m_forceDisableInit = true;
                _merchantPreviewGear.SetModel(model);
                _merchantPreviewGear.SetHairItem(hair);
                _merchantPreviewGear.SetBeardItem(model == 0 ? beard : 0);
                _merchantPreviewGear.SetSkinColor(skin);
                _merchantPreviewGear.SetHairColor(hairColor);
                _merchantPreviewGear.CustomUpdate(0f, 0f);
                // Newly attached hair and beards receive their colour on the next native update.
                _merchantPreviewGear.CustomUpdate(0f, 0f);
            }
            catch (Exception ex)
            {
                LogWarningOnce("Could not show the shopkeeper appearance preview: " + ex.Message);
                ClearPlayerAppearancePreview();
            }
            finally { ZNetView.m_forceDisableInit = oldForce; }
        }

        private void RenderShopkeeperPreview()
        {
            if (_merchantPreviewCamera == null || !IsMenuOpen ||
                !IsAppearancePage || _merchantPreviewRig == null) return;
            var layers = _merchantPreviewRig.GetComponentsInChildren<Renderer>(false)
                .Where(renderer => renderer.enabled)
                .Select(renderer => renderer.gameObject).Distinct()
                .Select(obj => (Object: obj, Layer: obj.layer)).ToArray();
            try
            {
                foreach (var entry in layers) entry.Object.layer = 5;
                _merchantPreviewLight.enabled = true;
                _merchantPreviewCamera.Render();
            }
            finally
            {
                if (_merchantPreviewLight != null) _merchantPreviewLight.enabled = false;
                foreach (var entry in layers)
                    if (entry.Object != null) entry.Object.layer = entry.Layer;
            }
        }

        private void ClearPlayerAppearancePreview()
        {
            if (_merchantPreviewGear != null && _merchantPreviewGear.m_bodyModel != null)
                foreach (Material material in _merchantPreviewGear.m_bodyModel.materials)
                    if (material != null) Destroy(material);
            if (_merchantPreviewRig != null)
            {
                _merchantPreviewRig.SetActive(false);
                Destroy(_merchantPreviewRig);
            }
            _merchantPreviewRig = null;
            _merchantPreviewGear = null;
            if (_merchantPreviewCamera != null)
            {
                _merchantPreviewCamera.enabled = false;
                _merchantPreviewCamera.targetTexture = null;
                Destroy(_merchantPreviewCamera.gameObject);
            }
            if (_merchantPreviewTexture != null)
            {
                _merchantPreviewTexture.Release();
                Destroy(_merchantPreviewTexture);
            }
            _merchantPreviewCamera = null;
            _merchantPreviewLight = null;
            _merchantPreviewTexture = null;
        }
    }
}
