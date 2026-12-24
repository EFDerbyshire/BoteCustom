using System.Collections.Generic;
using System.Linq;
using Blueprinter;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using UnityEngine;

namespace BoteCustom;

internal static class Expansion2082
{
	internal const string Guid = "Blueprinter.shippack1";
	internal const string Bundle = "BoteCustom.bote_2082compat.nobp";

	internal static bool Installed => Plugin.Has(Guid);

	// The bundle finds its two scripts in this DLL by name. Without them the Kairos cannot take off.
	internal static void Check()
	{
		if (Installed && Encyclopedia.Lookup.TryGetValue("P_Ekranoplan1_BOTE", out var kairos)
			&& kairos.unitPrefab.GetComponentInChildren<AircraftGroundEffectPart>(true) == null)
			Plugin.Log.LogError("The Kairos lost its ground effect script, it will not fly");
	}
}

// Blueprinter loads every bundle it finds in a plugin. The ships in this one are built from Expansion 2082's models and are broken without it.
[HarmonyPatch(typeof(BundleRegistry), nameof(BundleRegistry.GetEmbeddedCandidates))]
internal static class BundlePatch
{
	private static void Postfix(ref IEnumerable<BundleRegistry.BundleCandidate> __result)
	{
		if (!Expansion2082.Installed) __result = __result.Where(c => c.resourceName != Expansion2082.Bundle);
	}
}

[HarmonyPatch]
internal static class Expansion2082Physics
{
	private static bool Prepare() => Expansion2082.Installed;

	// 0.35's CreateRB unparents every part and writes the part's mass to rb. A part without joints (deck turrets,
	// magazines) has no Rigidbody of its own, so rb is the ship's: the root hull drops to the part's mass (0 for a
	// magazine) and the ship tears itself apart. Leave those parts where they are, on the hull.
	[HarmonyPatch(typeof(AeroPart), nameof(AeroPart.CreateRB))]
	[HarmonyPrefix]
	private static bool CreateRB(AeroPart __instance)
	{
		if (__instance.joints.Length > 0 || __instance.IsDetached()) return true;
		if (__instance.parentUnit is not Aircraft ship || __instance.transform == ship.transform) return true;
		if (!ship.TryGetShipBridge(out _)) return true;
		__instance.simplePhysics = false;
		return false;
	}

	// BOTE stops a ship's parts colliding with each other, but only finds parts still parented to the ship.
	// Jointed AeroParts (radar, turrets) are unparented by then, so cover them here.
	[HarmonyPatch(typeof(ShipPartBridge), nameof(ShipPartBridge.SetComplexPhysics))]
	[HarmonyPrefix]
	private static void SetComplexPhysics(ShipPartBridge __instance)
	{
		var ship = __instance.aircraft;
		var unparented = ship.partLookup
			.Where(p => p is AeroPart && !p.IsDetached() && !p.transform.IsChildOf(ship.transform))
			.SelectMany(p => p.GetComponentsInChildren<Collider>())
			.ToArray();
		var all = ship.GetComponentsInChildren<Collider>().Concat(unparented).ToArray();
		foreach (var a in unparented)
			foreach (var b in all)
				if (a != b) Physics.IgnoreCollision(a, b);
	}
}
