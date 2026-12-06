using HarmonyLib;
using Verse;

namespace Annelitrice.HarmonyPatches
{
	[HarmonyPatch(typeof(SubEffecter_SprayerTriggered), nameof(SubEffecter_SprayerTriggered.SubTrigger))]
	internal static class Patch_AnnelitriceFishingRodMote
	{
		[HarmonyPrefix]
		private static bool Prefix(SubEffecter_SprayerTriggered __instance, TargetInfo __0)
		{
			return !(__0.Thing is Pawn pawn
				&& pawn.def == AnnelitriceDefOf.Annelitrice
				&& __instance.parent?.def?.defName == "Fishing"
				&& __instance.def.moteDef?.defName == "Mote_FishingRod");
		}
	}

	[HarmonyPatch(typeof(SubEffecter_InteractSymbol), nameof(SubEffecter_InteractSymbol.SubEffectTick))]
	internal static class Patch_AnnelitriceCleaningMote
	{
		[HarmonyPrefix]
		private static bool Prefix(SubEffecter_InteractSymbol __instance, TargetInfo __0)
		{
			return !(__0.Thing is Pawn pawn
				&& pawn.def == AnnelitriceDefOf.Annelitrice
				&& __instance.parent?.def?.defName == "Clean"
				&& __instance.def.moteDef?.defName == "Mote_Clean");
		}
	}
}
