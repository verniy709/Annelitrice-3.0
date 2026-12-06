using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Annelitrice
{
	public class JobDriver_UseNutrientSolution : JobDriver
	{
		private ThingWithComps Target
		{
			get
			{
				return (ThingWithComps)job.GetTarget(TargetIndex.A).Thing;
			}
		}
		private Thing Item
		{
			get
			{
				return job.GetTarget(TargetIndex.B).Thing;
			}
		}
		public override bool TryMakePreToilReservations(bool errorOnFailed)
		{
			return pawn.Reserve(Target, job, 1, -1, null, errorOnFailed) && pawn.Reserve(Item, job, 1, -1, null, errorOnFailed);
		}
		protected override IEnumerable<Toil> MakeNewToils()
		{
			yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B).FailOnDespawnedOrNull(TargetIndex.A);
			yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, false, false, true);
			yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.A);
			Toil toil = Toils_General.Wait(600, TargetIndex.None);
			toil.WithProgressBarToilDelay(TargetIndex.A, false, -0.5f);
			toil.FailOnDespawnedOrNull(TargetIndex.A);
			toil.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
			toil.tickAction = delegate ()
			{
				CompUsable compUsable = Item.TryGetComp<CompUsable>();
				if (compUsable != null && warmupMote == null && compUsable.Props.warmupMote != null)
				{
					warmupMote = MoteMaker.MakeAttachedOverlay(Target, compUsable.Props.warmupMote, Vector3.zero, 1f, -1f);
				}
				Mote mote = warmupMote;
				if (mote == null)
				{
					return;
				}
				mote.Maintain();
			};
			yield return toil;
			yield return Toils_General.Do(ApplySolution);
		}

		private void ApplySolution()
		{
			ThingWithComps target = Target;
			Thing solution = Item;
			if (target?.Spawned != true || solution == null || solution.Destroyed || pawn.carryTracker.CarriedThing != solution)
			{
				EndJobWith(JobCondition.Incompletable);
				return;
			}

			IntVec3 position = target.Position;
			Map map = target.Map;
			Corpse corpse = target as Corpse;
			bool succeeded = target.TryGetComp<CompEgg>() is CompEgg egg
				? egg.TryHatch()
				: corpse?.InnerPawn != null
					&& (corpse.def == AnnelitriceDefOf.AnnelitriceCorpse || corpse.def == AnnelitriceDefOf.LarvaCorpse)
					&& ResurrectionUtility.TryResurrectWithSideEffects(corpse.InnerPawn);
			if (!succeeded)
			{
				EndJobWith(JobCondition.Incompletable);
				return;
			}

			solution.SplitOff(1).Destroy(DestroyMode.Vanish);
			SoundDefOf.MechSerumUsed.PlayOneShot(SoundInfo.InMap(new TargetInfo(position, map), MaintenanceType.None));
			if (corpse != null)
				MoteMaker.MakeStaticMote(position, map, ThingDefOf.Mote_ResurrectFlash, 1f);
		}

		private Mote warmupMote;
	}
}
