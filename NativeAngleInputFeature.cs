using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ADOFAI.Editor;
using HarmonyLib;
using UnityEngine;

namespace Angle
{
    internal static class NativeAngleInputFeature
    {
        private static readonly AccessTools.FieldRef<scnEditor, EditorKeybindManager> GetKeybindManager =
            AccessTools.FieldRefAccess<scnEditor, EditorKeybindManager>("keybindManager");

        internal static bool IsNativeShortcut(KeyCode key, bool control, bool shift, bool alt)
        {
            scnEditor editor = scnEditor.instance;
            if (editor == null)
            {
                return false;
            }
            KeyModifier modifiers = (control ? KeyModifier.Control : KeyModifier.None)
                | (shift ? KeyModifier.Shift : KeyModifier.None) | (alt ? KeyModifier.Alt : KeyModifier.None);
            return GetKeybindManager(editor)?.dictionary.ContainsKey(new EditorKeybind(modifiers, key)) == true;
        }
    }

    [HarmonyPatch(typeof(scnEditor), "LateUpdate")]
    internal static class KeepNativeAngleButtonVisiblePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToList();
            FieldInfo toggle = AccessTools.Field(typeof(scnEditor), nameof(scnEditor.buttonToggleAngleInput));
            MethodInfo setActive = AccessTools.Method(typeof(GameObject), nameof(GameObject.SetActive));
            MethodInfo oldFormat = AccessTools.PropertyGetter(typeof(scnEditor), "isOldLevel");
            int load = body.FindIndex(code => code.LoadsField(toggle));
            if (load >= 0 && load + 6 < body.Count && body[load + 3].Calls(oldFormat)
                && body[load + 6].Calls(setActive))
            {
                body[load + 6].opcode = OpCodes.Call;
                body[load + 6].operand = AccessTools.Method(typeof(KeepNativeAngleButtonVisiblePatch), nameof(KeepVisible));
            }
            return body;
        }

        private static void KeepVisible(GameObject button, bool _)
        {
            // The editor canvas retains its native play-mode and selection visibility rules.
            if (!button.activeSelf)
            {
                button.SetActive(true);
            }
        }
    }

    [HarmonyPatch(typeof(scnEditor), "HandleKeyboardActions")]
    internal static class ToggleNativeAngleInputShortcutPatch
    {
        private static bool Prefix(scnEditor __instance, bool ___showingPopup, EditorKeybindManager ___keybindManager)
        {
            if (___showingPopup)
            {
                return true;
            }
            if (AngleMod.TryHandleCustomAngleShortcut(__instance))
            {
                return false;
            }
            return !(AngleMod.UsesPlainTabForCustomMidspin(__instance) && ___keybindManager != null
                && __instance.floorButtonArbitrary != null && __instance.floorButtonArbitrary.isFocused
                && AngleMod.CanUseCustomAngleKeyboard(__instance)
                && PatternPasteFeature.TryHandleDirectionShortcut(___keybindManager, editingAngleField: true));
        }
    }

    [HarmonyPatch(typeof(scnEditor), nameof(scnEditor.CreateArbitraryMidspin))]
    internal static class MergeArbitraryMidspinUndoPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToList();
            MethodInfo addFloor = AccessTools.Method(typeof(scnEditor), nameof(scnEditor.CreateFloorWithCharOrAngle));
            var placements = body.Where(instruction => instruction.Calls(addFloor)).ToArray();
            if (placements.Length == 2)
            {
                placements[1].opcode = OpCodes.Call;
                placements[1].operand = AccessTools.Method(typeof(MergeArbitraryMidspinUndoPatch), nameof(CompletePlacement));
            }
            return body;
        }

        private static void CompletePlacement(scnEditor editor, float angle, char direction, bool pulseButtons, bool fullSpin)
        {
            // The native angle placement has already recorded the state before either tile was added.
            using (new SaveStateScope(editor, skipSaving: true))
            {
                editor.CreateFloorWithCharOrAngle(angle, direction, pulseButtons, fullSpin);
            }
        }
    }

    [HarmonyPatch]
    internal static class LegacyArbitraryPlacementPatch
    {
        private delegate float ReadAngle(scnEditor editor, out bool successful);

        private static readonly ReadAngle ReadNativeAngle = AccessTools.MethodDelegate<ReadAngle>(
            AccessTools.Method(typeof(scnEditor), "GetArbitraryAngleFromField"));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(scnEditor), nameof(scnEditor.CreateArbitraryFloor));
            yield return AccessTools.Method(typeof(scnEditor), nameof(scnEditor.CreateArbitraryMidspin));
        }

        private static bool Prefix(scnEditor __instance, out SaveStateScope __state)
        {
            __state = null;
            if (!__instance.levelData.isOldLevel)
            {
                return true;
            }
            if (!__instance.SelectionIsSingle() || __instance.lockPathEditing)
            {
                return false;
            }
            float angle = ReadNativeAngle(__instance, out bool valid);
            if (!valid || float.IsNaN(angle) || float.IsInfinity(angle))
            {
                __instance.floorButtonArbitrary.text = string.Empty;
                return false;
            }
            if (angle != 0f && Mathf.Abs(angle) < 0.01f)
            {
                return false;
            }

            int selected = __instance.selectedFloors[0].seqID;
            __state = new SaveStateScope(__instance, clearRedo: true);
            PatternPasteFeature.PromoteLegacyLevel(__instance);
            __instance.RemakePath();
            if (!__instance.SelectionIsSingle() || __instance.selectedFloors[0] != __instance.floors[selected])
            {
                __instance.SelectFloor(__instance.floors[selected], cameraJump: false);
            }
            return true;
        }

        private static Exception Finalizer(SaveStateScope __state, Exception __exception)
        {
            __state?.Dispose();
            return __exception;
        }
    }
}
