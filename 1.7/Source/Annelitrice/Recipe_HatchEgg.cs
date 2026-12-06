using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;

namespace Annelitrice
{
	class Recipe_HatchEgg : RecipeWorker
	{
		public override void Notify_IterationCompleted(Pawn pawn, List<Thing> ingredients)
		{
			base.Notify_IterationCompleted(pawn, ingredients);

			Thing egg = ingredients.FirstOrDefault(thing =>
				thing.def == AnnelitriceDefOf.Anneli_ColonistEgg ||
				thing.def == AnnelitriceDefOf.Anneli_OutsiderEgg);

			if (egg == null)
			{
				Log.Error("No egg found in ingredients.");
				return;
			}

			CompContainPawn eggContainer = egg.TryGetComp<CompContainPawn>();
			Pawn containedPawn = eggContainer.GetDirectlyHeldThings().FirstOrDefault() as Pawn;

			if (containedPawn == null)
			{
				return;
			}

			IntVec3 pos = pawn.Position;
			Map map = pawn.Map;
			Pawn larva = PawnGenerator.GeneratePawn(AnnelitriceDefOf.Anneli_Larva, Faction.OfPlayer);
			CompContainPawn larvaContainer = larva.GetComp<CompContainPawn>();
			eggContainer.GetDirectlyHeldThings().TryTransferAllToContainer(larvaContainer.GetDirectlyHeldThings());
			GenSpawn.Spawn(larva, pos, map, WipeMode.VanishOrMoveAside);
			AnnelitriceDefOf.Anneli_Hatch.Spawn(pos, map);
		}
	}
}
