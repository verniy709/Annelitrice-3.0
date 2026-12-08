using RimWorld;
using Verse;

namespace Annelitrice
{
    [DefOf]
    public static class AnnelitriceDefOf
    {
        public static ThingDef Annelitrice;
        public static ThingDef AnnelitriceLarvaAsAnimal;
        public static ThingDef Anneli_ColonistEgg;
        public static ThingDef Anneli_OutsiderEgg;
        public static ThingDef Anneli_Pupa;
        public static ThingDef Anneli_NutrientSolution;
        public static ApparelLayerDef Anneli_Misc;
        public static BodyPartGroupDef Feet;
        public static BodyPartGroupDef Neck;
        public static BodyPartGroupDef Waist;
        public static KeyBindingDef Anneli_Glamour;
        public static KeyBindingDef Anneli_StoredPawns;

        public static HediffDef Anneli_Regeneration;
        public static FactionDef Anneli_Faction_Wild;
        public static PawnKindDef Anneli_Player;
        public static PawnKindDef Anneli_Wild;
        public static PawnKindDef Anneli_Larva;
        public static AbilityDef Anneli_Infest;
        public static JobDef Anneli_UseNutrientSolution;

        public static EffecterDef Anneli_Hatch;
        public static EffecterDef Anneli_PupationStart;
        public static EffecterDef Anneli_PupationFinish;
        public static SoundDef Anneli_Sound_AudienceLaugh1;
        public static SoundDef Anneli_Sound_AudienceLaugh2;
        public static SoundDef Anneli_Sound_AudienceLaugh3;

        internal static ThingDef AnnelitriceCorpse => Annelitrice.race.corpseDef;
        internal static ThingDef LarvaCorpse => AnnelitriceLarvaAsAnimal.race.corpseDef;
    }
}
