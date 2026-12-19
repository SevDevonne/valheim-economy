using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ValeriusLocationGenerator;
using BlueprintPiece = ValeriusLocationGenerator.Blueprints.BlueprintPiece;
using System.Linq;

namespace ValeriusYAMM
{
    public sealed class MerchantStallController : MonoBehaviour
    {
        public string MerchantId;

        private GameObject _structure;
        private ZNetView _view;
        private string _loadedBlueprint;
        private int _loadedState = -1;
        private float _nextCheck;
        private float _correction;
        private EconomyTerminal _trader;
        private Vector3 _traderMarker;
        internal float AutomaticElevation
        {
            get; private set;
        }
        private readonly HashSet<string> _warnings = new HashSet<string>();
        [NonSerialized]
        private readonly Dictionary<EconomyTerminal, BlueprintPiece> _defaults = new Dictionary<EconomyTerminal, BlueprintPiece>();

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            foreach (EconomyTerminal terminal in GetComponentsInChildren<EconomyTerminal>(true))
            {
                if (terminal == null || terminal.MerchantId != MerchantId)
                {
                    continue;
                }

                _defaults[terminal] = new BlueprintPiece
                {
                    Position = terminal.transform.localPosition,
                    Rotation = terminal.transform.localRotation,
                    Scale = terminal.transform.localScale
                };
            }
        }

        private void Update()
        {
            if (Time.time < _nextCheck)
            {
                return;
            }

            _nextCheck = Time.time + 1f;
            if (ZNetScene.instance == null || Plugin.State == null || Plugin.Instance == null)
            {
                return;
            }

            if (_view == null || !_view.IsValid())
            {
                return; // No blueprint on placement ghosts.
            }

            MerchantState merchant = Plugin.State.FindMerchant(MerchantId);
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            if (merchant.ConstructionEndsUtcTicks > 0L && merchant.ConstructionTargetLevel > tier)
            {
                int target = Mathf.Clamp(merchant.ConstructionTargetLevel, 1, Progression.MaximumTier);
                string next = StallBlueprints.ForState(MerchantId, target);
                if (StallBlueprints.Resolve(next) != null)
                {
                    if (TryLoad(0))
                    {
                        GroundTrader();
                        return;
                    }
                }
                else
                {
                    WarnOnce(string.Format("Could not show the stall under construction because {0} is missing.", next));
                }
            }

            // If a tier model is missing, show the highest available completed tier.
            for (int state = tier; state >= 1; state--)
            {

                if (TryLoad(state))
                {
                    GroundTrader();
                    return;
                }
            }

            // A failed update must not discard an existing valid structure.
            if (_structure != null)
                return;
            _loadedState = -1;
            _loadedBlueprint = null;
            _correction = 0f;
            AutomaticElevation = 0f;
            ResetTerminals();
            _trader = null;
            foreach (Renderer renderer in GetComponents<Renderer>())
            {
                renderer.enabled = true;
            }
        }

        private bool TryLoad(int state)
        {
            string file = StallBlueprints.ForState(MerchantId, state);
            string path = StallBlueprints.Resolve(file);
            if (path == null)
            {
                WarnOnce(string.Format("Stall blueprint not found: {0} (searched assets/Stalls)", file));
                return false;
            }
            float correction = Elevation.Offset(file);
            if (_structure != null && _loadedState == state && _loadedBlueprint == path && _correction == correction)
            {

                return true;
            }

            List<BlueprintPiece> pieces;
            try
            {
                pieces = Blueprints.Parse(path);
            }
            catch (Exception ex) { WarnOnce(string.Format("Invalid stall blueprint '{0}': {1}", path, ex.Message)); return false; }
            if (pieces.Count == 0)
            {
                WarnOnce(string.Format("The stall blueprint contains no usable building parts: {0}", path));
                return false;
            }
            var layout = new BlueprintLayout(pieces, MerchantId, state);
            if (layout.Development == null)
            {
                WarnOnce(string.Format("Cannot set the stall height automatically because its development station marker is missing: {0}", file));
            }

            float automaticElevation = layout.AutomaticElevation;
            float elevation = automaticElevation + correction;

            var config = new LocationOptions
            {
                BlueprintPath = path,
                VerticalOffset = elevation,
                TerrainPaint = true,
                ProtectPieces = true,
                StructureKey = StallBehaviour.StructureKey
            };
            if (!Structures.Update(ref _structure, transform, config, pieces, IsTerminalMarker, layout.CenterOffset))
                return false;

            _correction = correction;
            AutomaticElevation = automaticElevation;
            ResetTerminals();
            ApplyTerminalMarkers(layout, correction);
            _loadedBlueprint = path;
            _loadedState = state;
            foreach (Renderer renderer in GetComponents<Renderer>())
            {
                renderer.enabled = false;
            }

            return true;
        }

        private static bool IsTerminalMarker(string prefab) =>
            Prefabs.IsMerchant(prefab);

        private void ResetTerminals()
        {
            foreach (var entry in _defaults)
            {
                if (entry.Key == null)
                {
                    continue;
                }

                Transform terminal = entry.Key.transform;
                terminal.localPosition = entry.Value.Position;
                terminal.localRotation = entry.Value.Rotation;
                terminal.localScale = entry.Value.Scale;
            }
        }

        private void ApplyTerminalMarkers(BlueprintLayout layout, float correction)
        {
            _trader = null;
            foreach (EconomyTerminal terminal in GetComponentsInChildren<EconomyTerminal>(true))
            {
                if (terminal == null || terminal.MerchantId != MerchantId)
                {
                    continue;
                }

                BlueprintPiece marker = layout.Marker(terminal.Upgrade);
                if (marker == null)
                {
                    continue;
                }

                terminal.transform.localPosition = layout.Position(terminal.Upgrade, correction).Value;
                terminal.transform.localRotation = marker.Rotation;
                terminal.transform.localScale = marker.Scale;
                if (!terminal.Upgrade)
                {
                    _trader = terminal;
                    _traderMarker = terminal.transform.localPosition;
                }
            }
        }

        internal bool HasLoadedStructure => _structure != null;

        internal bool NearTerminal(Vector3 position, bool development)
        {
            foreach (EconomyTerminal terminal in _defaults.Keys)
            {

                if (terminal != null && terminal.Upgrade == development && terminal.gameObject.activeInHierarchy &&
                    (terminal.transform.position - position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared)
                {

                    return true;
                }
            }

            return false;
        }

        private void GroundTrader()
        {
            if (_trader == null)
            {
                return;
            }

            Vector3 point = transform.TransformPoint(_traderMarker);
            if (MerchantTerrain.TryStandingHeight(point, out float height))
            {
                point.y = height;
            }

            if ((_trader.transform.position - point).sqrMagnitude > 0.000001f)
            {
                _trader.transform.position = point;
            }
        }

        private void WarnOnce(string message)
        {
            if (_warnings.Add(message))
            {

                Plugin.Log.LogWarning(message);
            }
        }
    }

    internal static class StallBlueprints
    {
        internal static string ForState(string merchant, int state) => state == 0
            ? "merchant_under_construction.blueprint"
            : merchant.ToLowerInvariant()
                + "_tier" + state + ".blueprint";

        private static readonly Dictionary<string, string> PathsByName = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly string Directory = Path.Combine(
            Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "assets", "Stalls");

        internal static string Resolve(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            if (!PathsByName.TryGetValue(name, out string path))
            {
                path = Blueprints.Resolve(Directory, name);
                PathsByName.Add(name, path);
            }
            return path;
        }

        internal static BlueprintPiece FindMarker(List<BlueprintPiece> pieces, string merchant, bool development)
        {
            string name = Prefabs.Merchant(merchant, development);
            // All construction blueprints use Industrial markers.
            return pieces.Find(piece => piece.Prefab.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                pieces.Find(piece => Prefabs.IsMerchant(piece.Prefab) &&
                    piece.Prefab.EndsWith(Prefabs.DevelopmentSuffix, StringComparison.OrdinalIgnoreCase) == development);
        }
    }

    internal static class TerminalLayout
    {
        private static readonly Dictionary<(string Merchant, int Tier), Layout> Layouts =
            new Dictionary<(string Merchant, int Tier), Layout>();

        private sealed class Layout
        {
            internal Vector3? Trader;
            internal Vector3? Development;
        }

        internal static bool TryPosition(MerchantState merchant, bool development, out Vector3 position)
        {
            position = Vector3.zero;
            if (merchant.ConstructionEndsUtcTicks > 0 && merchant.ConstructionTargetLevel > merchant.Level &&
                StallBlueprints.Resolve(StallBlueprints.ForState(merchant.Id, merchant.ConstructionTargetLevel)) != null &&
                TryMarker(merchant.Id, 0, development, out position))
            {

                return true;
            }

            for (int tier = merchant.Level; tier >= 1; tier--)
            {

                if (TryMarker(merchant.Id, tier, development, out position))
                {

                    return true;
                }
            }

            return false;
        }

        private static bool TryMarker(string merchant, int tier, bool development, out Vector3 position)
        {
            var key = (merchant, tier);
            if (!Layouts.TryGetValue(key, out Layout layout))
            {
                string file = StallBlueprints.ForState(merchant, tier);
                layout = Read(merchant, tier, file, StallBlueprints.Resolve(file));
                Layouts.Add(key, layout);
            }
            Vector3? marker = development ? layout.Development : layout.Trader;
            position = marker ?? Vector3.zero;
            return marker.HasValue;
        }

        private static Layout Read(string merchant, int tier, string file, string path)
        {
            var layout = new Layout();
            if (path == null)
            {
                return layout;
            }

            try
            {
                var blueprint = new BlueprintLayout(Blueprints.Parse(path), merchant, tier);
                float correction = Elevation.Offset(file);
                layout.Trader = blueprint.Position(false, correction);
                layout.Development = blueprint.Position(true, correction);
            }
            catch (Exception ex)
            {
                // Reject access if the server cannot locate the actual terminal.
                Plugin.Log.LogWarning(string.Format("Invalid stall blueprint '{0}': {1}", path, ex.Message));
            }
            return layout;
        }
    }

    internal sealed class BlueprintLayout
    {
        internal BlueprintPiece Trader
        {
            get;
        }
        internal BlueprintPiece Development
        {
            get;
        }
        internal float AutomaticElevation
        {
            get;
        }
        internal Vector3 CenterOffset
        {
            get;
        }

        internal BlueprintLayout(List<BlueprintPiece> pieces, string merchant, int tier)
        {
            if (tier == 0)
            {
                CenterOffset = Blueprints.CenterFootprint(pieces);
            }

            Trader = StallBlueprints.FindMarker(pieces, merchant, false);
            Development = StallBlueprints.FindMarker(pieces, merchant, true);
            BlueprintPiece reference = Development ?? Trader;
            AutomaticElevation = reference == null ? 0f : -reference.Position.y;
        }

        internal BlueprintPiece Marker(bool development) => development ? Development : Trader;

        internal Vector3? Position(bool development, float correction)
        {
            BlueprintPiece marker = Marker(development);
            if (marker == null)
            {

                return null;
            }

            return marker.Position + Vector3.up * (AutomaticElevation + correction);
        }
    }

    internal static class Elevation
    {
        // Extra metres after automatic development-station alignment. Positive values raise the entire stall.
        private static readonly Dictionary<string, float> Offsets = MerchantTuning.StallElevations
            .ToDictionary(x => x.Blueprint, x => x.Offset, StringComparer.OrdinalIgnoreCase);

        internal static float Offset(string blueprint) => Offsets.TryGetValue(blueprint, out float value) ? value : 0f;
    }
}
