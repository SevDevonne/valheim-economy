using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static bool MerchantFieldFocused
        {
            get
            {
                if (!IsInfoOpen) return false;
                var selected = EventSystem.current?.currentSelectedGameObject;
                return selected != null && selected.GetComponent<InputField>()?.isFocused == true;
            }
        }

        // Minimap, Chat and other vanilla systems consult the native text-entry
        // guard outside Player.TakeInput. Advertise focused merchant fields there
        // without activating the vanilla text panel or consuming Unity UI events.
        [HarmonyPatch(typeof(TextInput), nameof(TextInput.IsVisible))]
        private static class MerchantTextInput
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref bool __result)
            {
                if (MerchantFieldFocused) __result = true;
            }
        }

        // Enter can submit and defocus a Unity field before Chat.Update runs.
        // Guard the chat-opening branch itself for the entire merchant window,
        // including the short existing input-release delay when the window closes.
        [HarmonyPatch(typeof(Chat), nameof(Chat.Update))]
        private static class MerchantChatInput
        {
            private static bool TextEntryActive() => GuardMenuCamera || TextInput.IsVisible();

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var vanilla = AccessTools.Method(typeof(TextInput), nameof(TextInput.IsVisible));
                var replacement = AccessTools.Method(typeof(MerchantChatInput), nameof(TextEntryActive));
                bool replaced = false;
                foreach (var instruction in instructions)
                {
                    if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, vanilla))
                    {
                        instruction.operand = replacement;
                        replaced = true;
                    }
                    yield return instruction;
                }
                if (!replaced) Log.LogWarning("Merchant chat-opening guard could not find TextInput.IsVisible in Chat.Update.");
            }
        }

        // Suppress gameplay for the entire window lifetime, not merely focused fields.
        // Unity text fields and Valerius UI still receive their normal input events.
        [HarmonyPatch(typeof(PlayerController), "TakeInput", typeof(bool))]
        private static class MerchantControllerInput
        {
            private static void Postfix(PlayerController __instance, ref bool __result)
            {
                if (IsInfoOpen && __instance.GetComponent<Player>() == Player.m_localPlayer)
                    __result = false;
            }
        }

        [HarmonyPatch(typeof(Player), "TakeInput")]
        private static class MerchantPlayerInput
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (IsInfoOpen && __instance == Player.m_localPlayer) __result = false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem), typeof(int))]
        private static class MerchantHotbarInput
        {
            private static bool Prefix(Player __instance) =>
                !IsInfoOpen || __instance != Player.m_localPlayer;
        }

        private static IEnumerable<MethodBase> InputMethods(Type argument, params string[] names) =>
            typeof(ZInput).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(method => names.Contains(method.Name) && method.ReturnType == typeof(bool) &&
                    method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == argument)
                .Cast<MethodBase>();

        // Raw Valheim keyboard queries also power console keybinds and debug shortcuts.
        // Leave modifiers, Escape, arrows, and mouse input available to the menu.
        [HarmonyPatch]
        private static class MerchantKeyboardInput
        {
            private static IEnumerable<MethodBase> TargetMethods() =>
                InputMethods(typeof(KeyCode), "GetKey", "GetKeyDown", "GetKeyUp");

            private static bool Prefix(KeyCode __0, ref bool __result)
            {
                int key = (int)__0;
                if (!IsInfoOpen) return true;
                bool letterOrNumber = (key >= (int)KeyCode.A && key <= (int)KeyCode.Z) ||
                    (key >= (int)KeyCode.Alpha0 && key <= (int)KeyCode.Alpha9) ||
                    (key >= (int)KeyCode.Keypad0 && key <= (int)KeyCode.Keypad9);
                // While typing, suppress Valheim's queries for the rest of the
                // keyboard too. Unity InputField handles editing independently.
                // Escape remains available to the window's cancel/close handler.
                bool focusedKeyboard = MerchantFieldFocused && __0 != KeyCode.None &&
                    __0 != KeyCode.Escape && key < (int)KeyCode.Mouse0;
                bool submitKey = __0 == KeyCode.Return || __0 == KeyCode.KeypadEnter;
                if (!letterOrNumber && !focusedKeyboard && !submitKey) return true;
                __result = false;
                return false;
            }
        }

        // Inventory, map, and chat read mapped buttons outside Player.TakeInput.
        // Match action names rather than physical bindings so remapped keys work.
        [HarmonyPatch]
        private static class MerchantGameplayButtons
        {
            private static readonly HashSet<string> Blocked = new HashSet<string>(StringComparer.Ordinal)
            {
                "Forward", "Backward", "Left", "Right", "Run", "Crouch", "Jump", "AutoRun",
                "AltDodge", "Attack", "SecondaryAttack", "Block", "Use", "Hide", "ToggleWalk",
                "GP", "AutoPickup", "BuildMenu", "Remove", "Sit", "OpenRadial", "OpenEmote",
                "RadialSecondaryInteract", "Inventory", "Map", "MapZoomIn", "MapZoomOut",
                "Chat", "JoyChat", "Console"
            };

            private static IEnumerable<MethodBase> TargetMethods() =>
                InputMethods(typeof(string), "GetButton", "GetButtonDown", "GetButtonUp");

            private static bool Prefix(string __0, ref bool __result)
            {
                if (!IsInfoOpen || string.IsNullOrEmpty(__0) ||
                    (!Blocked.Contains(__0) && !__0.StartsWith("Hotbar", StringComparison.Ordinal)))
                    return true;
                __result = false;
                return false;
            }
        }
    }
}
