using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Annelitrice
{
    internal readonly record struct GlamourSlot(ApparelLayerDef Layer, GlamourSlot.Area Coverage)
    {
        internal enum Area { General, Top, Legs, Feet, Eyes, Neck, Waist }

        internal static readonly (int Group, (string Code, string Layer, Area Coverage)[] Slots)[] ReferenceRows =
        {
            (0, new[] { ("6A", "Overhead", Area.General), ("6B", "EyeCover", Area.Eyes), ("6C", "EyeCover", Area.Neck) }),
            (1, new[] { ("1A", "OnSkin", Area.Top), ("1B", "OnSkin", Area.Legs), ("1C", "OnSkin", Area.Feet) }),
            (1, new[] { ("2A", "Middle", Area.Top), ("2B", "Middle", Area.Legs), ("2C", "Middle", Area.Feet) }),
            (1, new[] { ("3", "Shell", Area.General), ("4", "Anneli_Armor", Area.General) }),
            (1, new[] { ("5A", "Anneli_Tactical", Area.General), ("5B", "Anneli_Knee", Area.General), ("5C", "Anneli_Hand", Area.General) }),
            (2, new[] { ("7", "Anneli_Bag", Area.General), ("Belt", "Belt", Area.General) }),
            (2, new[] { ("8A", "Anneli_Misc", Area.Waist), ("8B", "Anneli_Misc", Area.Neck), ("8C", "Anneli_Misc", Area.Top) })
        };
        private static readonly Dictionary<(string, Area), string> Codes = ReferenceRows.SelectMany(row => row.Slots)
            .ToDictionary(slot => (slot.Layer, slot.Coverage), slot => slot.Code);

        internal string Code => Codes.TryGetValue((Layer.defName, Coverage), out string code) && code != "Belt" ? code : null;

        internal string FullLabel => Code == null ? Label : Code + " " + Label;

        internal string TileLabel => Code != null && Coverage != Area.General
            ? Code + " " + ("Anneli.Glamour.Area." + Coverage).Translate()
            : FullLabel;

        internal string Label
        {
            get
            {
                string key = "Anneli.Glamour.Layer." + Layer.defName;
                string layerName = key.TryTranslate(out TaggedString translation) ? translation.ToString() : Layer.LabelCap.ToString();
                return Coverage == Area.General
                    ? layerName
                    : "Anneli.Glamour.LayerArea".Translate(layerName, ("Anneli.Glamour.Area." + Coverage).Translate()).ToString();
            }
        }

        internal static IEnumerable<GlamourSlot> For(ThingDef apparel)
        {
            var groups = apparel.apparel.bodyPartGroups;
            foreach (ApparelLayerDef layer in apparel.apparel.layers)
            {
                bool assigned = false;
                if (layer == ApparelLayerDefOf.OnSkin || layer == ApparelLayerDefOf.Middle)
                {
                    if (groups.Contains(BodyPartGroupDefOf.Torso))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Top);
                    }
                    if (groups.Contains(BodyPartGroupDefOf.Legs))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Legs);
                    }
                    if (groups.Contains(AnnelitriceDefOf.Feet))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Feet);
                    }
                }
                else if (layer == ApparelLayerDefOf.EyeCover)
                {
                    if (groups.Contains(BodyPartGroupDefOf.Eyes) || groups.Contains(BodyPartGroupDefOf.FullHead))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Eyes);
                    }
                    if (groups.Contains(AnnelitriceDefOf.Neck))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Neck);
                    }
                }
                else if (layer == AnnelitriceDefOf.Anneli_Misc)
                {
                    if (groups.Contains(AnnelitriceDefOf.Waist))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Waist);
                    }
                    if (groups.Contains(AnnelitriceDefOf.Neck))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Neck);
                    }
                    if (groups.Contains(BodyPartGroupDefOf.Torso))
                    {
                        assigned = true;
                        yield return new GlamourSlot(layer, Area.Top);
                    }
                }

                if (!assigned)
                    yield return new GlamourSlot(layer, Area.General);
            }
        }
    }
}
