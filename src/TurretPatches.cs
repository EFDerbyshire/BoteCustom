using System.Collections.Generic;
using System.Reflection;
using BoscaliOceanTrainingExercise;
using HarmonyLib;

namespace BoteCustom;

// Turrets with the same weapon share one weapon station, and the game fires the whole station as soon as one of them has
// a shot. Here each turret of a ship that aims by itself only fires when it is on a target of its own.
[HarmonyPatch]
internal static class FirePatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		yield return AccessTools.Method(typeof(Gun), nameof(Gun.Fire));
		yield return AccessTools.Method(typeof(Gun), nameof(Gun.RemoteSingleFire));
		yield return AccessTools.Method(typeof(SequentialGun), nameof(SequentialGun.RemoteSingleFire));
		yield return AccessTools.Method(typeof(Laser), nameof(Laser.Fire));
		yield return AccessTools.Method(typeof(NetworkMissileLauncher), nameof(NetworkMissileLauncher.Fire));
	}

	// __0 is the ship, __1 the target of whichever turret set off the station.
	private static bool Prefix(Weapon __instance, Unit __0, ref Unit __1)
	{
		if (__0 is not Aircraft ship || !ship.definition.IsShipDefinition()) return true;
		var turret = __instance.GetComponentInParent<Turret>();
		if (turret == null || turret.manual || turret.firesWithoutAiming) return true;
		// Another player's ship: its own machine decides, and picks which launcher fires.
		if (!ship.LocalSim) return __instance is NetworkMissileLauncher || turret.target != null;

		if (turret.disabled || turret.target == null || turret.target.disabled || !turret.onTarget
			|| turret.targetRange >= turret.maxRange || turret.currentWeaponStation.WeaponInfo != __instance.info) return false;
		if (__instance is NetworkMissileLauncher) __1 = turret.target;
		return true;
	}
}
