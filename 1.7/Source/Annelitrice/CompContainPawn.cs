using System.Collections.Generic;
using Verse;

namespace Annelitrice
{
	public class CompContainPawn : ThingComp, IThingHolder
	{
		public CompContainPawn()
		{
			innerContainer = new ThingOwner<Pawn>(this, true, LookMode.Deep);
		}
		public void GetChildHolders(List<IThingHolder> outChildren)
		{
			ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
		}

		public ThingOwner GetDirectlyHeldThings()
		{
			return innerContainer;
		}

		public Pawn ContainedPawn => innerContainer?.Count > 0 ? innerContainer[0] : null;

		public override IEnumerable<Gizmo> CompGetGizmosExtra()
		{
			if (parent.Spawned)
				yield return CompStoredPawnsAccess.CreateCommand(parent, parent);
		}

        public override void PostExposeData()
        {
			Scribe_Deep.Look(ref innerContainer, "CompContainPawn_innerContainer", new object[] { this });
		}
		private ThingOwner<Pawn> innerContainer;
	}
}
