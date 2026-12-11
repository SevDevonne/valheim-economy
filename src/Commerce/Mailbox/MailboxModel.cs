using ValeriusLocationGenerator;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ValeriusYAMM
{
    internal static class MailboxModel
    {
        internal static bool Build(ZNetScene scene, GameObject root)
        {
            string directory = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "assets");
            string path = Blueprints.Resolve(directory, "Mailbox.blueprint");
            if (path == null)
            {
                Plugin.Log.LogError("Mailbox blueprint not found: " + Path.Combine(directory, "Mailbox.blueprint"));
                return false;
            }

            try
            {
                var pieces = Blueprints.Parse(path);
                var sources = scene.m_prefabs.Where(p => p != null)
                    .GroupBy(p => p.name).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                foreach (string name in pieces.Select(p => p.Prefab).Distinct())
                {

                    if (!sources.ContainsKey(name))
                    {

                        throw new InvalidOperationException("Missing mailbox building prefab: " + name);
                    }
                }

                // The sign supplies only the root Piece and ZNetView, not its appearance.

                for (int i = root.transform.childCount - 1; i >= 0; i--)
                {
                    Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                }

                foreach (Renderer renderer in root.GetComponents<Renderer>())
                {
                    Object.DestroyImmediate(renderer);
                }

                foreach (LODGroup group in root.GetComponents<LODGroup>())
                {
                    Object.DestroyImmediate(group);
                }

                foreach (Collider collider in root.GetComponents<Collider>())
                {
                    Object.DestroyImmediate(collider);
                }

                var model = new GameObject("MailboxModel");
                model.transform.SetParent(root.transform, false);
                // Keep native health, repair, weather and destruction, with one shared visual model.
                WearNTear wear = root.GetComponent<WearNTear>();
                if (wear != null)
                    wear.m_new = wear.m_worn = wear.m_broken = model;
                LODGroup reference = sources.TryGetValue(Prefabs.Workbench, out GameObject workbench)
                    ? workbench.GetComponentInChildren<LODGroup>(true) : null;
                LOD[] template = reference != null ? reference.GetLODs() : Array.Empty<LOD>();
                var levels = new List<Renderer>[Math.Max(1, template.Length)];
                for (int i = 0; i < levels.Length; i++)
                {
                    levels[i] = new List<Renderer>();
                }

                float perchHeight = float.NegativeInfinity;

                foreach (var piece in pieces)
                {
                    GameObject part = Object.Instantiate(sources[piece.Prefab], model.transform, false);
                    part.name = piece.Prefab;
                    part.transform.localPosition = piece.Position;
                    part.transform.localRotation = piece.Rotation;
                    part.transform.localScale = piece.Scale;

                    // Parts are static geometry, not separately placed or networked pieces.
                    foreach (MonoBehaviour component in part.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        Object.DestroyImmediate(component);
                    }

                    foreach (Rigidbody body in part.GetComponentsInChildren<Rigidbody>(true))
                    {
                        Object.DestroyImmediate(body);
                    }

                    LODGroup[] groups = part.GetComponentsInChildren<LODGroup>(true);
                    var grouped = new HashSet<Renderer>();
                    foreach (LODGroup group in groups)
                    {
                        LOD[] lods = group.GetLODs();
                        foreach (LOD lod in lods)
                        {

                            foreach (Renderer renderer in lod.renderers)
                            {

                                if (renderer != null)
                                {
                                    grouped.Add(renderer);
                                }
                            }
                        }

                        if (lods.Length > 0 && IsActiveBelow(group.transform, part.transform))
                        {

                            for (int i = 0; i < levels.Length; i++)
                            {
                                levels[i].AddRange(lods[Math.Min(i, lods.Length - 1)].renderers
                                    .OfType<MeshRenderer>().Where(r => IsActiveBelow(r.transform, part.transform)));
                            }
                        }

                        Object.DestroyImmediate(group);
                    }
                    foreach (MeshRenderer renderer in part.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (!grouped.Contains(renderer) && IsActiveBelow(renderer.transform, part.transform) && renderer.enabled)
                        {

                            foreach (var level in levels)
                            {
                                level.Add(renderer);
                            }
                        }
                    }
                    part.SetActive(true);

                    if (piece.Prefab == "darkwood_roof_top_67" && Mathf.Abs(piece.Position.x) < .2f)
                    {
                        foreach (MeshFilter filter in part.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (filter.sharedMesh == null || !levels[0].Contains(filter.GetComponent<MeshRenderer>()))
                            {
                                continue;
                            }

                            Bounds bounds = filter.sharedMesh.bounds;
                            for (int corner = 0; corner < 8; corner++)
                            {
                                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                                    (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                                perchHeight = Mathf.Max(perchHeight, root.transform.InverseTransformPoint(filter.transform.TransformPoint(point)).y);
                            }
                        }
                    }
                }

                if (float.IsNegativeInfinity(perchHeight))
                {

                    throw new InvalidOperationException("Mailbox roof ridge not found");
                }

                var perch = new GameObject("MuninPerch");
                perch.transform.SetParent(root.transform, false);
                perch.transform.localPosition = new Vector3(0f, perchHeight, 0f);

                var visible = new HashSet<Renderer>(levels.SelectMany(level => level));
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.enabled = visible.Contains(renderer);
                }

                if (template.Length > 0)
                {
                    var lods = new LOD[template.Length];
                    for (int i = 0; i < lods.Length; i++)
                    {
                        lods[i] = new LOD(template[i].screenRelativeTransitionHeight, levels[i].Distinct().ToArray())
                        {
                            fadeTransitionWidth = template[i].fadeTransitionWidth
                        };
                    }

                    LODGroup lodGroup = model.AddComponent<LODGroup>();
                    lodGroup.fadeMode = reference.fadeMode;
                    lodGroup.animateCrossFading = reference.animateCrossFading;
                    lodGroup.SetLODs(lods);
                    lodGroup.RecalculateBounds();
                }

                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Mailbox model could not be built: " + ex.Message);
                return false;
            }
        }

        private static bool IsActiveBelow(Transform current, Transform root)
        {
            while (current != root)
            {
                if (!current.gameObject.activeSelf)
                {

                    return false;
                }

                current = current.parent;
            }
            return true;
        }
    }
}
