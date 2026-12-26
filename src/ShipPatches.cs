using System.Linq;
using System.Runtime.CompilerServices;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using NuclearOption.Jobs;
using NuclearOption.SavedMission;
using UnityEngine;

namespace BoteCustom;

// These hulls have no joints between their parts, so they float as one rigid body, the way the game's AI ships do.
[HarmonyPatch(typeof(ShipPartBridge))]
internal static class PhysicsPatches
{
	[HarmonyPatch(nameof(ShipPartBridge.SetComplexPhysics))]
	[HarmonyPrefix]
	private static bool Complex(ShipPartBridge __instance) => !PlayerShips.IsOurs(__instance.aircraft) || OneBody(__instance, true);

	[HarmonyPatch(nameof(ShipPartBridge.SetSimplePhysics))]
	[HarmonyPrefix]
	private static bool Simple(ShipPartBridge __instance) => !PlayerShips.IsOurs(__instance.aircraft) || OneBody(__instance, __instance.aircraft.LocalSim);

	private static bool OneBody(ShipPartBridge bridge, bool floats)
	{
		foreach (var part in bridge.parts)
		{
			if (part.IsDetached()) continue;
			part.MergeWithParent();
			if (floats)
			{
				if (part.JobPart == null) JobManager.Add(part.SetupJob());
			}
			else
			{
				JobManager.Remove(ref part.JobPart);
				ShipPart.DisposeJobFields(ref part.JobFields);
			}
		}
		var rb = bridge.aircraft.rb;
		rb.mass = bridge.aircraft.partLookup.Where(p => p != null && !p.IsDetached()).Sum(p => p.mass);
		rb.ResetCenterOfMass();
		rb.ResetInertiaTensor();
		Resolute.Balance(bridge.aircraft);
		return false;
	}
}

[HarmonyPatch]
internal static class WeaponPatches
{
	private static Turret BuiltIn(Hardpoint hardpoint) => hardpoint.transform.TryGetComponent<TurretBase>(out var place) ? place.builtIn : hardpoint.transform.GetComponent<Turret>();

	// The turret that stands there now: the ship's own, or the one swapped in.
	internal static Turret Fitted(Hardpoint hardpoint) =>
		hardpoint.spawnedPrefab == null || hardpoint.transform == null ? null
		: PlayerShips.Mounts.ContainsKey(hardpoint.mount.WeaponMount) ? BuiltIn(hardpoint) : hardpoint.spawnedPrefab.GetComponentInChildren<Turret>();

	// The weapons are already on the hull; fitting the mount hands them to the weapon manager.
	[HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
	[HarmonyPostfix]
	private static void SpawnMount(Hardpoint __instance, Aircraft aircraft, Loadout.Mount mount, GameObject __result)
	{
		if (__result == null || !PlayerShips.Mounts.TryGetValue(mount.WeaponMount, out var load)) return;
		var turret = BuiltIn(__instance);
		foreach (var weapon in (turret != null ? turret.transform : __instance.transform).GetComponentsInChildren<Weapon>())
		{
			if (load.Like != null && weapon is NetworkMissileLauncher launcher)
			{
				launcher.info = load.Like.info;
				launcher.missile = load.Like.missile;
				launcher.fireInterval = load.Like.fireInterval;
				launcher.magazineCapacity = load.Ammo;
				launcher.magazineCount = load.Magazines;
				launcher.ResetAmmoState();
			}
			else if (weapon is NetworkMissileLauncher { magazineCapacity: > 0 } own) own.ResetAmmoState(); // each keeps its own load
			aircraft.weaponManager.RegisterWeapon(weapon, mount.WeaponMount, __instance);
		}
		if (turret == null) return;
		turret.disabled = turret.criticalParts.Any(p => p == null || p.IsDetached() || p.hitPoints < 0f);
		turret.AttachToWeaponManager(aircraft);
	}

	// A turret left out of the loadout is still on the hull and would keep shooting on its own. Swappable ones are taken off.
	[HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SpawnWeapons))]
	[HarmonyPostfix]
	private static void SpawnWeapons(WeaponManager __instance)
	{
		if (!PlayerShips.IsOurs(__instance.aircraft)) return;
		foreach (var set in __instance.hardpointSets)
		{
			var fitted = set.mount.MountType != MountType.Empty && PlayerShips.Mounts.ContainsKey(set.mount.WeaponMount);
			foreach (var hardpoint in set.hardpoints)
			{
				if (hardpoint.transform == null) continue;
				var turret = BuiltIn(hardpoint);
				if (turret == null) continue;
				if (!fitted) turret.disabled = true;
				if (hardpoint.transform == turret.transform) continue;
				foreach (var renderer in turret.GetComponentsInChildren<Renderer>(true)) renderer.enabled = fitted;
				foreach (var collider in turret.GetComponentsInChildren<Collider>(true)) collider.enabled = fitted;
			}
		}
	}

	// BOTE's turrets would come loose from the hull when the ship switches to detailed physics: they have no joints.
	[HarmonyPatch(typeof(AeroPart), nameof(AeroPart.CreateRB))]
	[HarmonyPrefix]
	private static bool KeepTurretOn(AeroPart __instance) => !PlayerShips.IsOurs(__instance.parentUnit) || __instance.joints.Length > 0;

	private sealed class Volley
	{
		public double Last = double.NegativeInfinity;
	}

	private static readonly ConditionalWeakTable<WeaponStation, Volley> volleys = new();

	// In multiplayer every gun of a station reports its own shot, and each report fires the whole station.
	// BOTE merges those reports for its own guns only; do the same for ours.
	[HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.RemoteFireSingle))]
	[HarmonyPrefix]
	private static bool RemoteFireSingle(WeaponStation __instance, Unit owner)
	{
		if (!PlayerShips.IsOurs(owner) || __instance.Weapons.Count(w => w is Gun) < 2) return true;
		var volley = volleys.GetOrCreateValue(__instance);
		var now = Time.realtimeSinceStartupAsDouble;
		if (now - volley.Last < 0.15) return false;
		volley.Last = now;
		return true;
	}
}

// Some ships have no countermeasures, and the game then throws an error on every physics step while the key is held.
[HarmonyPatch(typeof(CountermeasureManager))]
internal static class NoCountermeasuresPatch
{
	[HarmonyPatch(nameof(CountermeasureManager.DeployCountermeasure))]
	[HarmonyPrefix]
	private static bool Deploy(CountermeasureManager __instance) => __instance.StationCount > 0;

	[HarmonyPatch(nameof(CountermeasureManager.NextCountermeasure))]
	[HarmonyPrefix]
	private static bool Next(CountermeasureManager __instance) => __instance.StationCount > 0;
}

[HarmonyPatch(typeof(InertialSeekerShell), nameof(InertialSeekerShell.UpdateTargetPosition))]
internal static class ShellPatches
{
	// The game looks up the shell's target even when it was fired without one, and the error stops the shell in flight.
	private static bool Prefix(InertialSeekerShell __instance) => __instance.targetUnit != null;
}

// A shell with a delayed fuse (the 406mm) digs into the ground, where the game waits for it to stop before it explodes.
// Gravity keeps it sinking, so it never does. It explodes where it hits instead. Hits on ships keep the delay.
[HarmonyPatch(typeof(Missile), nameof(Missile.DetectCollisions))]
internal static class ShellGroundPatch
{
	private static void Postfix(Missile __instance)
	{
		if (!__instance.underground || __instance.disabled || __instance.seeker is not InertialSeekerShell) return;
		// The game has just moved the shell half a metre into the ground.
		__instance.transform.position -= __instance.rb.linearVelocity.normalized * 0.5f;
		__instance.Detonate(Vector3.up, hitArmor: false, hitTerrain: true);
	}
}

[HarmonyPatch(typeof(UnitPart), nameof(UnitPart.SetLivery))]
internal static class LiveryPatches
{
	// A swapped-out turret leaves empty entries behind, and one of them stops the paint job of the whole ship.
	private static void Prefix(UnitPart __instance)
	{
		if (PlayerShips.IsOurs(__instance.parentUnit)) __instance.damageMaterial.renderers.RemoveAll(r => r == null);
	}
}
