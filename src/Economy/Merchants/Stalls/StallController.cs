using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using BlueprintPiece = ValeriusEconomy.StallBlueprints.BlueprintPiece;

namespace ValeriusEconomy
{
    // A persistent stall root owns its terminals and the lifecycle of the original blueprint pieces.
    public sealed class MerchantStallController : MonoBehaviour
    {
        public string MerchantId;

        private GameObject _structure;
        private List<StallInteractables.Part> _functions = new List<StallInteractables.Part>();
        private ZNetView _view;
        private string _loadedBlueprint;
        private int _loadedState = -1;
        private float _nextCheck;
        private float _nextFunctionCheck;
        private bool _ownedFunctions;
        private string _blueprintStamp;
        private const string PaintKey = "valerius_stall_paint";
        private PaintSnapshot _paint;
        private string _paintStamp;
        private Vector3 _paintOffset;
        private float _elevation;
        private float _correction;
        private MerchantTerminal _trader;
        private Vector3 _traderMarker;
        internal float AutomaticElevation
        {
            get; private set;
        }
        private readonly HashSet<string> _warnings = new HashSet<string>();
        private readonly Dictionary<MerchantTerminal, BlueprintPiece> _defaults = new Dictionary<MerchantTerminal, BlueprintPiece>();

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            MerchantWear.Strip(gameObject);
            foreach (MerchantTerminal terminal in GetComponentsInChildren<MerchantTerminal>(true))
            {
                if (terminal == null || terminal.MerchantId != MerchantId)
                    continue;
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
                return;
            _nextCheck = Time.time + 1f;
            if (ZNetScene.instance == null || Plugin.State == null || Plugin.Instance == null)
                return;
            if (_view == null || !_view.IsValid())
                return; // No blueprint on placement ghosts.

            MerchantState merchant = Plugin.State.Get(MerchantId);
            int tier = Mathf.Clamp(merchant.Level, 1, Progression.MaximumTier);
            if (merchant.ConstructionEndsUtcTicks > 0L && merchant.ConstructionTargetLevel > tier)
            {
                int target = Mathf.Clamp(merchant.ConstructionTargetLevel, 1, Progression.MaximumTier);
                string next = StallBlueprints.ForState(MerchantId, target);
                if (StallBlueprints.Resolve(next) != null)
                {
                    if (TryLoad(0))
                    {
                        ReconcileFunctions();
                        GroundTrader();
                        return;
                    }
                }
                else
                    WarnOnce(Diagnostics.Message(Diagnostic.ConstructionBlueprintMissing, next));
            }

            // An absent tier model must never leave the temporary construction site in place.
            // Pick the highest available completed tier, including after a reload or reset.
            for (int state = tier; state >= 1; state--)
                if (TryLoad(state))
                {
                    ReconcileFunctions();
                    GroundTrader();
                    return;
                }

            if (_structure != null)
            {
                _structure.SetActive(false);
                Destroy(_structure);
                _structure = null;
            }
            _functions.Clear();
            _paint = null;
            _paintStamp = null;
            _loadedState = -1;
            _loadedBlueprint = null;
            _elevation = 0f;
            _correction = 0f;
            AutomaticElevation = 0f;
            ResetTerminals();
            _trader = null;
            foreach (Renderer renderer in GetComponents<Renderer>())
                renderer.enabled = true;
        }

        /// <summary>
        /// Reconciles managed interaction objects with the current stall state.
        /// </summary>
        private void ReconcileFunctions()
        {
            if (!_view.IsOwner())
            {
                _ownedFunctions = false;
                return;
            }
            if (!_ownedFunctions)
            {
                _ownedFunctions = true;
                _nextFunctionCheck = Time.time + 2f;
                return;
            }
            if (Time.time < _nextFunctionCheck)
                return;
            _nextFunctionCheck = Time.time + 5f;
            try
            {
                StallInteractables.Reconcile(_view, _functions, _blueprintStamp);
            }
            catch (Exception ex) { WarnOnce(Diagnostics.Message(Diagnostic.StallPlacementFailed, MerchantId, ex)); }
            ReconcilePaint();
        }

        private void ReconcilePaint()
        {
            if (_paintStamp == null || _view.GetZDO().GetString(PaintKey) == _paintStamp)
                return;
            try
            {
                if (StallPaint.Apply(_paint, transform, _paintOffset))
                    _view.GetZDO().Set(PaintKey, _paintStamp);
            }
            catch (Exception ex)
            {
                WarnOnce(Diagnostics.Message(Diagnostic.StallPaintFailed, MerchantId, ex));
            }
        }

        /// <summary>
        /// Loads the blueprint for the current merchant appearance.
        /// </summary>
        private bool TryLoad(int state)
        {
            string file = StallBlueprints.ForState(MerchantId, state);
            string path = StallBlueprints.Resolve(file);
            if (path == null)
            {
                WarnOnce(Diagnostics.Message(Diagnostic.StallBlueprintMissing, file));
                return false;
            }
            float correction = StallHeight.Offset(this, file);
            if (_structure != null && _loadedState == state && _loadedBlueprint == path && _correction == correction)
                return true;

            List<BlueprintPiece> pieces;
            string stamp;
            try
            {
                pieces = StallBlueprints.Parse(path);
                stamp = Convert.ToBase64String(StallBlueprints.Hash(path));
            }
            catch (Exception ex) { WarnOnce(Diagnostics.Message(Diagnostic.StallBlueprintInvalid, path, ex.Message)); return false; }
            if (pieces.Count == 0)
            {
                WarnOnce(Diagnostics.Message(Diagnostic.StallStructureMissing, path));
                return false;
            }
            var layout = new BlueprintLayout(pieces, MerchantId, state);
            if (layout.Development == null)
                WarnOnce(Diagnostics.Message(Diagnostic.StallDevelopmentMarkerMissing, file));
            float automaticElevation = layout.AutomaticElevation;
            float elevation = automaticElevation + correction;

            // Native networked pieces are recreated from their saved ZDO fields, not cloned variants.
            GameObject holder = new GameObject("StallBlueprint_" + Path.GetFileNameWithoutExtension(path));
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = Vector3.up * elevation;
            string elevationStamp = elevation == 0f ? "" : ":y=" + elevation.ToString("R", CultureInfo.InvariantCulture);
            var functions = new List<StallInteractables.Part>();
            int loaded = 0;
            int missing = 0;
            string firstMissing = null;
            try
            {
                foreach (BlueprintPiece piece in pieces)
                {
                    if (IsTerminalMarker(piece.Prefab))
                        continue;
                    GameObject source = ZNetScene.instance.GetPrefab(piece.Prefab);
                    if (source == null && ObjectDB.instance != null)
                        source = ObjectDB.instance.GetItemPrefab(piece.Prefab);
                    if (source == null || source.GetComponentInChildren<TerrainModifier>(true) != null ||
                        source.GetComponentInChildren<TerrainOp>(true) != null)
                    {
                        missing++;
                        if (firstMissing == null)
                            firstMissing = piece.Prefab;
                        continue;
                    }
                    var views = source.GetComponentsInChildren<ZNetView>(true);
                    if (views.Length == 1 && source.GetComponent<ZNetView>() != null &&
                        ZNetScene.instance.GetPrefab(source.name) != null)
                    {
                        functions.Add(new StallInteractables.Part
                        {
                            Prefab = source,
                            Position = holder.transform.TransformPoint(piece.Position),
                            Rotation = transform.rotation * piece.Rotation,
                            Scale = Vector3.Scale(transform.lossyScale, piece.Scale),
                            Record = piece.Record + elevationStamp,
                            Data = piece.Data
                        });
                    }
                    else if (views.Length == 0)
                    {
                        GameObject model = Instantiate(source, holder.transform, false);
                        model.name = piece.Prefab;
                        model.transform.localPosition = piece.Position;
                        model.transform.localRotation = piece.Rotation;
                        model.transform.localScale = piece.Scale;
                    }
                    else
                    {
                        missing++;
                        if (firstMissing == null)
                            firstMissing = piece.Prefab + " (multiple or nested network views)";
                        continue;
                    }
                    loaded++;
                }
                if (loaded == 0)
                {
                    Destroy(holder);
                    WarnOnce(Diagnostics.Message(Diagnostic.StallPrefabsUnavailable, file, firstMissing));
                    return false;
                }
                holder.SetActive(true);
            }
            catch (Exception ex)
            {
                Destroy(holder);
                WarnOnce(Diagnostics.Message(Diagnostic.StallConstructionFailed, file, ex));
                return false;
            }
            if (_structure != null)
            {
                _structure.SetActive(false);
                Destroy(_structure);
            }
            _structure = holder;
            _functions = functions;
            _paint = null;
            _paintStamp = null;
            _paintOffset = layout.CenterOffset;
            try
            {
                _paint = StallBlueprints.ReadPaint(path);
                _paintStamp = stamp;
            }
            catch (Exception ex)
            {
                WarnOnce(Diagnostics.Message(Diagnostic.StallPaintFailed, file, ex));
            }
            // Include the resolved count so newly installed prefab dependencies can be picked up after reload.
            _blueprintStamp = "native:" + stamp + ":" + functions.Count + ":" + loaded;
            // Reconcile native pieces when the effective blueprint elevation changes.
            _blueprintStamp += elevationStamp;
            // Reconcile construction pieces saved at their old, uncentered positions.
            if (state == 0)
                _blueprintStamp += ":centered";
            _elevation = elevation;
            _correction = correction;
            AutomaticElevation = automaticElevation;
            _nextFunctionCheck = 0f;
            ResetTerminals();
            ApplyTerminalMarkers(layout, correction);
            _loadedBlueprint = path;
            _loadedState = state;
            if (missing > 0)
                WarnOnce(Diagnostics.Message(Diagnostic.StallPrefabsMissing, file, missing, firstMissing));
            // Hide only the anchor sign mesh, never the two child interaction terminals.
            foreach (Renderer renderer in GetComponents<Renderer>())
                renderer.enabled = false;
            return true;
        }

        internal bool TryGetHeightTarget(out string file)
        {
            file = _loadedState < 0 ? null : StallBlueprints.ForState(MerchantId, _loadedState);
            return _structure != null && file != null && _view != null && _view.IsValid() && _view.IsOwner();
        }

        internal string PlacementDiagnostics()
        {
            Vector3 p = transform.position;
            bool hasGround = MerchantTerrain.TryGround(p, out float height);
            string ground = hasGround ? height.ToString("0.00") : "unloaded";
            string gap = hasGround ? (p.y - height).ToString("+0.00;-0.00;0.00") : "unknown";
            int wear = GetComponentsInChildren<WearNTear>(true).Length;
            string blueprint = "not loaded";
            if (_structure != null)
                blueprint = $"{Path.GetFileName(_loadedBlueprint)}, native pieces={_functions.Count}, local pieces={_structure.transform.childCount}";
            return $"{MerchantId}: anchor=({p.x:0.00}, {p.z:0.00}, {p.y:0.00}), terrain Y={ground}, anchor gap={gap}m, blueprint offset={_elevation:0.00}m (automatic={AutomaticElevation:0.00}m, correction={_correction:0.00}m), WearNTear={wear}, blueprint {blueprint}";
        }

        private static bool IsTerminalMarker(string prefab) =>
            Prefabs.IsMerchant(prefab);

        private void ResetTerminals()
        {
            foreach (var entry in _defaults)
            {
                if (entry.Key == null)
                    continue;
                Transform terminal = entry.Key.transform;
                terminal.localPosition = entry.Value.Position;
                terminal.localRotation = entry.Value.Rotation;
                terminal.localScale = entry.Value.Scale;
            }
        }

        /// <summary>
        /// Positions interaction terminals using the loaded blueprint markers.
        /// </summary>
        private void ApplyTerminalMarkers(BlueprintLayout layout, float correction)
        {
            _trader = null;
            foreach (MerchantTerminal terminal in GetComponentsInChildren<MerchantTerminal>(true))
            {
                if (terminal == null || terminal.MerchantId != MerchantId)
                    continue;
                BlueprintPiece marker = layout.Marker(terminal.Upgrade);
                if (marker == null)
                    continue;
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
            foreach (MerchantTerminal terminal in _defaults.Keys)
                if (terminal != null && terminal.Upgrade == development && terminal.gameObject.activeInHierarchy &&
                    (terminal.transform.position - position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared)
                    return true;
            return false;
        }

        private void GroundTrader()
        {
            if (_trader == null)
                return;
            Vector3 point = transform.TransformPoint(_traderMarker);
            if (MerchantTerrain.TryStandingHeight(point, out float height))
                point.y = height;
            if ((_trader.transform.position - point).sqrMagnitude > 0.000001f)
                _trader.transform.position = point;
        }

        private void WarnOnce(string message)
        {
            if (_warnings.Add(message))
                Plugin.Log.LogWarning(message);
        }

    }
}
