using System;
using System.Collections.Generic;
using System.Linq;
using Blueprinter.Ops;
using BoscaliOceanTrainingExercise;
using BoscaliOceanTrainingExercise.ForwardOperatingBase;
using BoscaliOceanTrainingExercise.ServerConfig;
using HarmonyLib;
using UnityEngine;

namespace BoteCustom;

// Runs once every BOTE ship is known, and just before BOTE lists all deployable units in its config file.
[HarmonyPatch(typeof(UnitConfig), nameof(UnitConfig.LoadOrCreateConfig))]
internal static class AddAircraft
{
	private const string Converted = "_BOTE"; // ends the name of a ship from another mod, made playable

	// Which ship of the game each BOTE ship is the player version of, or most like. Any other BOTE ship counts as a Destroyer1.
	internal static readonly Dictionary<string, string[]> Twins = new()
	{
		["Frikate1"] = new[] { "Frigate1" },
		["SmallKarrier"] = new[] { "SmallCarrier1" },
		["AssaultKarrier"] = new[] { "AssaultCarrier1" },
		["FleetKarrier"] = new[] { "FleetCarrier1" },
		["P_SuperCarrier1_BOTE"] = new[] { "FleetCarrier1" },
		["Aryx_EscortCarrier1_BOTE"] = new[] { "FleetCarrier1" },
		["Aryx_StrikeCarrier1_BOTE"] = new[] { "AssaultCarrier1" },
	};

	private static void Prefix()
	{
		try
		{
			var requests = Requests().Where(r => r.Aircraft != null && r.Aircraft.unitPrefab != null && !r.Aircraft.IsShipDefinition()).ToList();
			foreach (var ship in ModAssets.i.ShipDefinitions) AddTo(ship, requests);
		}
		catch (Exception e)
		{
			Plugin.Log.LogError($"Could not add modded aircraft to BOTE ships: {e}");
		}
	}

	// Every aircraft mod tells Blueprinter which hangars of which ships it fits.
	private static IEnumerable<(string Unit, string Hangar, AircraftDefinition Aircraft)> Requests()
	{
		foreach (var (unit, hangar, aircraft) in OpAddAircraftToHangarsHandler.Pending) yield return (unit, hangar, aircraft);
		foreach (var (key, aircraft) in OpAddToHangarHandler.Pending.Concat(OpFindAircraftToHangarHandler.Pending))
		{
			var parts = key.Split(new[] { "__" }, 2, StringSplitOptions.None);
			if (parts.Length == 2) yield return (parts[0], parts[1], aircraft);
		}
		// The stock aircraft of converted ships are not in any BOTE cargo list yet.
		foreach (var ship in ModAssets.i.ShipDefinitions)
			if (ship != null && ship.jsonKey.EndsWith(Converted) && Encyclopedia.Lookup.TryGetValue(Original(ship.jsonKey), out var source))
				foreach (var hangar in source.unitPrefab.GetComponentsInChildren<Hangar>(true))
					foreach (var aircraft in hangar.availableAircraft)
						yield return (source.jsonKey, hangar.name, aircraft);
	}

	private static string Original(string ship) => ship.EndsWith(Converted) ? ship.Substring(0, ship.Length - Converted.Length) : ship;

	// The hangars that take the aircraft: the ones with that name, or else the ones that already hold the same kind.
	private static IEnumerable<Hangar> Fitting(Hangar[] hangars, string name, bool deck)
	{
		if (hangars.Length == 1) return hangars;
		var named = hangars.Where(h => Same(h.name, name)).ToList();
		return named.Count > 0 ? named : hangars.Where(h => h.availableAircraft.Any(a => a != null && a.jsonKey == (deck ? "UtilityHelo1" : "Multirole1"))).ToList();
	}

	private static void AddTo(AircraftDefinition ship, List<(string Unit, string Hangar, AircraftDefinition Aircraft)> requests)
	{
		if (ship == null || ship.unitPrefab == null || !ship.unitPrefab.TryGetComponent<DeploymentManager>(out var manager)) return;
		var hangars = ship.unitPrefab.GetComponentsInChildren<Hangar>(true);
		var filter = ship.unitPrefab.GetComponent<AirbaseAIFilter>();
		var twin = TwinOf(ship.jsonKey);
		var added = new List<string>();

		foreach (var (unit, hangarName, aircraft) in requests)
		{
			if (!twin.Any(t => Same(unit, t)) && !Same(unit, ship.jsonKey) && !Same(unit, Original(ship.jsonKey))) continue;
			// What fits a destroyer needs no runway.
			var deck = requests.Any(r => r.Aircraft == aircraft && Same(r.Unit, "Destroyer1"));
			foreach (var hangar in Fitting(hangars, hangarName, deck))
			{
				if (!hangar.availableAircraft.Contains(aircraft)) hangar.availableAircraft = hangar.availableAircraft.AddToArray(aircraft);
				if (manager.deployableUnits.Any(u => u != null && u.JsonKey == aircraft.jsonKey)) continue;
				manager.deployableUnits.Add(Deployable(aircraft));
				if (filter != null && !filter.CanSpawnAircraft(aircraft.jsonKey)) filter.AddAllowedKey(aircraft.jsonKey);
				added.Add(aircraft.unitName);
			}
		}
		if (added.Count > 0) Plugin.Log.LogInfo($"{ship.unitName}: {string.Join(", ", added)}");
	}

	internal static string[] TwinOf(string ship) => Twins.TryGetValue(ship, out var twin) ? twin : new[] { "Destroyer1" };

	private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

	// One shared entry per aircraft: BOTE looks it up by key when it sends cargo over the network or takes an aircraft back.
	private static DeployableUnit Deployable(AircraftDefinition aircraft)
	{
		var all = ModAssets.i.AllDeployableUnits;
		if (all.TryGetValue(aircraft.jsonKey, out var known)) return known;
		var unit = ScriptableObject.CreateInstance<DeployableAircraft>();
		unit.hideFlags = HideFlags.DontUnloadUnusedAsset;
		unit.name = unit.unitName = aircraft.unitName;
		unit.description = aircraft.description;
		unit.unitDefinition = aircraft;
		unit.icon = aircraft.mapIcon;
		unit.pointCost = Points(aircraft.value);
		all.Add(aircraft.jsonKey, unit);
		return unit;
	}

	// Close to BOTE's own numbers: Cricket (12m) 60, Chicane (31m) 100, Vortex (90m) 200, Ifrit (126m) 250, Medusa (145m) 300.
	internal static int Points(float value) => (int)Math.Round((60 + 1.6f * value) / 10) * 10;
}
