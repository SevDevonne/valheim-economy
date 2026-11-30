using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static readonly string[] GalleryScreenshotNames = {
            "Commission_Incomplete", "Commission_Complete", "Trade", "Purchase",
            "Development_Locked", "Development_Materials", "Upgrade", "Construction",
            "Fully_Developed", "Leaderboard_Overview", "Leaderboard_Commodities", "Contract_Updated",
            "Development_Ready", "Grand_Commission", "Development_Tier_VII", "Commission_Materials",
            "Mail_Box", "Mail_Selection", "Mail_Purchase", "Mail_Bounty", "Mail_Contributions", "Mail_Received"
        };

        // Capture the rendered wood panel, not the entire game viewport.
        private RectInt GalleryCaptureBounds()
        {
            RectTransform panel = IsMailbox && _nativeBody != null
                ? _nativeBody.transform.Find("Economy_Modal")?.GetComponent<RectTransform>()
                : _nativeRoot == null ? null : _nativeRoot.GetComponent<RectTransform>();
            if (panel == null || !panel.gameObject.activeInHierarchy)
                throw Errors.Operation(Failure.GalleryNotVisible);

            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Canvas rootCanvas = canvas == null ? null : canvas.rootCanvas;
            Camera camera = rootCanvas == null || rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : rootCanvas.worldCamera;
            if (rootCanvas != null && rootCanvas.renderMode == RenderMode.WorldSpace && camera == null)
                camera = Camera.main;

            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            // Preserve a narrow margin around the wood panel and clip to the framebuffer.
            const int padding = 12;
            int left = Mathf.Clamp(Mathf.FloorToInt(min.x) - padding, 0, Screen.width);
            int bottom = Mathf.Clamp(Mathf.FloorToInt(min.y) - padding, 0, Screen.height);
            int right = Mathf.Clamp(Mathf.CeilToInt(max.x) + padding, 0, Screen.width);
            int top = Mathf.Clamp(Mathf.CeilToInt(max.y) + padding, 0, Screen.height);
            if (right <= left || top <= bottom)
                throw Errors.Operation(Failure.GalleryOutsideScreen);
            return new RectInt(left, bottom, right - left, top - bottom);
        }

        private IEnumerator ExportGalleryScreenshots(int generation)
        {
            string folder = Path.Combine(BepInEx.Paths.ConfigPath, "ValeriusEconomy", "UI Gallery",
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            bool created = false;
            try
            {
                Directory.CreateDirectory(folder);
                created = true;
            }
            catch (Exception ex) { Log.LogError(Diagnostics.Message(Diagnostic.GalleryExportFailed, ex)); }
            if (!created)
            {
                CloseGallery();
                yield break;
            }
            for (int page = 0; page < GalleryPageCount; page++)
            {
                if (!GalleryActive || generation != _galleryExportGeneration)
                    yield break;
                ShowGalleryPage(page);
                // Allow Update to rebuild the actual menu and the canvas to render it.
                yield return null;
                yield return new WaitForEndOfFrame();
                yield return null;
                yield return new WaitForEndOfFrame();
                while (GalleryActive && generation == _galleryExportGeneration && global::Console.IsVisible())
                {
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                if (!GalleryActive || generation != _galleryExportGeneration)
                    yield break;
                bool captured = false;
                Texture2D image = null;
                try
                {
                    RectInt bounds = GalleryCaptureBounds();
                    image = new Texture2D(bounds.width, bounds.height, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(bounds.x, bounds.y, bounds.width, bounds.height), 0, 0);
                    image.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(folder, (page + 1).ToString("00") + "_" + GalleryScreenshotNames[page] + ".jpg"), image.EncodeToJPG(88));
                    captured = true;
                }
                catch (Exception ex) { Log.LogError(Diagnostics.Message(Diagnostic.GalleryScreenshotFailed, ex)); }
                finally { if (image != null) Destroy(image); }
                if (!captured)
                {
                    CloseGallery();
                    yield break;
                }
            }
            string message = "Gallery screenshots saved to " + folder;
            Log.LogInfo(message);
            global::Console.instance?.AddString(message);
            CloseGallery();
        }

    }
}
