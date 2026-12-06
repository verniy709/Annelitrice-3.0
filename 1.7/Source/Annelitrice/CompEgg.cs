using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using RimWorld.Planet;

namespace Annelitrice
{
    public class CompEgg : ThingComp
    {
		public override bool AllowStackWith(Thing other)
		{
			return false;
		}
		public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (DebugSettings.ShowDevGizmos)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV:Hatch",
                    action = delegate ()
                    {
                        Hatch();
                    }
                };
            }
        }
        public override void CompTick()
        {
            if (!parent.Spawned || parent.def != AnnelitriceDefOf.Anneli_Pupa)
            {
                return;
            }

            if (eggTime < SpawnTime)
            {
                eggTime++;
                if (eggTime < SpawnTime)
                    return;
            }
            else if (!parent.IsHashIntervalTick(250))
            {
                return;
            }

            TryHatch();
        }
		public void Hatch()
		{
			TryHatch();
		}

		internal bool TryHatch()
		{
			if (!parent.Spawned)
				return false;

			ThingOwner container = parent.GetComp<CompContainPawn>()?.GetDirectlyHeldThings();
			if (!(container?.FirstOrDefault() is Pawn pawn))
			{
				parent.Destroy();
				Messages.Message("NoContainedPawn_Annelitrice".Translate(), MessageTypeDefOf.NeutralEvent, true);
				return false;
			}

			return parent.def == AnnelitriceDefOf.Anneli_Pupa
				? TryHatchPupa(container, pawn)
				: TryHatchEgg(container, pawn);
		}

		private bool TryHatchPupa(ThingOwner container, Pawn pawn)
		{
			IntVec3 pos = parent.Position;
			Map map = parent.Map;

			if (pawn.Dead && !ResurrectionUtility.TryResurrect(pawn))
				return false;
			if (!container.TryDrop(pawn, pos, map, ThingPlaceMode.Near, 1, out _))
				return false;

			if (pawn.Faction != Faction.OfPlayer)
				pawn.SetFaction(Faction.OfPlayer);

			parent.Destroy();
			AnnelitriceDefOf.Anneli_PupationFinish.Spawn(pos, map);
			return true;
		}

		private bool TryHatchEgg(ThingOwner container, Pawn pawn)
		{
			IntVec3 pos = parent.Position;
			Map map = parent.Map;
			Pawn larva = PawnGenerator.GeneratePawn(AnnelitriceDefOf.Anneli_Larva, Faction.OfPlayer);
			ThingOwner larvaContainer = larva.GetComp<CompContainPawn>()?.GetDirectlyHeldThings();

			if (larvaContainer == null
				|| GenSpawn.Spawn(larva, pos, map, WipeMode.VanishOrMoveAside) == null
				|| !container.TryTransferToContainer(pawn, larvaContainer))
			{
				larva.Destroy();
				return false;
			}

			parent.Destroy();
			AnnelitriceDefOf.Anneli_Hatch.Spawn(pos, map);
			return true;
		}

		public override void PostExposeData()
        {
            Scribe_Values.Look(ref eggTime, "eggTime");
		}
        private int eggTime;
        public const int SpawnTime = 30000;

		public static ThingWithComps MakeEgg(Pawn pawn)
		{
			ThingWithComps egg = CreateEggFor(pawn);
			TryContainPawn(egg, pawn);
			return egg;
		}

		internal static bool TryPlaceEgg(Pawn pawn, IntVec3 position, Map map)
		{
			ThingWithComps egg = CreateEggFor(pawn);
			if (!GenPlace.TryPlaceThing(egg, position, map, ThingPlaceMode.Near))
			{
				egg.Destroy();
				return false;
			}

			bool wasSpawned = pawn.Spawned;
			Rot4 rotation = pawn.Rotation;
			if (wasSpawned)
				pawn.DeSpawn();

			if (TryContainPawn(egg, pawn))
				return true;

			egg.Destroy();
			if (wasSpawned)
				GenSpawn.Spawn(pawn, position, map, rotation, WipeMode.VanishOrMoveAside);
			return false;
		}

		private static ThingWithComps CreateEggFor(Pawn pawn)
		{
			ThingDef eggDef = pawn.Faction?.IsPlayer == true
				? AnnelitriceDefOf.Anneli_ColonistEgg
				: AnnelitriceDefOf.Anneli_OutsiderEgg;
			return (ThingWithComps)ThingMaker.MakeThing(eggDef);
		}

		private static bool TryContainPawn(ThingWithComps egg, Pawn pawn)
		{
			if (!egg.GetComp<CompContainPawn>().GetDirectlyHeldThings().TryAddOrTransfer(pawn))
				return false;

			WorldPawns worldPawns = Find.WorldPawns;
			if (worldPawns.Contains(pawn))
				worldPawns.RemovePawn(pawn);
			return true;
		}
		
		public static ThingWithComps MakeEgg()
        {
			Faction AnneliWildFaction = Find.FactionManager.FirstFactionOfDef(AnnelitriceDefOf.Anneli_Faction_Wild);
			ThingWithComps egg = ThingMaker.MakeThing(AnnelitriceDefOf.Anneli_OutsiderEgg) as ThingWithComps;
			Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(AnnelitriceDefOf.Anneli_Wild, AnneliWildFaction, PawnGenerationContext.PlayerStarter, tile: -1, forceGenerateNewPawn: true, allowDead: false, allowDowned: false, canGeneratePawnRelations: false, mustBeCapableOfViolence: false, colonistRelationChanceFactor: 0f, forceAddFreeWarmLayerIfNeeded: false));
			pawn.ideo.SetIdeo(Faction.OfPlayer.ideos.PrimaryIdeo);
			egg.TryGetComp<CompContainPawn>().GetDirectlyHeldThings().TryAdd(pawn);
            return egg;
        }
    }
}
