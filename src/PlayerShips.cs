using System;
using System.Collections.Generic;
using System.Linq;
using BoscaliOceanTrainingExercise;
using BoscaliOceanTrainingExercise.ForwardOperatingBase;
using BoscaliOceanTrainingExercise.Systems;
using Mirage;
using NuclearOption.NetworkTransforms;
using NuclearOption.SavedMission;
using UnityEngine;
using Layout = (string Key, string BridgePart, UnityEngine.Vector3 Bridge, UnityEngine.Vector3 OutsideCamera, UnityEngine.Vector3 Pilot, BoteCustom.Slot[] Slots, float Flank, float Steer, int Cargo);
using Object = UnityEngine.Object;

namespace BoteCustom;

// Weapons on the ship that can be swapped together. Places: the objects holding them. Stock: the BOTE mount that matches
// what the ship carries, if there is one. Options: the BOTE mounts it can carry instead. Base: how far a turret's origin sits above the deck.
internal sealed class Slot
{
	public string Name;
	public string[] Places;
	public string Stock;
	public string[] Options;
	public float Base;
}

// Marks where a swappable turret stands, and which one the ship was built with.
internal sealed class TurretBase : MonoBehaviour
{
	public Turret builtIn;
}

internal static class PlayerShips
{
	private static readonly string[] Turrets = { "20mm_large", "ciws_30mm", "40mm_small", "57mm_small", "irm_1", "irm_2", "irm_3" };
	// BOTE's own loads for these launchers. Whatever a mod adds to the same launchers comes on top.
	private const string AntiShipLoads = "kynamo_ssm_b_", AntiAirLoads = "kynamo_sam_a_";
	private static readonly string[] AntiShip = new[] { "agm_heavy", "ashm2", "cruisemissile1", "ashm1", "ashm3", "cruisemissile20kt", "ballisticmissile1" }.Select(m => AntiShipLoads + m).ToArray();
	private static readonly string[] AntiAir = new[] { "s2", "s3", "ram45", "r9", "arh1", "aam2", "aam4" }.Select(m => AntiAirLoads + m).ToArray();

	private static readonly Slot[] BattleshipSlots =
	{
		new() { Name = "CIWS Fore", Places = new[] { "CIWSTurret_FL", "CIWSTurret_FR" }, Stock = "20mm_large", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWSTurret_RL", "CIWSTurret_RR" }, Stock = "20mm_large", Options = Turrets },
		new() { Name = "SAM Fore", Places = new[] { "missile_turret_F" }, Stock = "irm_2", Options = Turrets, Base = 1.5f },
		new() { Name = "SAM Aft", Places = new[] { "missile_turret_R" }, Stock = "irm_2", Options = Turrets, Base = 1.5f },
		new() { Name = "SSM Fore", Places = new[] { "99_Launchers_Port_F", "99_Launchers_StarBoard_F" }, Stock = "kynamo_ssm_b_ashm2", Options = AntiShip },
		new() { Name = "SSM Deck", Places = new[] { "MissleDeck_Launchers" }, Stock = "kynamo_ssm_b_ashm2", Options = AntiShip },
		new() { Name = "SSM Sides", Places = new[] { "Armour_Launcher_Port", "Armour_Launcher_StarBoard" }, Stock = "kynamo_ssm_b_ashm2", Options = AntiShip }
	};
	private static readonly Slot[] FrigateSlots =
	{
		new() { Name = "SSM", Places = new[] { "RGM Launcher" }, Stock = "kynamo_ssm_b_agm_heavy", Options = AntiShip },
		new() { Name = "SAM", Places = new[] { "R-SAM Launcher" }, Stock = "kynamo_sam_a_ram45", Options = AntiAir },
		new() { Name = "SAM Turret", Places = new[] { "SAM_F" }, Stock = "irm_3", Options = Turrets },
		new() { Name = "CIWS Fore", Places = new[] { "CIWS_F" }, Stock = "ciws_30mm", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWS_B" }, Stock = "ciws_30mm", Options = Turrets }
	};

	private static readonly Slot[] SupercarrierSlots =
	{
		new() { Name = "CIWS Fore", Places = new[] { "CIWSTurret_F" }, Stock = "20mm_large", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWSTurret_R" }, Stock = "20mm_large", Options = Turrets },
		new() { Name = "SAM Starboard Fore", Places = new[] { "SAMRadarTurret_F" }, Stock = "irm_2", Options = Turrets },
		new() { Name = "SAM Port Aft", Places = new[] { "SAMRadarTurret_R" }, Stock = "irm_2", Options = Turrets },
		new() { Name = "SAM Port Fore", Places = new[] { "SAMTurret_F" }, Stock = "irm_1", Options = Turrets },
		new() { Name = "SAM Starboard Aft", Places = new[] { "SAMTurret_R" }, Stock = "irm_1", Options = Turrets },
		new() { Name = "SAM VLS", Places = new[] { "R9missileStation1" }, Stock = "kynamo_sam_a_r9", Options = AntiAir }
	};

	private static readonly Slot[] AtlasSlots =
	{
		new() { Name = "CIWS Fore", Places = new[] { "Aryx_SupplyShip1_Bow" }, Stock = "20mm_large", Options = Turrets, Base = 1.5f },
		new() { Name = "CIWS Aft", Places = new[] { "Aryx_SupplyShip1_Bridge" }, Stock = "20mm_large", Options = Turrets, Base = 1.5f }
	};
	private static readonly Slot[] PrometheusSlots =
	{
		new() { Name = "SSM Fore", Places = new[] { "CruiseMissileLauncher_Front" }, Stock = "kynamo_ssm_b_ashm1", Options = AntiShip },
		new() { Name = "SSM Midships", Places = new[] { "BallisticMissileLauncher_L", "BallisticMissileLauncher_R" }, Stock = "kynamo_ssm_b_ashm3", Options = AntiShip },
		new() { Name = "SAM VLS", Places = new[] { "SAMLauncher" }, Stock = "kynamo_sam_a_r9", Options = AntiAir },
		new() { Name = "SAM Turret", Places = new[] { "Aryx_Battlecruiser1_SeaRAM_Turret" }, Options = Turrets, Base = 0.7f },
		new() { Name = "CIWS Fore", Places = new[] { "CIWS_Mount" }, Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWS_Mount_02" }, Options = Turrets },
		new() { Name = "CIWS Sides", Places = new[] { "CIWS_Mount_03", "CIWS_Mount_04" }, Stock = "ciws_30mm", Options = Turrets }
	};
	private static readonly Slot[] IronsideSlots =
	{
		new() { Name = "SSM", Places = new[] { "AShMLauncher" }, Stock = "kynamo_ssm_b_ashm1", Options = AntiShip },
		new() { Name = "SAM VLS", Places = new[] { "RAM45Launcher" }, Stock = "kynamo_sam_a_ram45", Options = AntiAir },
		new() { Name = "SAM Turret", Places = new[] { "Aryx_Frigate2_MissileTurret" }, Stock = "irm_3", Options = Turrets },
		new() { Name = "CIWS Fore", Places = new[] { "CIWS_Mount_02" }, Stock = "ciws_30mm", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWS_Mount_01" }, Stock = "ciws_30mm", Options = Turrets }
	};
	private static readonly Slot[] AndromedaSlots =
	{
		new() { Name = "SSM", Places = new[] { "ASHMLauncher" }, Stock = "kynamo_ssm_b_ashm2", Options = AntiShip },
		new() { Name = "SAM VLS", Places = new[] { "R9_MissileStation" }, Stock = "kynamo_sam_a_r9", Options = AntiAir },
		new() { Name = "CIWS Fore", Places = new[] { "Aryx_StrikeCarrier_CIWS_01", "Aryx_StrikeCarrier_CIWS_02" }, Stock = "ciws_30mm", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "Aryx_StrikeCarrier_CIWS_03" }, Stock = "ciws_30mm", Options = Turrets }
	};
	private static readonly Slot[] DevotionSlots =
	{
		new() { Name = "SAM VLS", Places = new[] { "RAM45Launcher" }, Stock = "kynamo_sam_a_ram45", Options = AntiAir },
		new() { Name = "CIWS Fore", Places = new[] { "CIWS_Mount_01" }, Stock = "ciws_30mm", Options = Turrets },
		new() { Name = "CIWS Aft", Places = new[] { "CIWS_Mount_02" }, Stock = "ciws_30mm", Options = Turrets }
	};
	private static readonly Slot[] StyxSlots =
	{
		new() { Name = "SSM", Places = new[] { "MissileBattery" }, Stock = "kynamo_ssm_b_ashm3", Options = AntiShip },
		new() { Name = "CIWS", Places = new[] { "Aryx_MissileFrigate_CIWS" }, Options = Turrets, Base = 0.75f }
	};
	private static readonly Slot[] NoSlots = Array.Empty<Slot>();

	// Positions are relative to the ship's bridge part. The Dynamo's bridge camera ends up right in front of the centre
	// window, clear of the window frames, and the outside camera above the bridge with an open view. The pilot sits in the hull.
	// Flank and Steer: how much stronger the engine and rudder are than on the AI's ship. Cargo: points for aircraft; 0 keeps the Dynamo's
	// few points, for helicopters only.
	private static readonly Layout[] Sources =
	{
		("1509_Battleship1", "Bridge", new(0f, 1.62f, 2.33f), new(0f, 10.7f, -3f), new(0f, -0.1f, 4.2f), BattleshipSlots, 1.5f, 1f, 0),
		("1509_Battleship1_N", "Bridge", new(0f, 1.62f, 2.33f), new(0f, 10.7f, -3f), new(0f, -0.1f, 4.2f), BattleshipSlots, 1.5f, 1f, 0),
		("1509_Frigate2", "1509_Frigate1_Bridge", new(0f, 3.4f, 2.7f), new(0f, 15f, -1f), new(0f, -0.5f, 1f), FrigateSlots, 1.5f, 1f, 0),
		(Supercarrier, "hull_RLR/tower_R", new(0f, -0.99f, 19.27f), new(0f, 25.8f, 11.4f), new(0f, -1.5f, 14f), SupercarrierSlots, 5.5f, 3f, 3000),
		// Aryx Naval Expansion
		("Aryx_SupplyShip1", "Aryx_SupplyShip1_S1/Aryx_SupplyShip1_Bridge", new(0f, 2.8f, 12.3f), new(0f, 16.48f, 12.02f), new(0f, 1.18f, 10.82f), AtlasSlots, 2.5f, 5f, 600),
		("Aryx_Battlecruiser1", "Aryx_Battlecruiser1_F1/Aryx_Battlecruiser1_Bridge", new(0f, -3.6f, 21.57f), new(0f, 16.28f, 2.79f), new(0f, -5.22f, 20.09f), PrometheusSlots, 4.5f, 3f, 0),
		("Aryx_HeavyFrigate1", "Aryx_Frigate2_Bridge", new(0f, 1.05f, 2.43f), new(0f, 17.03f, -5.95f), new(0f, -0.57f, 1.95f), IronsideSlots, 4.2f, 2f, 0),
		("Aryx_StrikeCarrier1", "Aryx_StrikeCarrier1_Deck_Fore/Aryx_StrikeCarrier1_Hull_R_Fore/Aryx_StrikeCarrier1_Tower", new(-0.53f, 2.53f, 13.17f), new(-0.53f, 16.91f, 0.09f), new(-0.53f, 0.91f, 11.69f), AndromedaSlots, 4.5f, 2f, 1200),
		("Aryx_EscortCarrier1", "Aryx_EscortCarrier_Hull_R/Aryx_EscortCarrier_Tower", new(-0.08f, 2.39f, 13.68f), new(-0.08f, 17.47f, 8.5f), new(-0.08f, 0.77f, 12.2f), DevotionSlots, 3f, 3f, 1500),
		("Aryx_MissileFrigate_Styx", "Aryx_MissileFrigate_Hull_Mast", new(0f, -2.16f, 0.15f), new(0f, 6.42f, 0.37f), new(0f, -3.78f, 1.17f), StyxSlots, 2f, 1f, 0),
		("Aryx_Gunboat1", "Aryx_Gunboat1_Hull_F/Aryx_Gunboat1_Bridge", new(0f, 1.42f, -0.11f), new(0f, 5.7f, -0.09f), new(0f, 0.3f, 1.41f), NoSlots, 2.5f, 1.5f, 0),
		("Aryx_USV1", "Aryx_USV1_Bow", new(0f, 1.67f, -6.38f), new(0f, 3f, -4.16f), new(0f, 0.05f, -3.36f), NoSlots, 1.3f, 3f, 0),
		(Resolute.Key, "Hull_Bridge", new(0f, 18.12f, 23.43f), new(0f, 45f, 6.6f), new(0f, 16.5f, 21.95f), NoSlots, 2.5f, 2f, 0) // measured from its model, see Build
	};
	internal const string Supercarrier = "P_SuperCarrier1"; // from Expansion 2082
	private const string DonorKey = "Destroyer1_Player";

	// Our own mounts: the weapon is already on the hull. For launchers that can be swapped, also what to load it with.
	internal static readonly Dictionary<WeaponMount, (NetworkMissileLauncher Like, int Ammo, int Magazines)> Mounts = new();
	internal static readonly HashSet<UnitDefinition> Definitions = new();

	private static readonly List<INetworkDefinition> entries = new();
	private static Transform holder;

	// Inactive, so nothing on the templates wakes up; the game's own copies spawn active.
	internal static Transform Holder
	{
		get
		{
			if (holder != null) return holder;
			var holderObject = new GameObject("BOTE Custom prefabs");
			holderObject.SetActive(false);
			Object.DontDestroyOnLoad(holderObject);
			return holder = holderObject.transform;
		}
	}

	public static bool IsOurs(Unit unit) => unit != null && Definitions.Contains(unit.definition);

	public static void Register(Encyclopedia encyclopedia)
	{
		if (entries.Count == 0) BuildAll();
		Register(encyclopedia, entries);
	}

	internal static void Register(Encyclopedia encyclopedia, List<INetworkDefinition> definitions)
	{
		foreach (var entry in definitions)
		{
			if (entry is WeaponMount mount)
			{
				if (Encyclopedia.WeaponLookup.ContainsKey(mount.jsonKey)) continue;
				mount.Initialize();
				encyclopedia.weaponMounts.Add(mount);
				Encyclopedia.WeaponLookup.Add(mount.jsonKey, mount);
			}
			else if (entry is AircraftDefinition ship)
			{
				if (Encyclopedia.Lookup.ContainsKey(ship.jsonKey)) continue;
				encyclopedia.aircraft.Add(ship);
				Encyclopedia.Lookup.Add(ship.jsonKey, ship);
			}
			entry.LookupIndex = encyclopedia.IndexLookup.Count;
			encyclopedia.IndexLookup.Add(entry);
		}
	}

	private static void BuildAll()
	{
		if (!Encyclopedia.Lookup.TryGetValue(DonorKey, out var found) || found is not AircraftDefinition donor)
		{
			Plugin.Log.LogError($"BOTE's {DonorKey} is missing, no player ships added");
			return;
		}

		var ships = new List<AircraftDefinition>();
		var missing = new List<string>();
		foreach (var layout in Sources)
		{
			var key = layout.Key;
			if (!Encyclopedia.Lookup.TryGetValue(key, out var definition) || definition is not ShipDefinition source)
			{
				missing.Add(key);
				continue;
			}
			try
			{
				var built = Build(source, layout, donor, out var mounts);
				entries.AddRange(mounts);
				entries.Add(built);
				Definitions.Add(built);
				ships.Add(built);
			}
			catch (Exception e)
			{
				Plugin.Log.LogError($"Could not convert {key}: {e}");
			}
		}

		if (missing.Count > 0) Plugin.Log.LogInfo($"Left out, their mods are not installed: {string.Join(", ", missing)}");
		if (ships.Count == 0) return;

		var addon = ScriptableObject.CreateInstance<BOTEAddon>();
		addon.modName = "BOTE Custom";
		addon.shipDefinitions = ships.ToArray();
		addon.shipDefinitionsWithDeployer = Resources.FindObjectsOfTypeAll<ModAssets>().Any(a => a.shipDefinitionsWithDeployer.Contains(donor)) ? ships.Where(s => s.unitPrefab.GetComponent<DeploymentManager>() != null).ToArray() : Array.Empty<AircraftDefinition>();
		addon.allDeployableUnits = Array.Empty<DeployableUnit>();
		addon.actionsToAdd = Array.Empty<RadialMenuAction>();
	}

	private static AircraftDefinition Build(ShipDefinition source, Layout layout, AircraftDefinition donorDefinition, out List<WeaponMount> mounts)
	{
		var key = source.jsonKey + "_BOTE";
		var ship = Object.Instantiate(source.unitPrefab, Holder);
		var donor = Object.Instantiate(donorDefinition.unitPrefab, Holder);
		ship.name = key;
		ship.GetNetworkIdentity().PrefabHash = StableHash(key);
		Resolute.Strip(ship);

		var map = new Dictionary<Object, Object>();
		var replaced = new List<Component>();
		void Replace(Component old, Component with)
		{
			map[old] = with;
			replaced.Add(old);
		}

		// Added before the hull parts: Unity wakes components in order, and the hull needs the rigidbody Aircraft looks up.
		var donorAircraft = donor.GetComponent<Aircraft>();
		var aircraft = Cloner.CopyComponent(donorAircraft, ship);
		map[donorAircraft] = aircraft;
		var oldShip = ship.GetComponent<Ship>();
		Replace(oldShip, aircraft);

		// Hull: AI ship parts become BOTE's player ship parts.
		foreach (var part in ship.GetComponentsInChildren<ShipPart>(true))
		{
			var copy = (AircraftShipPart)Cloner.CopyComponent(part, part.gameObject, typeof(AircraftShipPart));
			copy.joints = Array.Empty<PartJoint>();
			copy.physicsJoints = Array.Empty<Joint>();
			copy.damageMaterial.renderers.RemoveAll(r => r == null); // the pack leaves empty entries, liveries fail on them
			Replace(part, copy);
		}
		var hull = ship.GetComponent<AircraftShipPart>();
		hull.criticalPart = true;

		// Weapons: turrets stay where they are; missile launchers need BOTE's networked version.
		foreach (var turret in ship.GetComponentsInChildren<Turret>(true))
		{
			turret.fireControl = null;
			// The hull launchers' aiming turrets only serve the AI's fire control.
			if (turret.GetComponentInChildren<Weapon>(true) == null) Object.DestroyImmediate(turret.gameObject);
			// Vertical launchers need no aiming; without the turret they are fired like BOTE's own.
			else if (turret.firesWithoutAiming || turret.minElevation >= 90f) Object.DestroyImmediate(turret);
		}
		foreach (var launcher in ship.GetComponentsInChildren<MissileLauncher>(true))
		{
			if (launcher.launchTransforms.Length < 2) launcher.launchTransforms = Cells(launcher);
			var copy = (NetworkMissileLauncher)Cloner.CopyComponent(launcher, launcher.gameObject, typeof(NetworkMissileLauncher));
			var rounds = Mathf.Max(launcher.ammo, launcher.GetFullAmmo()); // launchers with a magazine of their own count it only in the second
			copy.ammo = Mathf.Min(rounds, launcher.launchTransforms.Length);
			copy.magazineCount = rounds / copy.ammo - 1;
			copy.bayDoors = Array.Empty<BayDoor>();
			Replace(launcher, copy);
		}

		var bridgePart = ship.transform.Find(layout.BridgePart).GetComponent<AircraftShipPart>();
		// The Resolute's hull parts are placed by its mod while loading; only its model stays put.
		if (ship.transform.Find("ResoluteVisual") is { } model)
		{
			var shift = model.position - bridgePart.transform.position;
			layout.Bridge += shift;
			layout.OutsideCamera += shift;
			layout.Pilot += shift;
		}
		var hangar = ship.GetComponentsInChildren<Hangar>(true).FirstOrDefault(h => h.spawnTransform != null);
		var airbase = ship.GetComponent<Airbase>(); // boats have none, and nothing that needs one

		// Propulsion
		var oldPropulsion = ship.GetComponentInChildren<ShipPropulsion>(true);
		var propulsion = (PlayerShipPropulsion)Cloner.CopyComponent(oldPropulsion, oldPropulsion.gameObject, typeof(PlayerShipPropulsion));
		propulsion.maxThrust = propulsion.thrust * layout.Flank;
		propulsion.steeringThrust *= layout.Steer;
		propulsion.damageThreshold = 30f;
		propulsion.inputSmoothing = 4f;
		propulsion.steerSmoothing = 1f;
		Replace(oldPropulsion, propulsion);

		// Ship systems, taken from the Dynamo
		foreach (var type in new[]
		{
			typeof(SmoothAircraftNetworkTransform), typeof(PowerSupply), typeof(FuelTank), typeof(ShipPartBridge),
			typeof(AirbaseAIFilter), typeof(DeploymentManager), typeof(ResupplyController), typeof(HornController)
		})
		{
			if (airbase == null && (type == typeof(AirbaseAIFilter) || type == typeof(DeploymentManager) || type == typeof(ResupplyController))) continue;
			var component = donor.GetComponent(type);
			if (component == null) throw new MissingComponentException($"{DonorKey} has no {type.Name}");
			map[component] = Cloner.CopyComponent(component, ship, type);
		}
		var powerSound = donor.GetComponent<PowerSupply>().source;
		map[powerSound] = CopyAudio(powerSound, ship);

		// The Dynamo's bridge interior, cameras, pilot and weapon controls
		var bridge = donor.transform.Find("Hull_Bridge");
		bridge.SetParent(bridgePart.transform, false);
		bridge.localPosition = layout.Bridge;
		bridge.localRotation = Quaternion.identity;
		foreach (var child in new[] { "Lookout", "mesh1", "destroyer_bridge_LOD1" }) Object.DestroyImmediate(bridge.Find(child).gameObject);
		foreach (var collider in bridge.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
		var donorRadar = bridge.Find("Hull_Radar");
		foreach (var child in donorRadar.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
		foreach (var renderer in donorRadar.GetComponents<Renderer>().Concat(bridge.GetComponents<Renderer>())) Object.DestroyImmediate(renderer);
		Replace(donorRadar.GetComponent<AircraftShipPart>(), bridgePart);
		Replace(donorRadar.GetComponent<Radar>(), ship.GetComponentInChildren<Radar>(true));
		donorRadar.name = "Horn";
		Replace(bridge.GetComponent<AeroPart>(), bridgePart);
		bridge.Find("extCamPoint").position = bridgePart.transform.position + layout.OutsideCamera;
		bridge.Find("targetCam").position = bridgePart.transform.position + layout.OutsideCamera;
		bridge.Find("pilot").position = bridgePart.transform.position + layout.Pilot;
		foreach (var renderer in donorAircraft.cockpitRenderers) renderer.enabled = false; // the console shows in bridge view only

		var sparks = donorAircraft.sparksEmitter.transform;
		sparks.SetParent(ship.transform, false);

		map[donor] = ship;
		map[donor.transform] = ship.transform;
		map[donor.GetComponent<Rigidbody>()] = ship.GetComponent<Rigidbody>();
		map[donor.GetComponent<AircraftShipPart>()] = hull;
		map[donor.GetComponent<Airbase>()] = airbase;
		var donorHangar = donor.GetComponentInChildren<Hangar>(true);
		map[donorHangar] = hangar;
		map[donorHangar.gameObject] = hangar?.gameObject;
		map[donorHangar.spawnTransform] = hangar?.spawnTransform;

		if (layout.Cargo > 0)
		{
			// The Dynamo only lets helicopters use its deck, and has little room for them.
			Object.DestroyImmediate(ship.GetComponent<AirbaseAIFilter>());
			ship.GetComponent<DeploymentManager>().maxPoints = layout.Cargo;
		}

		var damage = ship.GetComponent<ShipPartBridge>();
		damage.parts = new List<AircraftShipPart>();
		damage.damageControlAvailable = oldShip.damageControlAvailable;
		damage.damageControlDeploymentThreshold = oldShip.damageControlDeploymentThreshold;
		damage.wakeParticles = oldShip.wakeParticles;
		damage.waterSounds = oldShip.waterSounds;
		damage.hullSounds = oldShip.hullSounds;

		if (airbase != null) airbase.airbaseSettings.UniqueName = "bote_" + key;

		// Point everything at the new components, then drop what they replaced.
		Object Rewire(Object old)
		{
			if (old == null) return null;
			if (map.TryGetValue(old, out var now)) return now;
			var transform = old is GameObject go ? go.transform : (old as Component)?.transform;
			if (transform == null || !transform.IsChildOf(donor.transform)) return old;
			Plugin.Log.LogWarning($"{key}: nothing replaces the Dynamo's {transform.name} ({old.GetType().Name}), cleared");
			return null;
		}
		foreach (var behaviour in ship.GetComponentsInChildren<MonoBehaviour>(true))
			if (behaviour != null && !replaced.Contains(behaviour))
				Cloner.RemapFields(behaviour, Rewire, $"{behaviour.name}/{behaviour.GetType().Name}");
		// The Dynamo's hangar and engine share one object; the frigate keeps them apart.
		ship.GetComponent<PowerSupply>().powerSources = new[] { propulsion.gameObject };
		foreach (var type in new[] { typeof(ShipAI), typeof(ShipNetworkTransform), typeof(FireControl), typeof(UnitCommand) })
			foreach (var component in ship.GetComponentsInChildren(type, true)) Object.DestroyImmediate(component);
		foreach (var component in replaced) Object.DestroyImmediate(component);
		Object.DestroyImmediate(donor);

		mounts = BuildWeapons(ship, aircraft.weaponManager, key, layout.Slots, GunIcon(donorDefinition));

		var parameters = Object.Instantiate(donorDefinition.aircraftParameters);
		parameters.name = key + "_Params";
		parameters.aircraftName = source.unitName;
		parameters.DefaultPlayerLoadout = new Loadout
		{
			_mounts = aircraft.weaponManager.hardpointSets.Select(s => new Loadout.InspectorMount { WeaponMount = s.weaponOptions[1] }).ToList()
		};
		parameters.StandardLoadouts = Array.Empty<StandardLoadout>();
		// BOTE fills in the generic ones it keeps for addon ships.
		parameters.StatusDisplay = null;
		parameters.HUDExtras = null;
		parameters.hideFlags = HideFlags.DontUnloadUnusedAsset;

		var definition = Object.Instantiate(donorDefinition);
		Cloner.CopyFields(source, definition);
		definition.name = key;
		definition.jsonKey = key;
		definition.disabled = false;
		definition.unitPrefab = ship;
		definition.aircraftParameters = parameters;
		definition.hideFlags = HideFlags.DontUnloadUnusedAsset;
		((Unit)aircraft).definition = definition;
		definition.CacheMass();
		definition.aircraftInfo.emptyWeight = definition.mass;
		definition.aircraftInfo.maxWeight = definition.mass * 2f;
		definition.aircraftInfo.maxSpeed = source.shipInfo.topSpeed;

		Plugin.Log.LogInfo($"{key}: {ship.GetComponentsInChildren<AircraftShipPart>(true).Length} hull parts, {definition.mass / 1000f:0} t, weapons: "
			+ string.Join(", ", aircraft.weaponManager.hardpointSets.Select(s => $"{s.name} x{s.hardpoints.Count}")));
		return definition;
	}

	// One weapon slot for each type of weapon, holding every turret or launcher of that type, unless the layout splits them up.
	private static List<WeaponMount> BuildWeapons(GameObject ship, WeaponManager manager, string key, Slot[] slots, Sprite gunIcon)
	{
		var mounts = new List<WeaponMount>();
		var sets = new List<HardpointSet>();
		var groups = ship.GetComponentsInChildren<Weapon>(true)
			.GroupBy(w => (Info: Main(w), Slot: Array.FindIndex(slots, s => w.GetComponentsInParent<Transform>(true).Any(t => s.Places.Contains(t.name)))))
			.OrderByDescending(g => g.Key.Info.pierceDamage + g.Key.Info.blastDamage)
			.ThenBy(g => g.Key.Info.name, StringComparer.Ordinal)
			.ThenBy(g => g.Key.Slot);
		foreach (var group in groups)
		{
			var info = group.Key.Info;
			var slot = group.Key.Slot < 0 ? null : slots[group.Key.Slot];
			if (info.weaponIcon == null) info.weaponIcon = gunIcon;
			if (string.IsNullOrEmpty(info.shortName)) info.shortName = info.weaponName;
			var places = group.GroupBy(w => w.GetComponentInParent<Turret>(true)?.transform ?? w.transform).ToList();
			var name = info.nuclear ? info.weaponName + " (Nuclear)" : info.weaponName;
			var launcher = group.First() as NetworkMissileLauncher;
			var cells = launcher != null && launcher.GetComponentInParent<Turret>(true) == null;

			WeaponMount Mount(string id, WeaponInfo weapon, string label, int rounds, int total, string description)
			{
				var mount = ScriptableObject.CreateInstance<WeaponMount>();
				mount.name = mount.jsonKey = $"{key}_{id}";
				mount.info = weapon;
				mount.mountName = $"{label} x{(cells ? total : places.Count)}";
				mount.description = description;
				mount.ammo = rounds;
				mount.GearSafety = false;
				mount.GroundSafety = false;
				mount.sortWeapons = false;
				mount.prefab = new GameObject(mount.name);
				mount.prefab.transform.SetParent(Holder, false);
				mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
				mounts.Add(mount);
				return mount;
			}

			var stock = Mount(slot == null ? info.name : $"{slot.Name}_{info.name}", info, name, places[0].Where(w => w.info == info).Sum(Rounds), group.Sum(Rounds), info.description);
			Mounts[stock] = cells && slot != null ? (launcher, launcher.ammo, launcher.magazineCount) : default;
			var options = new List<WeaponMount> { null, stock }; // the game treats the first option as "empty"
			foreach (var option in Options(slot, cells))
			{
				if (option == slot.Stock) continue;
				WeaponMount same = null;
				if (!Encyclopedia.WeaponLookup.TryGetValue(option, out var theirs) || (cells && !Encyclopedia.WeaponLookup.TryGetValue(slot.Stock, out same)))
				{
					Plugin.Log.LogWarning($"{key}: BOTE has no {option} or {slot.Stock}, left out of {slot.Name}");
					continue;
				}
				if (!cells)
				{
					options.Add(theirs);
					continue;
				}
				// The same launcher with another missile, and as many more or fewer as BOTE gives its own ships.
				var like = theirs.prefab.GetComponentInChildren<NetworkMissileLauncher>(true);
				var (ammo, magazines) = Fit(Rounds(launcher), launcher.launchTransforms.Length, Rounds(like), Rounds(same.prefab.GetComponentInChildren<NetworkMissileLauncher>(true)));
				var mount = Mount($"{slot.Name}_{option}", like.info, like.info.weaponName, ammo * (1 + magazines), ammo * (1 + magazines) * places.Count, theirs.description);
				Mounts[mount] = (like, ammo, magazines);
				options.Add(mount);
			}

			sets.Add(new HardpointSet
			{
				name = slot?.Name ?? name,
				SymmetryName = "",
				precludingHardpointSets = new List<byte>(),
				weaponOptions = options,
				hardpoints = places.Select(place => new Hardpoint
				{
					transform = slot == null || cells ? place.Key : Base(place.Key, slot.Base),
					part = place.Key.GetComponentInParent<UnitPart>(true),
					bayDoors = Array.Empty<BayDoor>(),
					pylonOptions = Array.Empty<Hardpoint.HardpointPylon>(),
					BuiltInWeapons = Array.Empty<Weapon>(),
					BuiltInTurrets = Array.Empty<Turret>()
				}).ToList()
			});
		}
		manager.hardpointSets = sets.ToArray();
		return mounts;
	}

	private static IEnumerable<string> Options(Slot slot, bool cells)
	{
		if (slot == null) return Array.Empty<string>();
		var loads = cells ? new[] { AntiShipLoads, AntiAirLoads }.FirstOrDefault(l => slot.Stock.StartsWith(l)) : null;
		if (loads == null) return slot.Options;
		return slot.Options.Union(Encyclopedia.WeaponLookup.Keys.Where(k => k.StartsWith(loads, StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal));
	}

	// A turret with both guns and missiles counts as its guns; the missiles come along with it.
	private static WeaponInfo Main(Weapon weapon)
	{
		var turret = weapon.GetComponentInParent<Turret>(true);
		return turret == null ? weapon.info : turret.GetComponentInChildren<Weapon>(true).info;
	}

	// Rounds per load and spare loads. A launcher reloads all at once, so the total is rounded down to whole loads.
	internal static (int Ammo, int Magazines) Fit(int rounds, int tubes, int theirs, int theirStock)
	{
		var total = Mathf.Max(1, (rounds * theirs + theirStock / 2) / theirStock);
		var loads = (total + tubes - 1) / tubes;
		return (total / loads, loads - 1);
	}

	// Other turrets stand in the same spot, on the deck and facing the same way.
	private static Transform Base(Transform turret, float height)
	{
		var place = new GameObject(turret.name + "_Base").transform;
		place.SetParent(turret.parent, false);
		place.localRotation = turret.localRotation;
		place.localPosition = turret.localPosition + turret.localRotation * Vector3.down * height;
		place.localScale = Vector3.one / turret.parent.lossyScale.x; // some turret mounts are resized
		place.gameObject.AddComponent<TurretBase>().builtIn = turret.GetComponent<Turret>();
		return place;
	}

	// Launchers without tubes of their own place their missiles in a grid, or fire them all from one spot.
	private static Transform[] Cells(MissileLauncher launcher)
	{
		var grid = launcher.cellColumns * launcher.cellRows;
		var parent = launcher.launchTransforms.Length > 0 ? launcher.launchTransforms[0] : launcher.transform;
		return Enumerable.Range(0, grid > 1 ? grid : launcher.ammo).Select(i =>
		{
			var cell = new GameObject("cell" + i).transform;
			cell.SetParent(parent, false);
			if (grid > 1) cell.localPosition = new Vector3(i % launcher.cellColumns, i / launcher.cellColumns) * launcher.cellSeperation;
			return cell;
		}).ToArray();
	}

	private static int Rounds(Weapon weapon) => weapon switch
	{
		Gun gun => gun.magazineCapacity * (1 + gun.magazines),
		NetworkMissileLauncher launcher => launcher.ammo * (1 + launcher.magazineCount),
		_ => weapon.ammo
	};

	private static Sprite GunIcon(AircraftDefinition donor) =>
		donor.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets
			.SelectMany(s => s.weaponOptions)
			.FirstOrDefault(m => m != null && m.info != null && m.info.gun && m.info.weaponIcon != null)?.info.weaponIcon;

	private static AudioSource CopyAudio(AudioSource from, GameObject to)
	{
		var copy = to.AddComponent<AudioSource>();
		copy.clip = from.clip;
		copy.outputAudioMixerGroup = from.outputAudioMixerGroup;
		copy.playOnAwake = from.playOnAwake;
		copy.loop = from.loop;
		copy.volume = from.volume;
		copy.pitch = from.pitch;
		copy.spatialBlend = from.spatialBlend;
		copy.rolloffMode = from.rolloffMode;
		copy.minDistance = from.minDistance;
		copy.maxDistance = from.maxDistance;
		return copy;
	}

	// The same on every machine, so multiplayer clients agree on the prefab.
	private static int StableHash(string text)
	{
		unchecked
		{
			var hash = (int)2166136261;
			foreach (var c in text) hash = (hash ^ c) * 16777619;
			return hash;
		}
	}
}
