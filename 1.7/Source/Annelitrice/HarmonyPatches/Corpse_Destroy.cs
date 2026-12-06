using HarmonyLib;
using System;
using System.Linq;
using Verse;

namespace Annelitrice.HarmonyPatches
{
	[HarmonyPatch(typeof(RecipeWorker), "ConsumeIngredient")]
	public static class Patch_RecipeWorker_ConsumeIngredient
	{
		[ThreadStatic]
		private static int butcherCorpseDepth;

		public static bool IsButcheringCorpse => butcherCorpseDepth > 0;

		[HarmonyPrefix]
		public static void Prefix(Thing ingredient, RecipeDef recipe, out bool __state)
		{
			__state = ingredient is Corpse && recipe?.defName == "ButcherCorpseFlesh"
				&& ModsConfig.IsActive("Verniy709.Annelitrice3.0.Retheme.DarkSouls");
			if (__state)
			{
				butcherCorpseDepth++;
			}
		}

		[HarmonyFinalizer]
		public static Exception Finalizer(Exception __exception, bool __state)
		{
			if (__state)
			{
				butcherCorpseDepth--;
			}
			return __exception;
		}
	}

	[HarmonyPatch(typeof(Corpse), "Destroy")]
	public static class Patch_Corpse_Destroy
	{
		public static Pawn GetContainedPawn(Pawn larva)
		{
			ThingOwner heldThings = larva.TryGetComp<CompContainPawn>()?.GetDirectlyHeldThings();
			return heldThings == null ? null : heldThings.FirstOrDefault() as Pawn;
		}

		[HarmonyPrefix]
		public static void Prefix(Corpse __instance)
		{
			if (Patch_RecipeWorker_ConsumeIngredient.IsButcheringCorpse)
			{
				return;
			}

			if (__instance.InnerPawn != null && __instance.InnerPawn.def == AnnelitriceDefOf.Annelitrice && __instance.Spawned && !__instance.InnerPawn.IsShambler && !(__instance is UnnaturalCorpse))
			{
				CompEgg.TryPlaceEgg(__instance.InnerPawn, __instance.PositionHeld, __instance.MapHeld);
			}
			if (__instance.InnerPawn != null && __instance.InnerPawn.def == AnnelitriceDefOf.AnnelitriceLarvaAsAnimal && __instance.Spawned)
			{
				Pawn containedPawn = GetContainedPawn(__instance.InnerPawn);
				if (containedPawn != null)
				{
					CompEgg.TryPlaceEgg(containedPawn, __instance.PositionHeld, __instance.MapHeld);
				}
			}
		}
	}
	[HarmonyPatch(typeof(Pawn), "Destroy")]
	public static class Patch_Pawn_Destroy
	{
		[HarmonyPrefix]
		public static bool Prefix(Pawn __instance)
		{
			if (Patch_RecipeWorker_ConsumeIngredient.IsButcheringCorpse)
			{
				return true;
			}

			if (__instance.Corpse is null && __instance.def == AnnelitriceDefOf.Annelitrice && __instance.Spawned && !__instance.IsShambler && !__instance.IsAwokenCorpse)
			{
				// Destroy would remove this pawn from the egg. A successful conversion takes its place.
				return !CompEgg.TryPlaceEgg(__instance, __instance.Position, __instance.Map);
			}
			if (__instance.Corpse is null && __instance.def == AnnelitriceDefOf.AnnelitriceLarvaAsAnimal && __instance.Spawned)
			{
				Pawn containedPawn = Patch_Corpse_Destroy.GetContainedPawn(__instance);
				if (containedPawn != null)
				{
					CompEgg.TryPlaceEgg(containedPawn, __instance.PositionHeld, __instance.MapHeld);
				}
			}
			return true;
		}
	}
}
