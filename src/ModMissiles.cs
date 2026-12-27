using System;
using System.Collections.Generic;
using System.Linq;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// Offers the missiles of every installed mod in the missile launchers of BOTE's ships that they fit.
internal static class ModMissiles
{
	private const float Fit = 1.05f; // a missile may be this much longer than the longest one BOTE puts in the launcher

	private static readonly List<INetworkDefinition> mounts = new();
	private static bool built;

	public static void Register(Encyclopedia encyclopedia, HashSet<string> stock)
	{
		if (!built)
		{
			built = true;
			Build(encyclopedia, stock);
		}
		PlayerShips.Register(encyclopedia, mounts);
	}

	private static void Build(Encyclopedia encyclopedia, HashSet<string> stock)
	{
		// What BOTE or its 2082 pack already hands out was placed by hand.
		var placed = new HashSet<MissileDefinition>(encyclopedia.weaponMounts.SelectMany(Launchers).Select(l => l.missile));
		var missiles = Missiles(encyclopedia)
			.Where(m => m.Missile != null && m.Info != null && m.Info.missile && !m.Missile.disabled
				&& !stock.Contains(m.Missile.jsonKey) && !placed.Contains(m.Missile)
				&& m.Info.targetRequirements.minOwnerSpeed <= 0f) // needs a plane's speed to fly
			.GroupBy(m => m.Info.weaponName).Select(g => g.First())
			.OrderBy(m => m.Missile.jsonKey, StringComparer.Ordinal).ToList();
		if (missiles.Count == 0) return;

		var made = new Dictionary<string, WeaponMount>();
		foreach (var ship in encyclopedia.aircraft.Where(a => a != null && a.unitPrefab != null && a.unitPrefab.GetComponent<ShipPartBridge>() != null))
			foreach (var slot in ship.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets)
			{
				var options = slot.weaponOptions.Where(o => o != null && Launchers(o).Any(l => l.missile != null)).ToList();
				if (options.Count == 0) continue;
				var family = Family(options.Select(o => o.jsonKey).ToList(), $"{ship.jsonKey}_{slot.name}_");
				foreach (var (info, missile) in missiles)
				{
					var like = Closest(options.Select(o => (o, Launchers(o).First())), info, missile);
					if (like == null) continue;
					var key = family + missile.jsonKey;
					if (!made.TryGetValue(key, out var mount)) made.Add(key, mount = Mount(key, like, info, missile));
					if (!slot.weaponOptions.Contains(mount)) slot.weaponOptions.Add(mount);
				}
			}
		mounts.AddRange(made.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => m.Value));
		Plugin.Log.LogInfo($"{made.Count} launcher loads added for: {string.Join(", ", missiles.Select(m => m.Info.weaponName))}");
	}

	// Launched from the ground or a ship first: where a mod has several versions of a missile, that one suits a ship best.
	private static IEnumerable<(WeaponInfo Info, MissileDefinition Missile)> Missiles(Encyclopedia encyclopedia)
	{
		foreach (var unit in encyclopedia.ships.Concat<UnitDefinition>(encyclopedia.vehicles).Concat(encyclopedia.buildings))
			if (unit != null && unit.unitPrefab != null)
				foreach (var launcher in unit.unitPrefab.GetComponentsInChildren<MissileLauncher>(true))
					yield return (launcher.info, launcher.missile);
		foreach (var mount in encyclopedia.weaponMounts)
			if (mount != null && !mount.disabled && !mount.Cargo && mount.info != null && mount.info.weaponPrefab != null
				&& mount.info.weaponPrefab.TryGetComponent<Missile>(out var missile))
				yield return (mount.info, missile.definition as MissileDefinition);
	}

	// Launchers built into the hull. The ones in turrets have a fixed number of rails of a fixed size.
	private static NetworkMissileLauncher[] Launchers(WeaponMount mount) =>
		mount == null || mount.prefab == null || mount.prefab.GetComponentInChildren<Turret>(true) != null
			? Array.Empty<NetworkMissileLauncher>() : mount.prefab.GetComponentsInChildren<NetworkMissileLauncher>(true);

	// The load of the same kind whose missile weighs about as much sets how many rounds fit. None if the missile does not belong here.
	private static WeaponMount Closest(IEnumerable<(WeaponMount Mount, NetworkMissileLauncher Launcher)> options, WeaponInfo info, MissileDefinition missile)
	{
		var same = options.Where(o => o.Launcher.missile != null && o.Launcher.info != null && SameRole(o.Launcher.info.effectiveness, info.effectiveness)).ToList();
		if (same.Count == 0 || missile.length > Fit * same.Max(o => o.Launcher.missile.length)) return null;
		return same.Where(o => o.Launcher.info.nuclear == info.nuclear)
			.OrderBy(o => Mathf.Abs(o.Launcher.missile.GetMass() - missile.GetMass())).FirstOrDefault().Mount;
	}

	internal static bool SameRole(RoleIdentity a, RoleIdentity b) => (Air(a) && Air(b)) || (Surface(a) && Surface(b));
	private static bool Air(RoleIdentity role) => Mathf.Max(role.antiAir, role.antiMissile) > 0.5f;
	private static bool Surface(RoleIdentity role) => Mathf.Max(role.antiSurface, role.antiRadar) > 0.5f;

	// What the names of a launcher's loads start with, up to the missile: kynamo_ssm_b_
	internal static string Family(List<string> keys, string otherwise)
	{
		var first = keys[0];
		var length = Enumerable.Range(0, first.Length + 1).Last(n => keys.All(k => string.CompareOrdinal(k, 0, first, 0, n) == 0));
		var end = first.LastIndexOf('_', Mathf.Min(length, first.Length - 1));
		return end > 0 && end < length ? first.Substring(0, end + 1) : otherwise;
	}

	private static WeaponMount Mount(string key, WeaponMount like, WeaponInfo info, MissileDefinition missile)
	{
		var mount = Object.Instantiate(like);
		mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
		mount.name = mount.jsonKey = key;
		mount.info = info;
		mount.description = info.description;
		mount.prefab = Object.Instantiate(like.prefab, PlayerShips.Holder);
		mount.prefab.name = key;
		var launchers = Launchers(mount);
		foreach (var launcher in launchers)
		{
			launcher.info = info;
			launcher.missile = missile;
			// BOTE's launcher drops a shot that comes sooner than its own interval, so it must not be slower than the missile's.
			if (info.fireInterval > 0f) launcher.fireInterval = Mathf.Min(launcher.fireInterval, info.fireInterval);
		}
		mount.mountName = launchers.Length > 1 ? $"{info.weaponName} x{launchers.Length}" : info.weaponName; // the way the game names BOTE's own
		return mount;
	}
}
