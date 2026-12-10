using System;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal sealed class NativeSortTriangle : MaskableGraphic
    {
        internal bool Ascending;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float edge = Ascending ? rect.yMin : rect.yMax;
            float tip = Ascending ? rect.yMax : rect.yMin;
            mesh.AddVert(new Vector2(rect.xMin, edge), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, edge), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.center.x, tip), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
        }
    }
}
