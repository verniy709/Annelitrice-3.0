using HarmonyLib;
using Verse;
using UnityEngine;

namespace Annelitrice.HarmonyPatches
{

	[HarmonyPatch(typeof(PawnRenderUtility), "DrawEquipmentAiming")]
	[HarmonyBefore("com.yayo.yayoAni")]
	[HarmonyAfter("local.labormotion")]
	public static class Patch_PawnRenderUtility_DrawEquipmentAiming
	{
		public static float northZOffset = 0.23f;
		public static float eastZOffset = 0.23f;
		public static float southZOffset = 0.23f;
		public static float westZOffset = 0.23f;
		public static float northXOffset = 0.0f;
		public static float eastXOffset = -0.1f;

		public static float southXOffset = 0.0f;
		public static float westXOffset = 0.1f;

		public static Pawn GetPawnAsEquipmentUser(this Thing thing)
		{
			return (thing?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
		}

		public static void Prefix(Thing eq, ref Vector3 drawLoc)
		{
			drawLoc += OffsetFor(eq);
		}

		internal static Vector3 OffsetFor(Thing eq)
		{
			Pawn pawn = eq.GetPawnAsEquipmentUser();
			if (pawn == null || pawn.def != AnnelitriceDefOf.Annelitrice || pawn.CurJob?.def.neverShowWeapon != false)
				return Vector3.zero;

			if (pawn.Rotation == Rot4.North)
				return new Vector3(northXOffset, 0f, northZOffset);
			if (pawn.Rotation == Rot4.East)
				return new Vector3(eastXOffset, 0f, eastZOffset);
			if (pawn.Rotation == Rot4.South)
				return new Vector3(southXOffset, 0f, southZOffset);
			if (pawn.Rotation == Rot4.West)
				return new Vector3(westXOffset, 0f, westZOffset);

			return Vector3.zero;
		}
	}
}

