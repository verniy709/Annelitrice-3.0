using System.Collections.Generic;
using Verse;
using RimWorld;

namespace Annelitrice
{
	class Recipe_ResurrectCorpse : RecipeWorker
	{
		public override void ConsumeIngredient(Thing ingredient, RecipeDef recipe, Map map)
		{
			// RimWorld normally consumes ingredients before calling Notify_IterationCompleted.
			if (!(ingredient is Corpse) && !IsNutrientSolution(ingredient))
			{
				base.ConsumeIngredient(ingredient, recipe, map);
			}
		}

		public override void Notify_IterationCompleted(Pawn pawn, List<Thing> ingredients)
		{
			Corpse corpse = ingredients.Find(t => t is Corpse && t.def == AnnelitriceDefOf.AnnelitriceCorpse) as Corpse;
			Thing solution = ingredients.Find(t => IsNutrientSolution(t) && !t.Destroyed);
			if (corpse?.InnerPawn == null || corpse.Destroyed || solution == null)
			{
				Messages.Message("NotResurrectingPawn_Annelitrice".Translate(), MessageTypeDefOf.NeutralEvent, true);
				return;
			}

			if (ResurrectionUtility.TryResurrectWithSideEffects(corpse.InnerPawn))
				solution.SplitOff(1).Destroy();
		}

		private static bool IsNutrientSolution(Thing thing) => thing != null && thing.def == AnnelitriceDefOf.Anneli_NutrientSolution;
	}
}
