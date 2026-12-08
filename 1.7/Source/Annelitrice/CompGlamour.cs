using System;
using System.Collections.Generic;
using System.Linq;
using NareisLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    public sealed class CompGlamour : ThingComp
    {
        private List<string> selectedLooks = new List<string>();
        private Dictionary<string, Color> lookTints = new Dictionary<string, Color>();
        private Dictionary<string, int> lookVariantSeeds = new Dictionary<string, int>();
        private Color pickerColor = Color.white;
        private bool useDefaultColor = true;
        private bool hideEquippedApparel;
        private readonly List<Apparel> lastWorn = new List<Apparel>();
        private readonly List<Apparel> visualApparel = new List<Apparel>();
        private readonly List<Apparel> glamourApparel = new List<Apparel>();
        private bool outfitResolved;

        internal Pawn Pawn => (Pawn)parent;
        internal IReadOnlyList<string> SelectedLooks => selectedLooks;
        internal bool HideEquippedApparel => hideEquippedApparel;
        internal Color PickerColor => pickerColor;
        internal bool UseDefaultColor => useDefaultColor;
        internal IReadOnlyList<Apparel> GlamourApparel => glamourApparel;

        internal static bool TryGetPlan(Pawn pawn, out Dictionary<string, MultiTexDef> plan)
        {
            plan = null;
            return ModStaticMethod.AllLevelsLoaded
                && ThisModData.RacePlansDatabase.TryGetValue(pawn.def.defName, out RenderPlanDef racePlan)
                && ThisModData.DefAndKeyDatabase.TryGetValue(racePlan.defName, out plan);
        }

        internal static string ApparelKey(ThingDef apparelDef) => typeof(ThingDef) + "_" + apparelDef.defName;

        internal static ThingDef ApparelFor(MultiTexDef look)
        {
            if (look?.originalDefClass != typeof(ThingDef) || look.levels.NullOrEmpty())
                return null;

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(look.originalDef);
            if (def?.apparel == null || def.IsWeapon || def.apparel.layers.NullOrEmpty())
                return null;

            string path = look.path?.TrimEnd('/', '\\');
            bool placeholder = string.Equals(path, "Anneli_Null", StringComparison.OrdinalIgnoreCase);
            bool usesOriginal = look.renderOriginTex && !def.apparel.wornGraphicPath.NullOrEmpty()
                && !def.apparel.wornGraphicPath.StartsWith("Anneli_Null", StringComparison.OrdinalIgnoreCase);
            return !placeholder || usesOriginal ? def : null;
        }

        internal static bool Conflicts(ThingDef first, ThingDef second, BodyDef body)
        {
            return first == second || !ApparelUtility.CanWearTogether(first, second, body);
        }

        internal Color? TintForLook(string look)
        {
            return lookTints.TryGetValue(look, out Color color) ? color : null;
        }

        internal GlamourPreset CapturePreset()
        {
            return new GlamourPreset(Pawn.LabelShortCap,
                selectedLooks.Select(name => new GlamourPreset.Look(name, TintForLook(name), VariantSeedForLook(name))),
                hideEquippedApparel, pickerColor, useDefaultColor);
        }

        internal GlamourPreset CaptureAllApparel(out int skipped)
        {
            var looks = new List<GlamourPreset.Look>();
            var occupied = new List<ThingDef>();
            skipped = 0;
            if (TryGetPlan(Pawn, out Dictionary<string, MultiTexDef> plan))
            {
                var byName = new Dictionary<string, MultiTexDef>(StringComparer.Ordinal);
                foreach (MultiTexDef entry in plan.Values)
                    byName[entry.defName] = entry;

                BodyDef body = Pawn.RaceProps.body;
                foreach (string name in selectedLooks)
                {
                    byName.TryGetValue(name, out MultiTexDef look);
                    ThingDef def = ApparelFor(look);
                    if (def == null || occupied.Any(existing => Conflicts(existing, def, body)))
                    {
                        skipped++;
                        continue;
                    }

                    occupied.Add(def);
                    looks.Add(new GlamourPreset.Look(name, TintForLook(name), VariantSeedForLook(name)));
                }

                foreach (Apparel item in Pawn.apparel.WornApparel)
                {
                    if (!plan.TryGetValue(ApparelKey(item.def), out MultiTexDef look) || ApparelFor(look) == null
                        || occupied.Any(existing => Conflicts(existing, item.def, body)))
                    {
                        skipped++;
                        continue;
                    }

                    occupied.Add(item.def);
                    int seed = GlamourRendering.EquippedVariantSeed(Pawn, look, item.def);
                    looks.Add(new GlamourPreset.Look(look.defName, item.DrawColor, seed));
                }
            }

            return new GlamourPreset(Pawn.LabelShortCap, looks, true, pickerColor, useDefaultColor);
        }

        internal int VariantSeedForLook(string name)
        {
            return lookVariantSeeds.TryGetValue(name, out int seed) ? seed : GlamourRendering.DefaultVariantSeed(Pawn, name);
        }

        internal bool TryRerollVariant(MultiTexDef look)
        {
            if (!selectedLooks.Contains(look.defName) || !GlamourRendering.HasTextureVariants(look))
                return false;

            string[] current = GlamourRendering.ResolveVariantKeys(look, VariantSeedForLook(look.defName));
            for (int attempt = 0; attempt < 32; attempt++)
            {
                int seed = Rand.Int;
                if (current.SequenceEqual(GlamourRendering.ResolveVariantKeys(look, seed)))
                    continue;

                lookVariantSeeds[look.defName] = seed;
                InvalidateGraphics();
                return true;
            }
            return false;
        }

        internal bool TryApplyPreset(GlamourPreset preset, out int skipped)
        {
            skipped = preset.Looks.Count;
            if (!TryGetPlan(Pawn, out Dictionary<string, MultiTexDef> plan))
                return false;

            var available = new Dictionary<string, MultiTexDef>(StringComparer.Ordinal);
            foreach (MultiTexDef look in plan.Values)
                available[look.defName] = look;

            var apparel = new List<ThingDef>();
            var names = new List<string>();
            var tints = new Dictionary<string, Color>();
            var seeds = new Dictionary<string, int>();
            BodyDef body = Pawn.RaceProps.body;
            foreach (GlamourPreset.Look look in preset.Looks)
            {
                if (!available.TryGetValue(look.DefName, out MultiTexDef entry))
                    continue;
                ThingDef def = ApparelFor(entry);
                if (def == null || apparel.Any(existing => Conflicts(existing, def, body)))
                    continue;

                apparel.Add(def);
                names.Add(look.DefName);
                if (look.Tint.HasValue)
                    tints.Add(look.DefName, look.Tint.Value);
                if (look.VariantSeed.HasValue || GlamourRendering.HasTextureVariants(entry))
                    seeds.Add(look.DefName, look.VariantSeed ?? Rand.Int);
            }

            skipped -= names.Count;
            if (names.Count == 0 && skipped != 0)
                return false;

            selectedLooks = names;
            lookTints = tints;
            lookVariantSeeds = seeds;
            hideEquippedApparel = preset.HideEquipped;
            pickerColor = preset.PickerColor;
            useDefaultColor = preset.UseDefaultColor;
            InvalidateOutfit();
            return true;
        }

        internal void ToggleLook(MultiTexDef look, IEnumerable<string> conflicts)
        {
            if (selectedLooks.Remove(look.defName))
            {
                lookTints.Remove(look.defName);
                lookVariantSeeds.Remove(look.defName);
            }
            else
            {
                // The caller supplies the overlapping looks from the same resolved plan.
                foreach (string conflict in conflicts)
                {
                    selectedLooks.Remove(conflict);
                    lookTints.Remove(conflict);
                    lookVariantSeeds.Remove(conflict);
                }
                selectedLooks.Add(look.defName);
                if (!useDefaultColor)
                    lookTints[look.defName] = pickerColor;
                if (GlamourRendering.HasTextureVariants(look))
                    lookVariantSeeds[look.defName] = Rand.Int;
            }
            InvalidateOutfit();
        }

        internal void SetPickerColor(Color color, bool defaultColor, string look, ThingDef apparel)
        {
            pickerColor = color;
            useDefaultColor = defaultColor;
            Color? tint = defaultColor ? null : color;
            if (look == null || TintForLook(look) == tint)
                return;

            if (tint.HasValue)
                lookTints[look] = tint.Value;
            else
                lookTints.Remove(look);

            Apparel proxy = glamourApparel.Find(item => item.def == apparel);
            if (proxy != null)
                GlamourRendering.SetVisualTint(proxy, tint);
            InvalidateGraphics();
        }

        internal void SetHideEquipped(bool hideEquipped)
        {
            hideEquippedApparel = hideEquipped;
            InvalidateOutfit();
        }

        internal void UseEquippedGear()
        {
            selectedLooks.Clear();
            lookTints.Clear();
            lookVariantSeeds.Clear();
            hideEquippedApparel = false;
            InvalidateOutfit();
        }

        private void InvalidateOutfit()
        {
            outfitResolved = false;
            InvalidateGraphics();
        }

        private void InvalidateGraphics() => Pawn.Drawer.renderer.SetAllGraphicsDirty();

        internal List<Apparel> VisualApparelFor(List<Apparel> worn)
        {
            if ((!hideEquippedApparel && selectedLooks.Count == 0) || !ModStaticMethod.AllLevelsLoaded)
                return worn;

            if (!outfitResolved || !SameApparel(worn))
                ResolveOutfit(worn);

            return hideEquippedApparel || glamourApparel.Count > 0 ? visualApparel : worn;
        }

        private bool SameApparel(List<Apparel> worn)
        {
            if (lastWorn.Count != worn.Count)
                return false;

            for (int i = 0; i < worn.Count; i++)
                if (!ReferenceEquals(worn[i], lastWorn[i]))
                    return false;

            return true;
        }

        private void ResolveOutfit(List<Apparel> worn)
        {
            outfitResolved = true;
            lastWorn.Clear();
            lastWorn.AddRange(worn);
            glamourApparel.Clear();
            visualApparel.Clear();
            if (!TryGetPlan(Pawn, out Dictionary<string, MultiTexDef> plan))
                return;

            var chosen = new HashSet<string>(selectedLooks);
            var body = Pawn.RaceProps.body;
            foreach (MultiTexDef look in plan.Values)
            {
                if (!chosen.Contains(look.defName))
                    continue;

                ThingDef def = ApparelFor(look);
                if (def == null || glamourApparel.Any(item => Conflicts(item.def, def, body)))
                    continue;

                try
                {
                    glamourApparel.Add(GlamourRendering.MakeVisualApparel(Pawn, def, TintForLook(look.defName)));
                }
                catch (Exception exception)
                {
                    Log.ErrorOnce($"[Annelitrice] Could not create Glamour apparel {def.defName}: {exception}",
                        GenText.StableStringHash("Anneli.Glamour." + def.defName));
                }
            }

            if (!hideEquippedApparel)
                visualApparel.AddRange(worn.Where(real => glamourApparel.All(look => !Conflicts(look.def, real.def, body))));
            visualApparel.AddRange(glamourApparel);
            // Keep the tracker draw order for equipped items that share a layer.
            var ordered = visualApparel.OrderBy(item => item.def.apparel.LastLayer.drawOrder).ToList();
            visualApparel.Clear();
            visualApparel.AddRange(ordered);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref selectedLooks, "annelitriceGlamourLooks", LookMode.Value);
            Scribe_Collections.Look(ref lookTints, "annelitriceGlamourLookTints", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref lookVariantSeeds, "annelitriceGlamourVariantSeeds", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref pickerColor, "annelitriceGlamourPickerColor", Color.white);
            Scribe_Values.Look(ref useDefaultColor, "annelitriceGlamourUseDefaultColor", true);
            Scribe_Values.Look(ref hideEquippedApparel, "annelitriceGlamourHideEquipped");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                selectedLooks ??= new List<string>();
                lookTints ??= new Dictionary<string, Color>();
                lookVariantSeeds ??= new Dictionary<string, int>();
                outfitResolved = false;
            }
        }

        internal static CompGlamour ForTarget(Thing target)
        {
            if (target?.Spawned != true)
                return null;

            Pawn pawn = target switch
            {
                Pawn { Dead: false } living => living,
                Corpse corpse => corpse.InnerPawn,
                _ => null
            };
            return pawn != null && pawn.def == AnnelitriceDefOf.Annelitrice && pawn.apparel != null
                ? pawn.GetComp<CompGlamour>() : null;
        }

        internal static Command_Action CommandFor(Thing target)
        {
            if (!GlamourRendering.Installed || (target is Pawn && Find.Selector?.NumSelected != 1))
                return null;

            CompGlamour glamour = ForTarget(target);
            if (glamour == null || !TryGetPlan(glamour.Pawn, out _))
                return null;

            return new Command_Action
            {
                defaultLabel = "Anneli.Glamour".Translate(),
                defaultDesc = "Anneli.Glamour.Description".Translate(),
                hotKey = AnnelitriceDefOf.Anneli_Glamour,
                icon = ContentFinder<Texture2D>.Get("Anneli_Building/OutfitStand_SwapApparelGizmoIcon"),
                action = () =>
                {
                    if (ForTarget(target) != glamour)
                        return;

                    if (Find.WindowStack.WindowOfType<GlamourWindow>() is GlamourWindow open)
                    {
                        open.ShowTarget(target);
                        return;
                    }
                    Find.WindowStack.Add(new GlamourWindow(glamour, target));
                }
            };
        }
    }
}
