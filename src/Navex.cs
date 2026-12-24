using System.Reflection;
using HarmonyLib;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace BoteCustom;

// Aryx Naval Expansion's own systems only work on the AI's kind of ship. These let them work on the player's.

// The Prometheus' jammer.
[HarmonyPatch]
internal static class JammerPatch
{
	private static MethodBase TargetMethod() => AccessTools.TypeByName("AryxNavalExpansion.AryxOffensiveJammer")?.GetMethod("Awake", AccessTools.all);
	private static bool Prepare() => TargetMethod() != null;

	private static void Postfix(MonoBehaviour __instance, ref Ship ___ship)
	{
		var aircraft = __instance.GetComponentInParent<Aircraft>();
		// The jammer uses only what Aircraft and Ship share (side, position, disabled), so the field may hold either.
		if (___ship == null && PlayerShips.IsOurs(aircraft)) ___ship = UnsafeUtility.As<Aircraft, Ship>(ref aircraft);
	}
}

// The Atlas' store of naval supplies, which its helicopters are loaded from.
[HarmonyPatch]
internal static class SupplyStorePatch
{
	private static MethodBase TargetMethod() => AccessTools.TypeByName("AryxNavalExpansion.AryxNavalSupplyStores")
		?.GetMethod("TryGetRearmer", AccessTools.all, null, new[] { typeof(Unit), typeof(Rearmer).MakeByRefType() }, null);
	private static bool Prepare() => TargetMethod() != null;

	private static void Postfix(Unit __0, ref Rearmer __1, ref bool __result)
	{
		if (__result || !PlayerShips.IsOurs(__0) || __0.disabled || __0.GetComponent("AryxSupplyShip") == null) return;
		__1 = __0.GetComponent<Rearmer>();
		__result = __1 != null;
	}
}
