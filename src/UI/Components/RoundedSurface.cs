using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        private static NativeRoundedSurface NativeRounded(Transform parent, Rect rect, Color color)
        {
            var surface = AddContainer(parent, rect, false).AddComponent<NativeRoundedSurface>();
            surface.color = color;
            surface.raycastTarget = false;
            return surface;
        }
    }

    internal sealed class NativeRoundedSurface : MaskableGraphic
    {
        internal float Radius = 4f;
        internal float Feather;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            float radius = Mathf.Clamp(Radius, 0f, Mathf.Min(rect.width, rect.height) * .5f);
            float feather = Mathf.Clamp(Feather, 0f, radius);
            mesh.AddVert(rect.center, color, Vector2.zero);
            const int steps = 6;
            const int count = 4 * (steps + 1);
            AddRing(mesh, rect, radius, radius - feather, color);
            for (int i = 0; i < count; i++)
            {
                mesh.AddTriangle(0, 1 + i, 1 + (i + 1) % count);
            }

            if (feather <= 0f)
            {
                return;
            }

            Color transparent = color;
            transparent.a = 0f;
            AddRing(mesh, rect, radius, radius, transparent);
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                mesh.AddTriangle(1 + i, 1 + count + i, 1 + count + next);
                mesh.AddTriangle(1 + i, 1 + count + next, 1 + next);
            }
        }

        private static void AddRing(VertexHelper mesh, Rect rect, float radius, float ringRadius, Color tint)
        {
            const int steps = 6;
            for (int corner = 0; corner < 4; corner++)
            {
                float x = corner < 2 ? rect.xMax - radius : rect.xMin + radius;
                float y = corner == 0 || corner == 3 ? rect.yMin + radius : rect.yMax - radius;
                for (int i = 0; i <= steps; i++)
                {
                    float angle = (-90f + corner * 90f + 90f * i / steps) * Mathf.Deg2Rad;
                    mesh.AddVert(new Vector2(x + Mathf.Cos(angle) * ringRadius, y + Mathf.Sin(angle) * ringRadius), tint, Vector2.zero);
                }
            }
        }
    }
}
