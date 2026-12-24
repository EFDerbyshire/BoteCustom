using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace BoteCustom;

// The player's ship counts as an aircraft, so Expansion 2082's catapults would try to launch the ship they stand on.
[HarmonyPatch]
internal static class CatapultPatch
{
	private static MethodBase TargetMethod() => AccessTools.TypeByName("Blueprinter.shippack1.CatapultGear")?.GetMethod("OnTriggerEnter", AccessTools.all);
	private static bool Prepare() => TargetMethod() != null;
	private static bool Prefix(MonoBehaviour __instance, Collider __0) => __0 == null || __0.transform.root != __instance.transform.root;
}

// Expansion 2082 has special deck rules for its supercarrier (busy runways, launching and landing the Alkyon) that check
// for the ship by name. The player's version has another name and needs them too.
[HarmonyPatch]
internal static class SupercarrierRules
{
	private const string Namespace = "Blueprinter.shippack1.Patches.";
	private static readonly string[] Unloaded = { "WeaponManagerPatches", "Spawner_SpawnAircraft_Patch_FastBomberOffset" };

	private static IEnumerable<MethodBase> TargetMethods() =>
		new[] { "RunwayPatches", "AircraftPatches" }.Concat(Unloaded)
			.Select(name => AccessTools.TypeByName(Namespace + name)).Where(type => type != null)
			.SelectMany(type => type.GetMethods(AccessTools.all | BindingFlags.DeclaredOnly))
			.Where(method => method.IsStatic && (method.Name.EndsWith("Prefix") || method.Name.EndsWith("Postfix")));

	private static bool Prepare() => TargetMethods().Any();

	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		var named = false;
		foreach (var code in instructions)
		{
			if (named) code.operand = AccessTools.Method(typeof(SupercarrierRules), nameof(IsSupercarrier));
			named = code.opcode == OpCodes.Ldstr && (string)code.operand == PlayerShips.Supercarrier;
			yield return code;
		}
	}

	private static bool IsSupercarrier(string key, string name) => key == name || key == name + "_BOTE";

	// On game 0.35 Expansion 2082 stops loading its patches halfway, before it gets to these two.
	internal static void Revive(Harmony harmony)
	{
		foreach (var name in Unloaded)
		{
			var type = AccessTools.TypeByName(Namespace + name);
			if (type == null || Harmony.GetAllPatchedMethods().Any(m => Harmony.GetPatchInfo(m).Prefixes.Any(p => p.PatchMethod.DeclaringType == type))) continue;
			try
			{
				harmony.CreateClassProcessor(type).Patch();
			}
			catch (Exception e)
			{
				Plugin.Log.LogWarning($"Could not load Expansion 2082's {name}: {e.Message}");
			}
		}
	}
}
