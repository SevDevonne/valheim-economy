using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ValeriusYAMM
{
    internal sealed class GalleryDesignExporter
    {
        private string _directory;
        private string _source;
        private RectTransform _assetOwner;
        private Graphic _stateTarget;
        private readonly List<Dictionary<string, object>> _variants = new List<Dictionary<string, object>>();
        private Sprite _stateSprite;
        private Color? _stateColor;
        private static readonly Dictionary<string, string> _assets = new Dictionary<string, string>();
        private static readonly HashSet<string> Prompts = new HashSet<string>();
        private RectTransform _root;
        private readonly List<Dictionary<string, object>> _unity = new List<Dictionary<string, object>>();
        private readonly Dictionary<Transform, int> _ids = new Dictionary<Transform, int>();
        private List<Dictionary<string, object>> _elements;
        private readonly Dictionary<Sprite, string> _sprites = new Dictionary<Sprite, string>();
        internal static string DesignFolder => Path.Combine(BepInEx.Paths.ConfigPath, "ValeriusYAMM", "UI Gallery", "Inspected Designs");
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
        internal void Export(RectTransform root, string title, string folder)
        {
            ExportHierarchy(root, title, "YAMM", false);
        }

        internal void ExportHierarchy(RectTransform root, string title, string category, bool manual)
        {
            Canvas.ForceUpdateCanvases();
            IndexItemIcons();
            _root = root;
            _source = manual ? Source(root) : "YAMM";
            _directory = Path.Combine(DesignFolder, category);
            Directory.CreateDirectory(_directory);
            if (_assets.Count == 0)
                foreach (string asset in Directory.GetFiles(DesignFolder, "*.png", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileNameWithoutExtension(asset);
                    string hash = name.Substring(name.LastIndexOf('_') + 1);
                    if (hash.Length == 64) _assets[hash] = asset;
                }
            string stem = Label(_source, title);
            if (string.IsNullOrWhiteSpace(stem)) stem = "UI";
            string path = Path.Combine(_directory, stem + ".editorgui.json");
            // Manual captures never overwrite an earlier variant of the same menu.
            if (manual)
                for (int i = 2; File.Exists(path); i++)
                    path = Path.Combine(_directory, stem + "_" + i + ".editorgui.json");
            _variants.Clear();
            _unity.Clear();
            _ids.Clear();
            WriteDesign(path, title, null);
            ExportUnity(path);
            if (manual && root.GetComponent<Selectable>() != null)
            {
                ExportStates(root, title, Hash(path));
                if (_variants.Count > 0)
                    WriteDesign(path.Replace(".editorgui.json", "_States.editorgui.json"), title + " States", null);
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
            File.WriteAllText(path, Json(doc), new UTF8Encoding(false));
            Plugin.Log.LogInfo("Exported " + Path.GetFileName(path));
        }

        private void ExportStates(RectTransform root, string title, string key)
        {
            var control = root.GetComponent<Selectable>();
            if (control == null || control.targetGraphic == null) return;
            if ((control is Dropdown || control is TMP_Dropdown) && Prompts.Add(key + ":dropdown"))
                Plugin.Log.LogInfo("UI inspector: open " + title + " normally to capture its expanded menu.");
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
                    Plugin.Log.LogInfo("UI inspector: hover/select " + title + " normally to capture custom visual states.");
            }
            finally { _stateTarget = null; _stateColor = null; _stateSprite = null; }
        }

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
                ["visible"] = rect.gameObject.activeSelf, ["fill"] = new[] {0,0,0,0}, ["raycast"] = false
            };
            if (parent == null) { e["anchor_min"] = e["anchor_max"] = new[] {.5f,.5f}; e["rot"] = 0f; }
            _elements.Add(e);
            _ids[rect] = id;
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
                if (child is RectTransform childRect) Walk(childRect, id);
        }

        private int? Id(Component component)
        {
            return component != null && _ids.TryGetValue(component.transform, out int id) ? (int?)id : null;
        }

        private string StateSprite(Sprite sprite, Graphic owner)
        {
            if (sprite == null || owner == null) return null;
            _assetOwner = owner.rectTransform;
            try { return SpriteFile(sprite); }
            catch (Exception ex) { Plugin.Log.LogWarning("State sprite: " + ex.Message); return null; }
        }

        private void ExportUnity(string path)
        {
            foreach (var entry in _ids.OrderBy(p => p.Value))
            {
                var r = (RectTransform)entry.Key;
                var node = new Dictionary<string, object> {
                    ["id"] = entry.Value, ["name"] = r.name, ["parent"] = Id(r.parent),
                    ["activeSelf"] = r.gameObject.activeSelf, ["anchorMin"] = Pair(r.anchorMin),
                    ["anchorMax"] = Pair(r.anchorMax), ["pivot"] = Pair(r.pivot),
                    ["anchoredPosition"] = Pair(r.anchoredPosition), ["sizeDelta"] = Pair(r.sizeDelta),
                    ["scale"] = new[] {r.localScale.x, r.localScale.y, r.localScale.z},
                    ["rotation"] = r.localEulerAngles.z,
                    ["components"] = r.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().FullName).ToArray()
                };
                var control = r.GetComponent<Selectable>();
                if (control != null)
                {
                    var c = control.colors;
                    var sprites = control.spriteState;
                    var target = control.targetGraphic;
                    var image = target as Image;
                    node["selectable"] = new Dictionary<string, object> {
                        ["type"] = control.GetType().FullName, ["interactable"] = control.interactable,
                        ["targetGraphic"] = Id(target), ["transition"] = control.transition.ToString(),
                        ["colors"] = new Dictionary<string, object> {
                            ["normal"] = Rgba(c.normalColor), ["hover"] = Rgba(c.highlightedColor),
                            ["pressed"] = Rgba(c.pressedColor), ["selected"] = Rgba(c.selectedColor),
                            ["disabled"] = Rgba(c.disabledColor), ["multiplier"] = c.colorMultiplier, ["fadeDuration"] = c.fadeDuration
                        },
                        ["sprites"] = new Dictionary<string, object> {
                            ["normal"] = StateSprite(image != null ? image.sprite : null, target),
                            ["hover"] = StateSprite(sprites.highlightedSprite, target), ["pressed"] = StateSprite(sprites.pressedSprite, target),
                            ["selected"] = StateSprite(sprites.selectedSprite, target), ["disabled"] = StateSprite(sprites.disabledSprite, target)
                        }
                    };
                }
                if (r.GetComponent<Slider>() is Slider slider)
                    node["slider"] = new Dictionary<string, object> {
                        ["fillRect"] = Id(slider.fillRect), ["handleRect"] = Id(slider.handleRect),
                        ["direction"] = slider.direction.ToString(), ["min"] = slider.minValue, ["max"] = slider.maxValue,
                        ["value"] = slider.value, ["wholeNumbers"] = slider.wholeNumbers
                    };
                if (r.GetComponent<Scrollbar>() is Scrollbar bar)
                    node["scrollbar"] = new Dictionary<string, object> {
                        ["handleRect"] = Id(bar.handleRect), ["direction"] = bar.direction.ToString(),
                        ["value"] = bar.value, ["size"] = bar.size, ["numberOfSteps"] = bar.numberOfSteps
                    };
                if (r.GetComponent<Toggle>() is Toggle toggle)
                    node["toggle"] = new Dictionary<string, object> { ["graphic"] = Id(toggle.graphic), ["isOn"] = toggle.isOn, ["group"] = Id(toggle.group) };
                if (r.GetComponent<Image>() is Image layer)
                    node["image"] = new Dictionary<string, object> {
                        ["enabled"] = layer.enabled, ["color"] = Rgba(layer.color), ["type"] = layer.type.ToString(),
                        ["fillAmount"] = layer.fillAmount, ["fillMethod"] = layer.fillMethod.ToString(), ["fillOrigin"] = layer.fillOrigin,
                        ["fillClockwise"] = layer.fillClockwise, ["fillCenter"] = layer.fillCenter,
                        ["sprite"] = StateSprite(layer.sprite, layer)
                    };
                _unity.Add(node);
            }
            File.WriteAllText(path.Replace(".editorgui.json", ".unity.json"), Json(new Dictionary<string, object> {
                ["design"] = Path.GetFileName(path), ["nodes"] = _unity
            }), new UTF8Encoding(false));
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
                string category = item ? Path.Combine("Icons", "Items") : "Assets";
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
        private Coroutine _uiInspector;
        private RectTransform _inspectLeaf, _inspectSelection;
        private bool _inspectLocked;
        private GameObject _inspectBlocker;

        private void InspectUiCommand(Terminal.ConsoleEventArgs args)
        {
            if (_uiInspector != null)
            {
                StopCoroutine(_uiInspector);
                StopInspector();
                args.Context.AddString("UI inspector stopped.");
                return;
            }
            _uiInspector = StartCoroutine(InspectUi());
            args.Context.AddString("Close console. Hover UI; wheel parent/child; click lock; F9 export; F8 exit.");
        }

        private void StopInspector()
        {
            if (_inspectBlocker != null) Destroy(_inspectBlocker);
            _inspectBlocker = null;
            _inspectSelection = _inspectLeaf = null;
            _inspectLocked = false;
            _uiInspector = null;
        }

        private IEnumerator InspectUi()
        {
            while (global::Console.instance != null && global::Console.IsVisible()) yield return null;
            // Catch pointer clicks/scroll on a transparent, topmost uGUI surface.
            _inspectBlocker = new GameObject("YAMM UI Inspector", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var canvas = _inspectBlocker.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var surface = new GameObject("Pointer Blocker", typeof(RectTransform), typeof(Image));
            surface.transform.SetParent(_inspectBlocker.transform, false);
            var surfaceRect = (RectTransform)surface.transform;
            surfaceRect.anchorMin = Vector2.zero;
            surfaceRect.anchorMax = Vector2.one;
            surfaceRect.offsetMin = surfaceRect.offsetMax = Vector2.zero;
            var blocker = surface.GetComponent<Image>();
            blocker.color = Color.clear;
            blocker.raycastTarget = true;
            var hits = new List<RaycastResult>();
            try
            {
                while (true)
                {
                    if (_inspectBlocker == null || Input.GetKeyDown(KeyCode.F8)) yield break;
                    bool console = global::Console.instance != null && global::Console.IsVisible();
                    blocker.raycastTarget = !console;
                    if (!console && Input.GetKeyDown(KeyCode.Escape)) yield break;
                    if (!console && EventSystem.current != null)
                    {
                        if (!_inspectLocked)
                        {
                            hits.Clear();
                            var pointer = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
                            EventSystem.current.RaycastAll(pointer, hits);
                            var hit = hits.FirstOrDefault(h => h.gameObject != null && !h.gameObject.transform.IsChildOf(_inspectBlocker.transform) && h.module is GraphicRaycaster);
                            var leaf = hit.gameObject != null ? hit.gameObject.transform as RectTransform : null;
                            if (leaf != _inspectLeaf)
                            {
                                _inspectLeaf = leaf;
                                _inspectSelection = leaf;
                                if (leaf != null)
                                {
                                    var selectable = leaf.GetComponentInParent<Selectable>();
                                    if (selectable != null) _inspectSelection = selectable.transform as RectTransform;
                                }
                            }
                        }
                        if (_inspectSelection != null)
                        {
                            float wheel = Input.mouseScrollDelta.y;
                            if (wheel > 0 && _inspectSelection.parent is RectTransform parent && parent.GetComponent<Canvas>() == null)
                                _inspectSelection = parent;
                            else if (wheel < 0 && _inspectLeaf != null && _inspectLeaf != _inspectSelection && _inspectLeaf.IsChildOf(_inspectSelection))
                            {
                                Transform child = _inspectLeaf;
                                while (child.parent != _inspectSelection) child = child.parent;
                                _inspectSelection = child as RectTransform;
                            }
                            if (Input.GetMouseButtonDown(0)) _inspectLocked = !_inspectLocked;
                            if (Input.GetKeyDown(KeyCode.F9))
                            {
                                try
                                {
                                    string category = GalleryDesignExporter.Category(_inspectSelection);
                                    if (category == "Unclassified") category = "Menus";
                                    new GalleryDesignExporter().ExportHierarchy(_inspectSelection, _inspectSelection.name, category, true);
                                }
                                catch (Exception ex) { Log.LogWarning("UI inspector export: " + ex); }
                            }
                        }
                        else _inspectLocked = false;
                    }
                    yield return null;
                }
            }
            finally { StopInspector(); }
        }

        private void OnGUI()
        {
            if (_uiInspector == null || _inspectBlocker == null || (global::Console.instance != null && global::Console.IsVisible())) return;
            var previous = GUI.color;
            try
            {
                GUI.color = Color.white;
                GUI.Box(new Rect(12, 12, 520, 28), "UI Inspector | Wheel: hierarchy | Click: lock | F9: export | F8: exit");
                var selected = _inspectSelection;
                if (selected == null) return;
                var canvas = selected.GetComponentInParent<Canvas>();
                if (canvas == null) return;
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var corners = new Vector3[4]; selected.GetWorldCorners(corners);
                var points = corners.Select(c => RectTransformUtility.WorldToScreenPoint(camera, c)).ToArray();
                float left = points.Min(p => p.x), right = points.Max(p => p.x);
                float top = Screen.height - points.Max(p => p.y), bottom = Screen.height - points.Min(p => p.y);
                GUI.color = _inspectLocked ? new Color(1f, .75f, .2f) : new Color(.25f, .8f, 1f);
                var white = Texture2D.whiteTexture;
                GUI.DrawTexture(new Rect(left, top, right-left, 2), white);
                GUI.DrawTexture(new Rect(left, bottom-2, right-left, 2), white);
                GUI.DrawTexture(new Rect(left, top, 2, bottom-top), white);
                GUI.DrawTexture(new Rect(right-2, top, 2, bottom-top), white);
                GUI.color = Color.white;
                string type = selected.GetComponent<Selectable>() is Selectable control ? control.GetType().Name : "Container";
                string label = selected.name + " | " + type + " | " + Mathf.RoundToInt(selected.rect.width) + " x " + Mathf.RoundToInt(selected.rect.height) + (_inspectLocked ? " | Locked" : "");
                GUI.Box(new Rect(Mathf.Clamp(left, 0, Mathf.Max(0,Screen.width-440)), Mathf.Clamp(top-28, 42, Mathf.Max(42,Screen.height-28)), 440, 26), label);
            }
            finally { GUI.color = previous; }
        }
    }
}
