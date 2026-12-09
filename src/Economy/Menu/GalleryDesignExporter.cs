using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ValeriusYAMM
{
    internal sealed class GalleryDesignExporter
    {
        private string _directory;
        private string _category, _source;
        private RectTransform _assetOwner;
        private Graphic _stateTarget;
        private readonly List<Dictionary<string, object>> _variants = new List<Dictionary<string, object>>();
        private Sprite _stateSprite;
        private Color? _stateColor;
        private static readonly Dictionary<string, string> _assets = new Dictionary<string, string>();
        private static readonly HashSet<string> Prompts = new HashSet<string>();
        private RectTransform _root;
        private bool _visibleOnly;
        private List<Dictionary<string, object>> _elements;
        private readonly Dictionary<Sprite, string> _sprites = new Dictionary<Sprite, string>();
        internal static string DesignFolder => Path.Combine(BepInEx.Paths.ConfigPath, "ValeriusYAMM", "UI Gallery", "Design Library");
        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        private static string Hash(string text) => Hash(Encoding.UTF8.GetBytes(text));

        internal static string Category(RectTransform r)
        {
            if (r.GetComponent<Slider>() != null) return "Sliders";
            if (r.GetComponent<Scrollbar>() != null) return "Scrollbars";
            if (r.GetComponent<Toggle>() != null) return "Toggles";
            if (r.GetComponent<TMP_InputField>() != null || r.GetComponent<InputField>() != null) return "Inputs";
            if (r.GetComponent<TMP_Dropdown>() != null || r.GetComponent<Dropdown>() != null) return "Inputs";
            string n = r.name.ToLowerInvariant();
            if (n.Contains("tooltip")) return "Tooltips";
            if (n.Contains("tab")) return "Tabs";
            if (r.GetComponent<Button>() != null) return "Buttons";
            if (n.Contains("progress") || n.Contains("healthbar") || n.Contains("staminabar")) return "Progress Bars";
            if (n.Contains("slot")) return "Slots";
            if (n.Contains("border") || n.Contains("frame")) return "Borders";
            if (n.Contains("background") || n == "bg") return "Backgrounds";
            if (n.Contains("overlay") || n.Contains("glow") || n.Contains("highlight")) return "Decorations";
            if (n.Contains("icon")) return "Icons";
            if (r.GetComponent<ScrollRect>() != null || n.Contains("panel")) return "Panels";
            return "Unclassified";
        }

        private static string Source(RectTransform r)
        {
            // Only direct custom components are evidence of ownership; a modded ancestor is not.
            foreach (var c in r.GetComponents<MonoBehaviour>())
            {
                if (c == null) continue;
                var assembly = c.GetType().Assembly;
                if (assembly == typeof(Plugin).Assembly) return "YAMM";
                foreach (var plugin in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
                    if (plugin.Instance != null && plugin.Instance.GetType().Assembly == assembly)
                        return Safe(plugin.Metadata.Name);
            }
            return "";
        }

        private static string Relative(string folder, string path) => Uri.UnescapeDataString(new Uri(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).MakeRelativeUri(new Uri(path)).ToString());
        private static string Label(string source, string name) => Safe((string.IsNullOrEmpty(source) ? "" : source + "_") + name);
        private static string DesignPath(RectTransform root, string title, string key, bool component, string state = null, string source = null)
        {
            string category = component ? Category(root) : "Menus";
            string folder = Path.Combine(DesignFolder, category);
            // Identity is the visual key, never the instance name or source.
            if (Directory.Exists(folder))
            {
                string existing = Directory.GetFiles(folder, "*_" + key.Substring(0, 24) + ".editorgui.json").FirstOrDefault();
                if (existing != null) return existing;
            }
            string name = component ? ComponentLabel(root) : title;
            return Path.Combine(folder, Label(source ?? Source(root), name) + "_" + key.Substring(0, 24) + ".editorgui.json");
        }

        private static string ComponentLabel(RectTransform root)
        {
            var selectable = root.GetComponent<Selectable>();
            var image = selectable != null ? selectable.targetGraphic as Image : root.GetComponent<Image>();
            return image != null && image.sprite != null ? image.sprite.name : Category(root).TrimEnd('s');
        }

        internal void Export(RectTransform root, string title, string folder, string fingerprint = null, bool component = false)
        {
            Canvas.ForceUpdateCanvases();
            IndexItemIcons();
            _root = root;
            _visibleOnly = fingerprint != null;
            _category = component ? Category(root) : "Menus";
            _source = fingerprint == null ? "YAMM" : Source(root);
            string key = fingerprint ?? Hash(title);
            string path = DesignPath(root, title, key, component, source: _source);
            _directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(_directory);
            if (_assets.Count == 0 && Directory.Exists(DesignFolder))
                foreach (string asset in Directory.GetFiles(DesignFolder, "*.png", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileNameWithoutExtension(asset);
                    string hash = name.Substring(name.LastIndexOf('_') + 1);
                    if (hash.Length == 64) _assets[hash] = asset;
                }
            _variants.Clear();
            if (component) ExportStates(root, title, key);
            WriteDesign(path, component ? ComponentLabel(root) : title, null);
            if (!component && fingerprint == null)
                foreach (var child in Components(root).ToArray())
                {
                    string childKey = Fingerprint(child, true);
                    if (!Exists(child, child.name, childKey, true))
                        new GalleryDesignExporter().Export(child, child.name, folder, childKey, true);
                }
        }

        private void WriteDesign(string path, string title, string state)
        {
            _elements = new List<Dictionary<string, object>>();
            _sprites.Clear();
            Walk(_root, null);
            float width = Mathf.Clamp(_root.rect.width, 1, 16384);
            float height = Mathf.Clamp(_root.rect.height, 1, 16384);
            if (state != null)
            {
                _variants.Add(new Dictionary<string, object> { ["state"] = state, ["elements"] = _elements });
                return;
            }
            if (_variants.Count > 0)
            {
                // Lienzo has no interaction-state document model. Arrange editable variants side by side.
                var combined = new List<Dictionary<string, object>>();
                var seen = new Dictionary<string, Dictionary<string, object>>();
                int column = 0;
                foreach (var variant in _variants)
                {
                    var layers = (List<Dictionary<string, object>>)variant["elements"];
                    string visual = Hash(Json(layers));
                    if (seen.TryGetValue(visual, out var label))
                    {
                        label["text"] = label["text"] + " / " + variant["state"];
                        continue;
                    }
                    float offset = column++ * (Mathf.Max(width, 180f) + 24f);
                    int group = combined.Count + 1;
                    var heading = new Dictionary<string, object> { ["id"] = group, ["name"] = "State", ["kind"] = "Text", ["x"] = offset, ["y"] = 0, ["w"] = Mathf.Max(width, 180f), ["h"] = 24, ["text"] = variant["state"], ["font_size"] = 16, ["text_color"] = new[] {255,255,255,255} };
                    combined.Add(heading);
                    seen[visual] = heading;
                    int start = combined.Count;
                    foreach (var layer in layers)
                    {
                        layer["id"] = (int)layer["id"] + start;
                        if (layer["parent"] != null) layer["parent"] = (int)layer["parent"] + start;
                        layer["x"] = Convert.ToSingle(layer["x"]) + offset;
                        layer["y"] = Convert.ToSingle(layer["y"]) + 32f;
                        combined.Add(layer);
                    }
                }
                _elements = combined;
                width = Mathf.Min(16384, column * (Mathf.Max(width, 180f) + 24f));
                height = Mathf.Min(16384, height + 32f);
            }
            var doc = new Dictionary<string, object> {
                ["title"] = title, ["width"] = width, ["height"] = height, ["background"] = new[] {0,0,0,0},
                ["elements"] = _elements, ["next_id"] = _elements.Count + 1
            };
            bool first = !File.Exists(path);
            File.WriteAllText(path, Json(doc), new UTF8Encoding(false));
            var entry = new Dictionary<string, object> { ["design"] = Relative(DesignFolder,path), ["source"] = string.IsNullOrEmpty(_source) ? "Unidentified or vanilla" : _source, ["category"] = _category, ["root"] = _root.name, ["state"] = state ?? "Captured", ["assets"] = _elements.Where(e => e.ContainsKey("image")).Select(e => e["image"]).Distinct().ToArray() };
            // Append one record for each newly exported design.
            string metadata = Path.Combine(DesignFolder, "manifest.jsonl");
            string record = Json(entry);
            if (first) File.AppendAllText(metadata, record + Environment.NewLine, new UTF8Encoding(false));
            Plugin.Log.LogInfo("Exported " + Path.GetFileName(path));
        }

        private void ExportStates(RectTransform root, string title, string key)
        {
            var control = root.GetComponent<Selectable>();
            if (control == null || control.targetGraphic == null) return;
            if ((control is Dropdown || control is TMP_Dropdown) && Prompts.Add(key + ":dropdown"))
                Plugin.Log.LogInfo("UI capture: open " + title + " normally to capture its expanded menu.");
            _stateTarget = control.targetGraphic;
            try
            {
                if (control.transition == Selectable.Transition.ColorTint)
                {
                    var c = control.colors;
                    var states = new[] { "Default", "Hover", "Pressed", "Selected", "Disabled" };
                    var colors = new[] { c.normalColor, c.highlightedColor, c.pressedColor, c.selectedColor, c.disabledColor };
                    for (int i = 0; i < states.Length; i++)
                    {
                        _stateColor = _stateTarget.color * colors[i] * c.colorMultiplier;
                        WriteDesign(null, title, states[i]);
                    }
                }
                else if (control.transition == Selectable.Transition.SpriteSwap && _stateTarget is Image image)
                {
                    var sprites = control.spriteState;
                    var states = new[] { "Default", "Hover", "Pressed", "Selected", "Disabled" };
                    var variants = new[] { image.sprite, sprites.highlightedSprite, sprites.pressedSprite, sprites.selectedSprite, sprites.disabledSprite };
                    for (int i = 0; i < states.Length; i++)
                    {
                        _stateSprite = variants[i] != null ? variants[i] : image.sprite;
                        WriteDesign(null, title, states[i]);
                    }
                }
                else if (Prompts.Add(key))
                    Plugin.Log.LogInfo("UI capture: hover/select " + title + " normally to capture custom visual states.");
            }
            finally { _stateTarget = null; _stateColor = null; _stateSprite = null; }
        }

        internal bool Exists(RectTransform root, string title, string key, bool component) => File.Exists(DesignPath(root,title,key,component));

        internal static bool Visible(RectTransform rect)
        {
            if (!rect.gameObject.activeInHierarchy) return false;
            foreach (var group in rect.GetComponentsInParent<CanvasGroup>())
            {
                if (group.alpha <= .01f) return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        private static string Role(string name) => Regex.Replace(name.Replace("(Clone)", ""), @"\d+", "#").Trim();
        private static int Quant(float value) => Mathf.RoundToInt(value / 4f);
        private static readonly HashSet<Sprite> ItemIcons = new HashSet<Sprite>();
        private static ObjectDB _iconDatabase;
        private static bool _iconsIndexed;
        private static float _nextIconRefresh;

        internal static void IndexItemIcons()
        {
            if (_iconsIndexed && _iconDatabase == ObjectDB.instance && Time.realtimeSinceStartup < _nextIconRefresh) return;
            _iconDatabase = ObjectDB.instance;
            _iconsIndexed = true;
            _nextIconRefresh = Time.realtimeSinceStartup + 30f;
            ItemIcons.Clear();
            foreach (var drop in Resources.FindObjectsOfTypeAll<ItemDrop>())
            {
                var icons = drop.m_itemData?.m_shared?.m_icons;
                if (icons == null) continue;
                foreach (var icon in icons)
                    if (icon != null) ItemIcons.Add(icon);
            }
        }

        private static bool ContentGraphic(Graphic graphic)
        {
            if (!(graphic is Image image)) return false;
            var sprite = image.overrideSprite != null ? image.overrideSprite : image.sprite;
            if (sprite == null) return false;
            if (ItemIcons.Contains(sprite)) return true;
            string name = image.name.ToLowerInvariant();
            if (name != "icon" && !name.Contains("itemicon") && !name.Contains("item_icon")) return false;
            for (Transform t = image.transform; t != null; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("inventory") || n.Contains("item") || n.Contains("recipe") || n.Contains("craft") || n.Contains("bounty")) return true;
            }
            return false;
        }

        private static string SpriteKey(Image image)
        {
            var sprite = image.overrideSprite != null ? image.overrideSprite : image.sprite;
            if (sprite == null || sprite.texture == null) return "";
            return sprite.texture.name + ":" + sprite.name + ":" + sprite.rect.ToString();
        }

        // Ignore changing labels and values, normalise geometry, collapse repeated sibling templates.
        internal static string Fingerprint(RectTransform rect, bool component = false)
        {
            var b = new StringBuilder();
            if (!component) b.Append(Role(rect.name)).Append('|').Append(Quant(rect.rect.width)).Append('|').Append(Quant(rect.rect.height));
            else b.Append(Category(rect));
            var control = rect.GetComponent<Selectable>();
            if (control != null)
            {
                b.Append('|').Append(control.GetType().Name).Append('|').Append(control.transition);
                if (control.transition == Selectable.Transition.SpriteSwap)
                {
                    var states = control.spriteState;
                    foreach (var sprite in new[] {states.highlightedSprite, states.pressedSprite, states.selectedSprite, states.disabledSprite})
                        b.Append('|').Append(sprite == null ? "" : sprite.name + ":" + sprite.rect.ToString());
                }
            }
            var graphic = rect.GetComponent<Graphic>();
            if (graphic != null && graphic.enabled)
            {
                b.Append('|').Append(graphic.GetType().Name);
                if (ContentGraphic(graphic)) b.Append("|item-content");
                else
                {
                    // Selectable target colours can change with hover/press; use the configured palette instead.
                    var selectable = rect.GetComponentInParent<Selectable>();
                    if (selectable != null && selectable.targetGraphic == graphic && selectable.transition == Selectable.Transition.ColorTint)
                        b.Append('|').Append(Json(Rgba(selectable.colors.normalColor))).Append('|').Append(Json(Rgba(selectable.colors.highlightedColor))).Append('|').Append(Json(Rgba(selectable.colors.pressedColor))).Append('|').Append(Json(Rgba(selectable.colors.selectedColor))).Append('|').Append(Json(Rgba(selectable.colors.disabledColor))).Append('|').Append(selectable.colors.colorMultiplier);
                    else b.Append('|').Append(Json(Rgba(graphic.color)));
                    if (graphic is Image image) b.Append('|').Append(image.type).Append('|').Append(selectable != null && selectable.targetGraphic == graphic && selectable.transition == Selectable.Transition.SpriteSwap && image.sprite != null ? image.sprite.name : SpriteKey(image));
                    if (graphic is TMP_Text tmp) b.Append('|').Append(tmp.font == null ? "" : tmp.font.name).Append('|').Append(Quant(tmp.fontSize)).Append('|').Append(tmp.alignment).Append('|').Append(tmp.fontStyle);
                    if (graphic is UnityEngine.UI.Text text) b.Append('|').Append(text.font == null ? "" : text.font.name).Append('|').Append(Quant(text.fontSize)).Append('|').Append(text.alignment).Append('|').Append(text.fontStyle);
                }
            }
            foreach (var uiComponent in rect.GetComponents<Component>())
                if (uiComponent is Selectable || uiComponent is LayoutGroup || uiComponent is ScrollRect || uiComponent is Mask || uiComponent is RectMask2D)
                    b.Append('|').Append(uiComponent.GetType().Name);
            var children = new HashSet<string>();
            foreach (Transform child in rect)
            {
                if (!(child is RectTransform r) || (!Visible(r) && !(component && IsOverlay(r)))) continue;
                var childGraphic = r.GetComponent<Graphic>();
                if (component && childGraphic != null && ContentGraphic(childGraphic)) continue;
                string key = Fingerprint(r, component);
                if (children.Add(key))
                {
                    b.Append('|').Append(key);
                    if (!component) b.Append('@').Append(Quant(r.anchoredPosition.x)).Append(',').Append(Quant(r.anchoredPosition.y));
                }
            }
            return Hash(b.ToString());
        }

        internal static IEnumerable<RectTransform> Roots(RectTransform rect)
        {
            if (!Visible(rect) || rect.rect.width < 1 || rect.rect.height < 1) yield break;
            // Canvas wrappers often contain multiple independently opened windows.
            if (rect.GetComponent<Selectable>() != null) yield break;
            int graphics = rect.GetComponentsInChildren<Graphic>(false).Count(g => g.enabled && Visible(g.rectTransform));
            if (graphics >= 4 && (rect.GetComponent<ScrollRect>() != null || rect.GetComponent<LayoutGroup>() != null || rect.GetComponent<Image>() != null || rect.GetComponent<Canvas>() != null))
            {
                yield return rect;
                yield break;
            }
            foreach (Transform child in rect)
                if (child is RectTransform r)
                    foreach (var root in Roots(r)) yield return root;
        }

        internal static IEnumerable<RectTransform> Components(RectTransform rect)
        {
            foreach (Transform child in rect)
            {
                if (!(child is RectTransform r) || !Visible(r)) continue;
                if (r.GetComponent<Selectable>() != null)
                {
                    yield return r;
                    continue; // overlays and labels belong to the control, not independent designs
                }
                if (r.GetComponent<ScrollRect>() != null || (r.GetComponent<Image>() != null && new[] {"Panels", "Slots", "Tooltips", "Progress Bars"}.Contains(Category(r)) && !ContentGraphic(r.GetComponent<Graphic>())))
                    yield return r;
                foreach (var nested in Components(r)) yield return nested;
            }
        }

        private static bool IsOverlay(RectTransform r)
        {
            string n = r.name.ToLowerInvariant();
            return r.GetComponent<Graphic>() != null && (n.Contains("overlay") || n.Contains("highlight") || n.Contains("glow") || n.Contains("hover") || n.Contains("pressed") || n.Contains("selected"));
        }

        private void Walk(RectTransform rect, int? parent)
        {
            // Use resolved geometry in root-local units. Lienzo positions are page-absolute.
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            for (int i = 0; i < 4; i++) corners[i] = _root.InverseTransformPoint(corners[i]);
            Vector3 center = (corners[0] + corners[2]) * .5f;
            Vector3 edge = corners[3] - corners[0];
            float width = edge.magnitude, height = (corners[1] - corners[0]).magnitude;
            int id = _elements.Count + 1;
            var e = new Dictionary<string, object> {
                ["id"] = id, ["name"] = rect.name, ["kind"] = "Empty", ["parent"] = parent,
                ["x"] = center.x - _root.rect.xMin - width * .5f,
                ["y"] = _root.rect.yMax - center.y - height * .5f,
                ["w"] = width, ["h"] = height,
                ["rot"] = -Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg,
                ["anchor_min"] = Pair(rect.anchorMin), ["anchor_max"] = Pair(rect.anchorMax), ["pivot"] = Pair(rect.pivot),
                ["visible"] = rect.gameObject.activeSelf && (!_visibleOnly || Visible(rect)), ["fill"] = new[] {0,0,0,0}, ["raycast"] = false
            };
            if (parent == null) { e["anchor_min"] = e["anchor_max"] = new[] {.5f,.5f}; e["rot"] = 0f; }
            _elements.Add(e);
            var group = rect.GetComponent<CanvasGroup>();
            if (group != null) e["opacity"] = group.alpha;
            if (rect.GetComponent<RectMask2D>() != null || rect.GetComponent<Mask>() != null) e["mask"] = true;
            var graphic = rect.GetComponent<Graphic>();
            if (graphic != null)
            {
                e["raycast"] = graphic.raycastTarget;
                _assetOwner = rect;
                e["fill"] = Rgba(graphic == _stateTarget && _stateColor.HasValue ? _stateColor.Value : graphic.color);
                if (!graphic.enabled)
                {
                    e["kind"] = "Empty";
                    e["fill"] = new[] {0,0,0,0};
                }
                else if (graphic is TMP_Text tmp)
                {
                    string align = tmp.alignment.ToString();
                    Text(e, tmp.text, tmp.fontSize, tmp.color, tmp.font != null ? tmp.font.name : "",
                        (tmp.fontStyle & FontStyles.Bold) != 0, (tmp.fontStyle & FontStyles.Italic) != 0,
                        align.Contains("Left") ? 0 : align.Contains("Right") ? 2 : 1,
                        align.StartsWith("Top") ? 0 : align.StartsWith("Bottom") ? 2 : 1);
                    e["underline"] = (tmp.fontStyle & FontStyles.Underline) != 0;
                }
                else if (graphic is UnityEngine.UI.Text text)
                {
                    Text(e, text.text, text.fontSize, text.color, text.font != null ? text.font.name : "",
                        text.fontStyle == FontStyle.Bold || text.fontStyle == FontStyle.BoldAndItalic,
                        text.fontStyle == FontStyle.Italic || text.fontStyle == FontStyle.BoldAndItalic,
                        (int)text.alignment % 3, (int)text.alignment / 3);
                }
                else if (graphic is Image image)
                {
                    e["kind"] = "Panel";
                    Sprite sprite = graphic == _stateTarget && _stateSprite != null ? _stateSprite : (image.overrideSprite != null ? image.overrideSprite : image.sprite);
                    if (sprite != null)
                    {
                        try {
                            e["image"] = SpriteFile(sprite);
                            e["kind"] = "Image";
                            e["image_mode"] = image.type.ToString();
                            e["preserve_aspect"] = image.preserveAspect;
                            e["ppu"] = sprite.pixelsPerUnit;
                            if (image.type == Image.Type.Sliced || image.type == Image.Type.Tiled)
                                e["slice"] = new[] {sprite.border.x,sprite.border.y,sprite.border.z,sprite.border.w};
                            if (image.type == Image.Type.Filled) Plugin.Log.LogWarning("Fill amount not represented: " + rect.name);
                        } catch (Exception ex) { Plugin.Log.LogWarning("Sprite fallback: " + rect.name + ": " + ex.Message); }
                    }
                }
                else if (graphic is RawImage raw && raw.texture != null)
                {
                    e["kind"] = "Image";
                    try { e["image"] = TextureFile(raw.texture, raw.uvRect); }
                    catch (Exception ex) { e["kind"] = "Panel"; Plugin.Log.LogWarning(ex.Message); }
                }
                else if (graphic.GetType().Name == "NativeRoundedSurface")
                {
                    e["kind"] = "Panel";
                    var radius = graphic.GetType().GetField("Radius", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (radius != null) e["radius"] = Mathf.Clamp((float)radius.GetValue(graphic), 0f, Mathf.Min(width, height) * .5f);
                }
                else
                {
                    try { e["image"] = MeshFile(graphic); e["kind"] = "Image"; e["fill"] = new[] {255,255,255,255}; }
                    catch (Exception ex) { Plugin.Log.LogWarning("Unsupported graphic " + graphic.GetType().Name + ": " + ex.Message); }
                }
                if (!graphic.enabled) { e["fill"] = new[] {0,0,0,0}; e["text_color"] = new[] {0,0,0,0}; e.Remove("image"); e["kind"] = "Empty"; }
                var shadow = rect.GetComponent<Shadow>();
                if (shadow != null && shadow.enabled) e["shadow"] = new Dictionary<string, object> {
                    ["on"] = true, ["color"] = Rgba(shadow.effectColor), ["offset"] = Pair(shadow.effectDistance)
                };
            }
            // Preserve composed controls as their existing visual children, not synthetic widgets.
            var selectable = rect.GetComponent<Selectable>();
            if (selectable != null) e["interactable"] = selectable.interactable;
            foreach (Transform child in rect)
                if (child is RectTransform childRect && (!_visibleOnly || Visible(childRect) || IsOverlay(childRect))) Walk(childRect, id);
        }

        private static void Text(Dictionary<string, object> e, string text, float size, Color color, string font, bool bold, bool italic, int align, int valign)
        {
            e["kind"] = "Text"; e["text"] = text; e["font_size"] = Mathf.Clamp(size, 1, 1000);
            e["text_color"] = Rgba(color); e["font"] = font; e["bold"] = bold; e["italic"] = italic;
            e["align"] = align; e["valign"] = valign; e["fill"] = new[] {0,0,0,0};
        }

        private string SpriteFile(Sprite sprite)
        {
            if (_sprites.TryGetValue(sprite, out string path)) return path;
            if (sprite.packed && sprite.packingRotation != SpritePackingRotation.None)
                throw new NotSupportedException("Rotated atlas sprite");
            Rect r = sprite.textureRect;
            var uv = new Rect(r.x / sprite.texture.width, r.y / sprite.texture.height, r.width / sprite.texture.width, r.height / sprite.texture.height);
            path = TextureFile(sprite.texture, uv, sprite);
            _sprites.Add(sprite, path);
            return path;
        }

        private string TextureFile(Texture texture, Rect uv, Sprite sprite = null)
        {
            int w = Mathf.Clamp(Mathf.RoundToInt(texture.width * Mathf.Abs(uv.width)), 1, 4096);
            int h = Mathf.Clamp(Mathf.RoundToInt(texture.height * Mathf.Abs(uv.height)), 1, 4096);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try {
                UnityEngine.Graphics.Blit(texture, rt, uv.size, uv.position);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0); copy.Apply();
                return Save(copy, sprite != null ? sprite.name : texture.name, sprite != null && (ItemIcons.Contains(sprite) || ContentGraphic(_assetOwner.GetComponent<Graphic>())));
            } finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); Object.Destroy(copy); }
        }

        // Rasterize custom vertex-coloured UI shapes, preserving them as separate editable image layers.
        private string MeshFile(Graphic graphic)
        {
            var method = graphic.GetType().GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] {typeof(VertexHelper)}, null);
            if (method == null) throw new NotSupportedException("No vertex helper mesh");
            var mesh = new Mesh();
            Texture2D texture = null;
            try {
                using (var helper = new VertexHelper()) { method.Invoke(graphic, new object[] {helper}); helper.FillMesh(mesh); }
                var vertices = mesh.vertices; var colors = mesh.colors32; var triangles = mesh.triangles;
                Rect r = graphic.rectTransform.rect;
                int w = Mathf.Clamp(Mathf.CeilToInt(r.width * 2), 1, 2048), h = Mathf.Clamp(Mathf.CeilToInt(r.height * 2), 1, 2048);
                var pixels = new Color32[w * h];
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int ia = triangles[i], ib = triangles[i+1], ic = triangles[i+2];
                    Vector2 a = Pixel(vertices[ia], r, w, h), b = Pixel(vertices[ib], r, w, h), c = Pixel(vertices[ic], r, w, h);
                    float area = Cross(b-a,c-a); if (Mathf.Abs(area) < .00001f) continue;
                    int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x)),0,w-1), maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x,b.x,c.x)),0,w-1);
                    int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y,b.y,c.y)),0,h-1), maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y,b.y,c.y)),0,h-1);
                    for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++) {
                        var p = new Vector2(x+.5f,y+.5f); float u = Cross(b-p,c-p)/area, v = Cross(c-p,a-p)/area, t = 1-u-v;
                        if (u < 0 || v < 0 || t < 0) continue;
                        Color src = colors.Length == vertices.Length ? (Color)colors[ia]*u+(Color)colors[ib]*v+(Color)colors[ic]*t : graphic.color;
                        Color dst = pixels[y*w+x]; float alpha = src.a+dst.a*(1-src.a);
                        if (alpha > 0) { Color result = (src*src.a+dst*dst.a*(1-src.a))/alpha; result.a=alpha; pixels[y*w+x]=result; }
                    }
                }
                texture = new Texture2D(w,h,TextureFormat.RGBA32,false); texture.SetPixels32(pixels); texture.Apply(); return Save(texture);
            } finally { Object.Destroy(mesh); if (texture != null) Object.Destroy(texture); }
        }
        private static Vector2 Pixel(Vector3 p, Rect r, int w, int h) => new Vector2((p.x-r.xMin)/Mathf.Max(r.width,.001f)*w,(p.y-r.yMin)/Mathf.Max(r.height,.001f)*h);
        private static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;
        private string Save(Texture2D texture, string name = null, bool item = false)
        {
            byte[] png = texture.EncodeToPNG();
            string hash = Hash(png);
            if (!_assets.TryGetValue(hash, out string path) || !File.Exists(path))
            {
                string category = item ? Path.Combine("Icons", "Items") : Category(_assetOwner);
                if (category == "Unclassified")
                    for (Transform t = _assetOwner.parent; t is RectTransform r; t = t.parent)
                    {
                        string role = Category(r);
                        if (role != "Unclassified") { category = role; break; }
                    }
                string source = _assetOwner.GetComponent<Image>() != null ? "" : Source(_assetOwner);
                path = Path.Combine(DesignFolder, category, Label(source, name ?? _assetOwner.name) + "_" + hash + ".png");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (!File.Exists(path)) File.WriteAllBytes(path, png);
                _assets[hash] = path;
            }
            return Relative(_directory, path);
        }
        private static int[] Rgba(Color color) { Color32 c = color; return new[] {(int)c.r,c.g,c.b,c.a}; }
        private static float[] Pair(Vector2 v) => new[] {v.x,v.y};
        private static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).Take(70)).TrimEnd('.', ' ');
        private static string Json(object value)
        {
            if (value == null) return "null";
            if (value is string s) { var b = new StringBuilder("\""); foreach (char c in s) { if (c == '\\' || c == '"') b.Append('\\').Append(c); else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); } return b.Append('"').ToString(); }
            if (value is bool flag) return flag ? "true" : "false";
            if (value is IDictionary map) { var parts = new List<string>(); foreach (DictionaryEntry item in map) parts.Add(Json(item.Key)+":"+Json(item.Value)); return "{"+string.Join(",",parts)+"}"; }
            if (value is IEnumerable list) { var parts = new List<string>(); foreach (object item in list) parts.Add(Json(item)); return "["+string.Join(",",parts)+"]"; }
            if (value is float f && (float.IsNaN(f) || float.IsInfinity(f))) return "0";
            return Convert.ToString(value,CultureInfo.InvariantCulture);
        }
    }
    public partial class Plugin
    {
        private Coroutine _uiCapture;
        private void CaptureUiCommand(Terminal.ConsoleEventArgs args)
        {
            bool stop = args.Length == 2 && string.Equals(args[1], "stop", StringComparison.OrdinalIgnoreCase);
            if (args.Length != 1 && !stop)
            {
                args.Context.AddString("Usage: yamm_ui_capture [stop]");
                return;
            }
            if (_uiCapture != null || stop)
            {
                if (_uiCapture != null) StopCoroutine(_uiCapture);
                _uiCapture = null;
                args.Context.AddString("UI capture stopped.");
                return;
            }
            _uiCapture = StartCoroutine(CaptureUi());
            args.Context.AddString("Close the console to start continuous UI capture. Run yamm_ui_capture again to stop.");
        }

        private IEnumerator CaptureUi()
        {
            while ((global::Console.instance != null && global::Console.IsVisible())) yield return null;
            string folder = GalleryDesignExporter.DesignFolder;
            var exporter = new GalleryDesignExporter();
            var previous = new HashSet<string>();
            var seen = new HashSet<string>();
            while (true)
            {
                if (!(global::Console.instance != null && global::Console.IsVisible()))
                {
                    Canvas.ForceUpdateCanvases();
                    GalleryDesignExporter.IndexItemIcons();
                    var current = new HashSet<string>();
                    var candidates = new List<KeyValuePair<string, RectTransform>>();
                    var componentKeys = new HashSet<string>();
                    foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    {
                        if (!canvas.isActiveAndEnabled || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
                        foreach (Transform child in canvas.transform)
                        {
                            if (!(child is RectTransform rect)) continue;
                            foreach (var root in GalleryDesignExporter.Roots(rect))
                            {
                                string key = GalleryDesignExporter.Fingerprint(root);
                                current.Add(key);
                                if (!previous.Contains(key) || seen.Contains(key)) continue;
                                foreach (var component in GalleryDesignExporter.Components(root).Concat(root.GetComponent<Selectable>() != null ? new[] {root} : new RectTransform[0]))
                                {
                                    string componentKey = "component:" + GalleryDesignExporter.Fingerprint(component, true);
                                    componentKeys.Add(componentKey);
                                    candidates.Add(new KeyValuePair<string, RectTransform>(componentKey, component));
                                }
                                candidates.Add(new KeyValuePair<string, RectTransform>(key, root));
                            }
                        }
                    }
                    foreach (var candidate in candidates)
                    {
                        if ((global::Console.instance != null && global::Console.IsVisible())) break;
                        if (seen.Contains(candidate.Key) || candidate.Value == null || !GalleryDesignExporter.Visible(candidate.Value)) continue;
                        bool exported = false;
                        try
                        {
                            bool component = componentKeys.Contains(candidate.Key);
                            string key = component ? candidate.Key.Substring(10) : candidate.Key;
                            if (GalleryDesignExporter.Fingerprint(candidate.Value, component) != key) continue;
                            exported = SaveCapture(exporter, candidate.Value, key, folder, component);
                            seen.Add(candidate.Key);
                        }
                        catch (Exception ex) { Log.LogWarning("UI capture: " + ex.Message); }
                        if (exported) yield return null;
                    }
                    previous = current;
                }
                else previous.Clear();
                yield return new WaitForSecondsRealtime(.5f);
            }
        }

        private static bool SaveCapture(GalleryDesignExporter exporter, RectTransform root, string key, string folder, bool component)
        {
            if (exporter.Exists(root, root.name, key, component)) return false;
            exporter.Export(root, root.name, folder, key, component);
            return true;
        }
    }

}
