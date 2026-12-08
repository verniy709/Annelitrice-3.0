using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace Annelitrice
{
    public class CompStoredPawnsAccess : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (parent.Spawned)
                yield return CreateCommand(parent);
        }

        internal static Command_Action CreateCommand(Thing source, Thing focus = null)
        {
            return new Command_Action
            {
                defaultLabel = "Anneli.StoredPawns.Title".Translate(),
                defaultDesc = "Anneli.StoredPawns.CommandDesc".Translate(),
                icon = TexButton.Search,
                hotKey = AnnelitriceDefOf.Anneli_StoredPawns,
                action = () =>
                {
                    if (!source.Spawned)
                        return;

                    Find.WindowStack.TryRemove(typeof(StoredPawnsWindow), doCloseSound: false);
                    Find.WindowStack.Add(new StoredPawnsWindow(source.Map, focus));
                }
            };
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.GetGizmos))]
    internal static class AnnelitriceCorpseGizmos
    {
        private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Corpse __instance)
        {
            foreach (Gizmo gizmo in __result)
                yield return gizmo;

            if (!__instance.Spawned || __instance.InnerPawn?.def != AnnelitriceDefOf.Annelitrice)
                yield break;

            yield return CompStoredPawnsAccess.CreateCommand(__instance, __instance);
            Command_Action glamour = CompGlamour.CommandFor(__instance);
            if (glamour != null)
                yield return glamour;
        }
    }
}
