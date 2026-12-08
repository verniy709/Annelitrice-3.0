using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Annelitrice.HarmonyPatches
{
    internal static class LaborMotionWeaponOffsets
    {
        private const string PatchId = "Annelitrice.LaborMotionWeaponOffsets";
        private static readonly MethodInfo DrawMeshMethod = AccessTools.DeclaredMethod(typeof(Graphics),
            nameof(Graphics.DrawMesh), new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(int) });
        private static Action<Thing, Matrix4x4, bool, float, float, float, float> recordHands;

        internal static void Install()
        {
            Type hands = AccessTools.TypeByName("LaborMotion.HandsCompatibility");
            if (hands == null)
                return;

            var harmony = new Harmony(PatchId);
            try
            {
                Assembly assembly = hands.Assembly;
                recordHands = FindMethod(assembly, "HandsCompatibility", "Record",
                        typeof(Thing), typeof(Matrix4x4), typeof(bool), typeof(float), typeof(float), typeof(float), typeof(float))
                    .CreateDelegate<Action<Thing, Matrix4x4, bool, float, float, float, float>>();

                // These renderers draw their own meshes instead of using the vanilla aiming draw.
                MethodInfo[] emitters =
                {
                    FindMethod(assembly, "WeaponIdleRenderer", "DrawWeaponCore", typeof(Thing), typeof(Vector3?)),
                    FindMethod(assembly, "MeleeGrip", "DrawMesh", typeof(Thing), typeof(Pawn), typeof(Vector3),
                        typeof(float), typeof(Mesh), typeof(float), typeof(float)),
                    FindMethod(assembly, "ExecutionMotion", "DrawHeld", typeof(Thing), typeof(Vector3), typeof(float),
                        typeof(float), typeof(float)),
                    FindMethod(assembly, "BowMotion", "DrawWeapon", typeof(Thing), typeof(Vector3)),
                    FindMethod(assembly, "GunReloadMotion", "DrawWeapon", typeof(Thing), typeof(Vector3)),
                    FindMethod(assembly, "MountedAim", "DrawBow", typeof(Thing), typeof(Vector3), typeof(float)),
                    FindMethod(assembly, "MountedIdle", "DrawRanged", typeof(Thing), typeof(Vector3), typeof(float))
                };
                var transpiler = new HarmonyMethod(AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(OffsetDraw)));
                foreach (MethodInfo emitter in emitters)
                    harmony.Patch(emitter, transpiler: transpiler);

                harmony.Patch(FindMethod(assembly, "MountedCombat", "DrawWeapon", typeof(Thing)),
                    transpiler: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(OffsetMountedDraw))));
            }
            catch (Exception exception)
            {
                harmony.UnpatchAll(PatchId);
                Log.Warning("[Annelitrice] LaborMotion weapon offsets are unavailable: " + exception.GetBaseException().Message);
            }
        }

        private static MethodInfo FindMethod(Assembly assembly, string type, string method, params Type[] parameters)
        {
            Type owner = assembly.GetType("LaborMotion." + type, throwOnError: true);
            return AccessTools.DeclaredMethod(owner, method, parameters) ?? throw new MissingMethodException(owner.FullName, method);
        }

        private static IEnumerable<CodeInstruction> OffsetDraw(IEnumerable<CodeInstruction> instructions, ILGenerator generator,
            MethodBase original)
        {
            var code = instructions.ToList();
            if (!code.Any(instruction => instruction.Calls(DrawMeshMethod))
                || code.Count(instruction => instruction.Calls(recordHands.Method)) != 1)
                throw new InvalidOperationException($"Expected a weapon mesh and hand placement in {original.DeclaringType?.Name}.{original.Name}.");

            LocalBuilder layer = generator.DeclareLocal(typeof(int));
            LocalBuilder material = generator.DeclareLocal(typeof(Material));
            MethodInfo shift = AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(ShiftMatrix));
            MethodInfo hands = AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(RecordAnimatedHands));
            foreach (CodeInstruction instruction in code)
            {
                if (instruction.Calls(DrawMeshMethod))
                {
                    yield return new CodeInstruction(OpCodes.Stloc, layer).MoveLabelsFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Stloc, material);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, shift);
                    yield return new CodeInstruction(OpCodes.Ldloc, material);
                    yield return new CodeInstruction(OpCodes.Ldloc, layer);
                }
                else if (instruction.Calls(recordHands.Method))
                {
                    instruction.operand = hands;
                }

                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> OffsetMountedDraw(IEnumerable<CodeInstruction> instructions, ILGenerator generator,
            MethodBase original)
        {
            MethodInfo frame = AccessTools.DeclaredMethod(original.DeclaringType, "WeaponFrame", new[] { typeof(Pawn) })
                ?? throw new MissingMethodException(original.DeclaringType?.FullName, "WeaponFrame");
            var code = instructions.ToList();
            if (code.Count(instruction => instruction.Calls(frame)) != 1)
                throw new InvalidOperationException("Expected one mounted weapon pose in LaborMotion.");

            Type poseType = frame.ReturnType;
            LocalBuilder pose = generator.DeclareLocal(poseType);
            MethodInfo matrix = AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(ShiftMatrix));
            MethodInfo position = AccessTools.DeclaredMethod(typeof(LaborMotionWeaponOffsets), nameof(ShiftPosition));
            FieldInfo[] fields = { PoseField("matrix", typeof(Matrix4x4)), PoseField("grip", typeof(Vector3)), PoseField("tip", typeof(Vector3)) };
            FieldInfo PoseField(string name, Type type)
            {
                FieldInfo field = AccessTools.DeclaredField(poseType, name);
                return field?.FieldType == type ? field : throw new MissingFieldException(poseType.FullName, name);
            }

            // Mounted cuts also use world-space grip and tip positions when drawing the rider's hands.
            foreach (CodeInstruction instruction in code)
            {
                yield return instruction;
                if (!instruction.Calls(frame))
                    continue;

                yield return new CodeInstruction(OpCodes.Stloc, pose);
                foreach (FieldInfo field in fields)
                {
                    yield return new CodeInstruction(OpCodes.Ldloca, pose);
                    yield return new CodeInstruction(OpCodes.Ldloc, pose);
                    yield return new CodeInstruction(OpCodes.Ldfld, field);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, field.FieldType == typeof(Matrix4x4) ? matrix : position);
                    yield return new CodeInstruction(OpCodes.Stfld, field);
                }
                yield return new CodeInstruction(OpCodes.Ldloc, pose);
            }
        }

        private static void RecordAnimatedHands(Thing eq, Matrix4x4 matrix, bool flip, float mainSlide, float offSlide, float exchange,
            float shaft)
        {
            recordHands(eq, ShiftMatrix(matrix, eq), flip, mainSlide, offSlide, exchange, shaft);
        }

        private static Matrix4x4 ShiftMatrix(Matrix4x4 matrix, Thing eq)
        {
            Vector3 offset = Patch_PawnRenderUtility_DrawEquipmentAiming.OffsetFor(eq);
            matrix.m03 += offset.x;
            matrix.m23 += offset.z;
            return matrix;
        }

        private static Vector3 ShiftPosition(Vector3 position, Thing eq) => position + Patch_PawnRenderUtility_DrawEquipmentAiming.OffsetFor(eq);
    }
}
