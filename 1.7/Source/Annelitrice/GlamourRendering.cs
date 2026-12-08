using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NareisLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    internal static class GlamourRendering
    {
        private const string PatchId = "Annelitrice.Glamour";
        private static readonly ConditionalWeakTable<Apparel, VisualApparelState> VisualStates =
            new ConditionalWeakTable<Apparel, VisualApparelState>();
        private static AccessTools.FieldRef<Pawn_ApparelTracker, Pawn> apparelPawn;

        private sealed class VisualApparelState
        {
            internal readonly Pawn Wearer;
            internal Color? Tint;

            internal VisualApparelState(Pawn wearer, Color? tint)
            {
                Wearer = wearer;
                Tint = tint;
            }
        }

        internal static bool Installed { get; private set; }

        internal static void Install()
        {
            var harmony = new Harmony(PatchId);
            try
            {
                apparelPawn = AccessTools.FieldRefAccess<Pawn_ApparelTracker, Pawn>("pawn");
                harmony.Patch(AccessTools.Method(typeof(MultiRenderComp), nameof(MultiRenderComp.PreResolveAllLayerBatch)),
                    prefix: Hook(nameof(BeginResolveApparel)),
                    transpiler: Hook(nameof(TranspileNareisApparel)),
                    finalizer: Hook(nameof(RestoreEquippedEpochs)));
                MethodInfo dynamicNodes = AccessTools.Method("Verse.DynamicPawnRenderNodeSetup_Apparel:GetDynamicNodes");
                harmony.Patch(AccessTools.EnumeratorMoveNext(dynamicNodes), transpiler: Hook(nameof(TranspileDynamicApparel)));
                harmony.Patch(AccessTools.Method(typeof(PawnRenderTree), "AdjustParms"),
                    transpiler: Hook(nameof(TranspileApparelFlags)));
                harmony.Patch(AccessTools.Method("AlienRace.ApparelGraphics.ApparelGraphicUtility:GetPath",
                        new[] { typeof(string), typeof(Apparel), typeof(BodyTypeDef) }),
                    transpiler: Hook(nameof(TranspileAlienApparelPath)));
                harmony.Patch(AccessTools.PropertyGetter(typeof(Apparel), nameof(Apparel.DrawColor)),
                    postfix: Hook(nameof(ApplyVisualTint)));
                Installed = true;
            }
            catch (Exception exception)
            {
                harmony.UnpatchAll(PatchId);
                Log.Error($"[Annelitrice] Glamour is unavailable with this rendering setup: {exception}");
            }
        }

        private static HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(GlamourRendering), method);

        internal static Apparel MakeVisualApparel(Pawn pawn, ThingDef def, Color? tint)
        {
            Rand.PushState(DefaultVariantSeed(pawn, def.defName));
            try
            {
                var apparel = (Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                VisualStates.Add(apparel, new VisualApparelState(pawn, tint));
                return apparel;
            }
            finally
            {
                Rand.PopState();
            }
        }

        internal static void SetVisualTint(Apparel apparel, Color? tint)
        {
            if (VisualStates.TryGetValue(apparel, out VisualApparelState state))
                state.Tint = tint;
        }

        private static void ApplyVisualTint(Apparel __instance, ref Color __result)
        {
            if (VisualStates.TryGetValue(__instance, out VisualApparelState state) && state.Tint.HasValue)
                __result = state.Tint.Value;
        }

        internal static int DefaultVariantSeed(Pawn pawn, string defName)
        {
            return Gen.HashCombineInt(pawn.thingIDNumber, GenText.StableStringHash(defName));
        }

        internal static bool HasTextureVariants(MultiTexDef def)
        {
            foreach (TextureLevels level in def.levels)
            {
                if (level.prefix.NullOrEmpty())
                    continue;

                string first = null;
                foreach (string prefix in level.prefix)
                {
                    if ((level.preFixWeights.TryGetValue(prefix, out int prefixWeight) && prefixWeight <= 0)
                        || !level.preFixToTexName.TryGetValue(prefix, out string[] keys))
                        continue;

                    level.texWeights.TryGetValue(prefix, out Dictionary<string, int> weights);
                    foreach (string key in keys)
                    {
                        if (weights != null && weights.TryGetValue(key, out int weight) && weight <= 0)
                            continue;
                        if (first != null && first != key)
                            return true;
                        first = key;
                    }
                }
            }
            return false;
        }

        internal static int EquippedVariantSeed(Pawn pawn, MultiTexDef look, ThingDef apparel)
        {
            int seed = DefaultVariantSeed(pawn, look.defName);
            if (!HasTextureVariants(look)
                || pawn.GetComp<MultiRenderComp>()?.storedDataApparel?.TryGetValue(CompGlamour.ApparelKey(apparel), out MultiTexEpoch epoch) != true
                || epoch == null || epoch.batches.NullOrEmpty())
                return seed;

            string[] keys = epoch.batches.Select(batch => batch.keyName).ToArray();
            // NareisLib saves the equipped keys rather than their seed. Find a matching roll for the preset.
            for (int attempt = 0; attempt < 128; attempt++)
            {
                int candidate = unchecked(seed + attempt);
                if (keys.SequenceEqual(ResolveVariantKeys(look, candidate)))
                    return candidate;
            }
            return seed;
        }

        internal static string[] ResolveVariantKeys(MultiTexDef def, int seed)
        {
            var actionLevels = new List<TextureLevels>();
            var managers = new List<NareisLib.ActionManager>();
            MultiTexEpoch epoch = ResolveWithSeed(def, seed, out _, actionLevels, managers, null);
            return epoch.batches.Select(batch => batch.keyName).ToArray();
        }

        private static List<Apparel> VisualApparel(Pawn_ApparelTracker tracker)
        {
            List<Apparel> worn = tracker.WornApparel;
            Pawn pawn = apparelPawn(tracker);
            return pawn?.def == AnnelitriceDefOf.Annelitrice
                ? pawn?.GetComp<CompGlamour>()?.VisualApparelFor(worn) ?? worn
                : worn;
        }

        private static int VisualApparelCount(Pawn_ApparelTracker tracker) => VisualApparel(tracker).Count;

        private static Pawn VisualWearer(Apparel apparel)
        {
            return VisualStates.TryGetValue(apparel, out VisualApparelState state) ? state.Wearer : apparel.Wearer;
        }

        private static bool TryGetGlamour(MultiRenderComp render, out CompGlamour glamour)
        {
            var pawn = render.parent as Pawn;
            glamour = pawn?.GetComp<CompGlamour>();
            if (glamour == null || pawn.apparel == null)
                return false;

            List<Apparel> worn = pawn.apparel.WornApparel;
            return !ReferenceEquals(glamour.VisualApparelFor(worn), worn);
        }

        private static void BeginResolveApparel(MultiRenderComp __instance, out Dictionary<string, MultiTexEpoch> __state)
        {
            __state = null;
            if (!TryGetGlamour(__instance, out CompGlamour glamour))
                return;

            // Keep equipped variants available when an outfit is cleared. Glamour resolves from its own seed.
            __state = __instance.storedDataApparel;
            var renderEpochs = new Dictionary<string, MultiTexEpoch>(__state);
            foreach (Apparel look in glamour.GlamourApparel)
                renderEpochs.Remove(CompGlamour.ApparelKey(look.def));
            __instance.storedDataApparel = renderEpochs;
        }

        private static void RestoreEquippedEpochs(MultiRenderComp __instance, Dictionary<string, MultiTexEpoch> __state,
            Exception __exception)
        {
            if (__state == null)
                return;

            Dictionary<string, MultiTexEpoch> rendered = __instance.storedDataApparel;
            __instance.storedDataApparel = __state;
            if (__exception != null)
                return;

            var pawn = (Pawn)__instance.parent;
            CompGlamour glamour = pawn.GetComp<CompGlamour>();
            var equippedEpochs = new Dictionary<string, MultiTexEpoch>();
            foreach (Apparel item in pawn.apparel.WornApparel)
            {
                string key = CompGlamour.ApparelKey(item.def);
                bool isGlamourKey = glamour.GlamourApparel.Any(look => look.def == item.def);
                if ((!isGlamourKey && rendered.TryGetValue(key, out MultiTexEpoch epoch))
                    || __state.TryGetValue(key, out epoch))
                    equippedEpochs[key] = epoch;
            }
            __instance.storedDataApparel = equippedEpochs;
        }

        private static string KeyForApparelLookup(string originalKey, string apparelKey, MultiRenderComp comp)
        {
            // Older builds use the preceding hair key to guard the apparel lookup.
            // Supply the visual apparel key only for a pawn with an active Glamour.
            return TryGetGlamour(comp, out _) ? apparelKey : originalKey;
        }

        private static MultiTexEpoch ResolveApparel(MultiTexDef def, out Dictionary<string, TextureLevels> data,
            List<TextureLevels> actionLevels, List<NareisLib.ActionManager> actionManagers, Apparel apparel)
        {
            if (!VisualStates.TryGetValue(apparel, out VisualApparelState state))
                return MultiRenderComp.ResolveMultiTexDef(def, out data, actionLevels, actionManagers, apparel);

            int seed = state.Wearer.GetComp<CompGlamour>()?.VariantSeedForLook(def.defName)
                ?? DefaultVariantSeed(state.Wearer, def.defName);
            return ResolveWithSeed(def, seed, out data, actionLevels, actionManagers, apparel);
        }

        private static MultiTexEpoch ResolveWithSeed(MultiTexDef def, int seed, out Dictionary<string, TextureLevels> data,
            List<TextureLevels> actionLevels, List<NareisLib.ActionManager> actionManagers, Apparel apparel)
        {
            Rand.PushState(seed);
            try
            {
                return MultiRenderComp.ResolveMultiTexDef(def, out data, actionLevels, actionManagers, apparel);
            }
            finally
            {
                Rand.PopState();
            }
        }

        private static IEnumerable<CodeInstruction> TranspileNareisApparel(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int apparelGetter = ReplaceCall(code,
                AccessTools.PropertyGetter(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.WornApparel)),
                nameof(VisualApparel));
            MethodInfo resolveDef = AccessTools.Method(typeof(MultiRenderComp), nameof(MultiRenderComp.ResolveMultiTexDef));
            int apparelStart = apparelGetter + 1;
            int resolve = code.FindIndex(apparelStart, instruction => instruction.Calls(resolveDef));
            if (resolve < 0)
                throw new InvalidOperationException("Could not identify NareisLib's apparel texture resolver.");

            code[resolve].opcode = OpCodes.Call;
            code[resolve].operand = AccessTools.Method(typeof(GlamourRendering), nameof(ResolveApparel));

            Type planType = typeof(Dictionary<string, MultiTexDef>);
            MethodInfo tryGetValue = AccessTools.Method(planType, nameof(Dictionary<string, MultiTexDef>.TryGetValue));
            int apparelLookupLength = resolve - apparelStart;
            if (code.FindIndex(apparelStart, apparelLookupLength, instruction => instruction.Calls(tryGetValue)) < 0)
                PatchLegacyApparelLookup(code, planType, apparelStart, apparelLookupLength);
            return code;
        }

        private static void PatchLegacyApparelLookup(List<CodeInstruction> code, Type planType, int start, int length)
        {
            MethodInfo containsKey = AccessTools.Method(planType, nameof(Dictionary<string, MultiTexDef>.ContainsKey));
            MethodInfo getItem = AccessTools.PropertyGetter(planType, "Item");
            int guard = code.FindIndex(start, length, instruction => instruction.Calls(containsKey));
            int lookup = code.FindIndex(start, length, instruction => instruction.Calls(getItem));
            if (guard <= start || lookup <= guard || !code[guard - 1].IsLdloc() || !code[lookup - 1].IsLdloc())
                throw new InvalidOperationException("Could not identify NareisLib's legacy apparel lookup.");

            var apparelKey = new CodeInstruction(code[lookup - 1].opcode, code[lookup - 1].operand);
            apparelKey.labels.AddRange(code[guard].labels);
            code[guard].labels.Clear();
            code.InsertRange(guard, new[]
            {
                apparelKey,
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(GlamourRendering), nameof(KeyForApparelLookup)))
            });
        }

        private static IEnumerable<CodeInstruction> TranspileDynamicApparel(IEnumerable<CodeInstruction> instructions)
        {
            var code = TranspileApparelFlags(instructions).ToList();
            ReplaceCall(code, AccessTools.PropertyGetter(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.WornApparelCount)),
                nameof(VisualApparelCount));
            return code;
        }

        private static IEnumerable<CodeInstruction> TranspileApparelFlags(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            ReplaceCall(code, AccessTools.PropertyGetter(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.WornApparel)),
                nameof(VisualApparel));
            return code;
        }

        private static IEnumerable<CodeInstruction> TranspileAlienApparelPath(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            ReplaceCall(code, AccessTools.PropertyGetter(typeof(Apparel), nameof(Apparel.Wearer)), nameof(VisualWearer));
            return code;
        }

        private static int ReplaceCall(List<CodeInstruction> code, MethodInfo original, string replacement)
        {
            int index = code.FindIndex(instruction => instruction.Calls(original));
            if (index < 0 || code.FindIndex(index + 1, instruction => instruction.Calls(original)) >= 0)
                throw new InvalidOperationException($"Could not isolate the render call to {original}.");

            code[index].opcode = OpCodes.Call;
            code[index].operand = AccessTools.Method(typeof(GlamourRendering), replacement);
            return index;
        }
    }
}
