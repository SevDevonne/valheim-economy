using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace ValeriusYAMM
{
    // Optional integration. Only stock deposits can consume nearby inventory.
    internal static class ShopkeeperStockSources
    {
        private const string Guid = "Azumatt.AzuCraftyBoxes";
        private static bool _bound, _warned;
        private static MethodInfo _nearby, _allowed, _prevent, _skip, _access;
        private static ConfigEntry<float> _range;
        private static ConfigEntryBase _leaveOne;
        private static readonly FieldInfo ViewField = AccessTools.Field(typeof(Container), "m_nview");
        private static readonly MethodInfo Load = AccessTools.Method(typeof(Container), "Load");
        private static readonly Dictionary<Type, MemberInfo> ContainerMembers = new Dictionary<Type, MemberInfo>();
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags StaticMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        internal sealed class Source
        {
            internal Inventory Inventory;
            internal Container Container;
            internal string Prefab;

            internal bool Allows(string prefab) => Container == null ||
                (bool)_allowed.Invoke(null, new object[] { Prefab, prefab });

            internal bool Valid(Player player) => Container == null
                ? Inventory == player.GetInventory()
                : CanUse(Container, player) && Container.GetInventory() == Inventory;

            internal void Sync()
            {
                if (Container != null && ViewField.GetValue(Container) is ZNetView view && view.IsValid() && view.IsOwner())
                    ZDOMan.instance?.ForceSendZDO(view.GetZDO().m_uid);
            }
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Plugin.Log?.LogWarning("Could not use AzuCraftyBoxes to stock the shopkeeper: " + error.Message);
        }

        private static bool Bind()
        {
            if (_bound) return _nearby != null;
            _bound = true;
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || plugin.Instance == null) return false;
            try
            {
                var assembly = plugin.Instance.GetType().Assembly;
                Type api = assembly.GetType("AzuCraftyBoxes.API", true);
                Type misc = assembly.GetTypes().Single(t => t.Name == "MiscFunctions");
                _allowed = api.GetMethod("CanItemBePulled", StaticMembers, null, new[] { typeof(string), typeof(string) }, null);
                _prevent = misc.GetMethod("ShouldPrevent", StaticMembers, null, Type.EmptyTypes, null);
                _skip = misc.GetMethod("ShouldSkipContainer", StaticMembers, null, new[] { typeof(Container) }, null);
                _access = misc.GetMethod("HasAccessToContainer", StaticMembers, null, new[] { typeof(Container) }, null);
                _range = plugin.Instance.GetType().GetField("mRange", StaticMembers)?.GetValue(null) as ConfigEntry<float>;
                _leaveOne = plugin.Instance.GetType().GetField("leaveOne", StaticMembers)?.GetValue(null) as ConfigEntryBase;
                var query = api.GetMethods(StaticMembers).Single(m => m.Name == "GetNearbyContainers" &&
                    m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 &&
                    m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(float));
                if (_allowed == null || _prevent == null || _skip == null || _access == null || _leaveOne == null || _range == null || ViewField == null || Load == null)
                    throw new MissingMemberException("Required CraftyBoxes or container API missing.");
                _nearby = query.MakeGenericMethod(typeof(Player));
                return true;
            }
            catch (Exception ex) { Warn(ex); return false; }
        }

        private static Container GetContainer(object wrapper)
        {
            Type type = wrapper.GetType();
            if (!ContainerMembers.TryGetValue(type, out var member))
            {
                member = type.GetFields(Members).FirstOrDefault(f => typeof(Container).IsAssignableFrom(f.FieldType));
                if (member == null)
                    member = type.GetProperties(Members).FirstOrDefault(p => typeof(Container).IsAssignableFrom(p.PropertyType) &&
                        p.GetIndexParameters().Length == 0 && p.CanRead);
                ContainerMembers[type] = member;
            }
            return (member is FieldInfo field ? field.GetValue(wrapper) :
                member is PropertyInfo property ? property.GetValue(wrapper, null) : null) as Container;
        }

        private static bool CanUse(Container container, Player player)
        {
            if (container == null || player == null || !(ViewField.GetValue(container) is ZNetView view) ||
                !view.IsValid() || !view.IsOwner() || container.IsInUse() || view.GetZDO().GetInt(ZDOVars.s_inUse) != 0)
                return false;
            float range = _range.Value;
            return range > 0 && (container.transform.position - player.transform.position).sqrMagnitude <= range * range &&
                !(bool)_prevent.Invoke(null, null) && !(bool)_skip.Invoke(null, new object[] { container }) &&
                (bool)_access.Invoke(null, new object[] { container });
        }

        private static List<Source> Sources(Player player, bool nearby)
        {
            var sources = new List<Source>();
            if (player == null) return sources;
            var inventory = player.GetInventory();
            sources.Add(new Source { Inventory = inventory });
            if (!nearby || !Bind()) return sources;
            try
            {
                if ((bool)_prevent.Invoke(null, null)) return sources;
                var seen = new HashSet<Inventory> { inventory };
                if (!(_nearby.Invoke(null, new object[] { player, _range.Value }) is IEnumerable containers)) return sources;
                foreach (var wrapper in containers)
                {
                    if (wrapper == null) continue;
                    var container = GetContainer(wrapper);
                    if (!CanUse(container, player)) continue;
                    Load.Invoke(container, null);
                    var inv = container.GetInventory();
                    if (inv == null || !seen.Add(inv)) continue;
                    string prefab = Utils.GetPrefabName(container.gameObject);
                    if (string.IsNullOrEmpty(prefab)) continue;
                    sources.Add(new Source { Inventory = inv, Container = container, Prefab = prefab });
                }
            }
            catch (Exception ex)
            {
                Warn(ex);
                sources.RemoveRange(1, sources.Count - 1);
            }
            return sources;
        }

        internal sealed class Stack
        {
            internal Source Source;
            internal ItemDrop.ItemData Item;
            internal int Available;
        }

        internal static List<Stack> Stacks(Player player, bool nearby)
        {
            var result = new List<Stack>();
            foreach (var source in Sources(player, nearby))
            {
                try
                {
                    bool leaveOne = source.Container != null && string.Equals(_leaveOne.BoxedValue?.ToString(), "On", StringComparison.OrdinalIgnoreCase);
                    var reserved = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var item in source.Inventory.GetAllItems())
                    {
                        string prefab = Plugin.InventoryPrefabName(item);
                        if (Plugin.IsQuantityLedgerItem(item, prefab) && source.Allows(prefab))
                        {
                            int available = item.m_stack - (leaveOne && reserved.Add(prefab) ? 1 : 0);
                            if (available > 0) result.Add(new Stack { Source = source, Item = item, Available = available });
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (source.Container == null) throw;
                    result.RemoveAll(stack => stack.Source == source);
                    Warn(ex);
                }
            }
            return result;
        }

        internal static Dictionary<string, int> Counts(Player player) => Stacks(player, true)
            .GroupBy(s => Plugin.InventoryPrefabName(s.Item), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (int)Math.Min(ShopkeeperState.MaxAmount, g.Sum(s => (long)s.Available)), StringComparer.Ordinal);
        internal static int Count(Player player, string prefab) => Counts(player).TryGetValue(prefab, out int n) ? n : 0;
    }
}
