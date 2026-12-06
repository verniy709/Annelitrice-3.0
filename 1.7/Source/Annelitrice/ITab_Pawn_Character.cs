using RimWorld;
using System.Linq;
using UnityEngine;
using Verse;

namespace Annelitrice
{
    public class ITab_Pawn_Character : ITab
    {
		private Pawn PawnToShowInfoAbout
		{
			get
			{
				return SelThing?.TryGetComp<CompContainPawn>()?.GetDirectlyHeldThings()?.FirstOrDefault() as Pawn;
			}
		}
		public override bool IsVisible
		{
			get
			{
				return PawnToShowInfoAbout != null;
			}
		}
		public ITab_Pawn_Character()
		{
			this.labelKey = "TabCharacter_Annelitrice".Translate();
			this.tutorTag = "Character_Annelitrice".Translate();
		}
		protected override void UpdateSize()
		{
			base.UpdateSize();
			Pawn pawn = PawnToShowInfoAbout;
			if (pawn != null)
				this.size = CharacterCardUtility.PawnCardSize(pawn) + new Vector2(17f, 17f) * 2f;
		}
		protected override void FillTab()
		{
			Pawn pawn = PawnToShowInfoAbout;
			if (pawn == null)
				return;

			this.UpdateSize();
			Vector2 vector = CharacterCardUtility.PawnCardSize(pawn);
			CharacterCardUtility.DrawCharacterCard(new Rect(17f, 17f, vector.x, vector.y), pawn, null, default(Rect), true);
		}
	}
}
