using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// On land the FQ-102 Hydra leaves from a launcher truck. Its mod only does that at revetments and helipads, so here the
// pad of a BOTE ship counts as a helipad, and the truck is made to work on a deck that moves.
internal static class HydraLaunch
{
	internal const string Guid = "com.minec.Hydra";
	private const string Key = "P_MiniDrone1";
	private const float TruckHeight = 1.7f; // the bed above the ground, as in Hydra's own patch
	private const float TruckCentre = 1.94f; // the middle of the truck, ahead of the drone's origin

	// Hydra forgets the hangar as soon as it has read its name.
	private static readonly ConditionalWeakTable<Aircraft, Hangar> hangars = new();

	internal static bool Installed => Plugin.Has(Guid);

	private static bool OnShip(Hangar hangar) => hangar != null && hangar.attachedUnit is Aircraft ship && ship.definition.IsShipDefinition();

	private static bool TryGetHangar(Aircraft drone, out Hangar hangar)
	{
		hangar = null;
		return drone != null && hangars.TryGetValue(drone, out hangar);
	}

	// Hangars with an elevator spawn the drone below deck. The last tenth of the way fits in the launch countdown.
	internal static bool BelowDeck(Aircraft drone) =>
		TryGetHangar(drone, out var hangar) && hangar != null && hangar.elevator && hangar.waitForOpenBeforeSpawn && hangar.doorState.openAmount > 0.1f;

	[HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
	private static class Place
	{
		private static bool Prepare() => Installed;

		// BOTE spawns the aircraft in a prefix of its own, so a later change to the position comes too late.
		[HarmonyPriority(Priority.First)]
		private static void Prefix(GameObject prefab, ref GlobalPosition globalPosition, ref Quaternion rotation, Hangar spawningHangar)
		{
			if (!OnShip(spawningHangar) || !prefab.TryGetComponent<Aircraft>(out var drone) || drone.definition.jsonKey != Key) return;
			ClearDeck(spawningHangar);
			var pad = spawningHangar.spawnTransform;
			var ship = spawningHangar.attachedUnit.transform;
			// Over the stern, away from the superstructure. The Atlas has its pad ahead of the bridge and launches over the bow.
			var direction = ship.InverseTransformPoint(pad.position).z > 0f ? ship.forward : -ship.forward;
			rotation = Quaternion.LookRotation(direction, pad.up);
			globalPosition = pad.GlobalPosition() + pad.up * (drone.definition.spawnOffset.y + TruckHeight) - direction * TruckCentre;
		}
	}

	// Both the truck and the rockets ask this where the drone came from.
	[HarmonyPatch]
	private static class CountAsHelipad
	{
		private static bool Prepare() => Installed;

		private static MethodBase TargetMethod() => Method("AircraftLaunchBooster", "TryGetSpawnHangarKey");

		private static void Prefix(Aircraft aircraft)
		{
			if (aircraft != null && OnShip(aircraft.NetworkspawningHangar) && !hangars.TryGetValue(aircraft, out _))
				hangars.Add(aircraft, aircraft.NetworkspawningHangar);
		}

		private static void Postfix(Aircraft aircraft, ref string key)
		{
			if (TryGetHangar(aircraft, out _)) key = "Helipad";
		}
	}

	[HarmonyPatch]
	private static class PutOnDeck
	{
		private static bool Prepare() => Installed;

		private static MethodBase TargetMethod() => Method("AircraftLaunchPlatform", "Start");

		private static void Postfix(MonoBehaviour __instance, Aircraft ___aircraft, bool ___conditionsMet)
		{
			if (!___conditionsMet || !TryGetHangar(___aircraft, out var hangar) || hangar == null) return;
			ClearDeck(hangar);
			__instance.gameObject.AddComponent<DeckTruck>().Attach(hangar, ___aircraft);
		}
	}

	[HarmonyPatch]
	private static class WaitForElevator
	{
		private static bool Prepare() => Installed;

		private static MethodBase[] TargetMethods() => new[] { Method("AircraftLaunchPlatform", "Update"), Method("AircraftLaunchBooster", "Update") };

		private static bool Prefix(Aircraft ___aircraft) => !BelowDeck(___aircraft);
	}

	// The rockets hold the heading the drone had when it spawned, but the ship may have turned since.
	[HarmonyPatch]
	private static class HoldHeading
	{
		private static bool Prepare() => Installed;

		private static MethodBase TargetMethod() => Method("AircraftLaunchBooster", "StartFiring");

		private static void Prefix(MonoBehaviour __instance, Aircraft ___aircraft, ref float ___initialYawAngle)
		{
			if (TryGetHangar(___aircraft, out _)) ___initialYawAngle = __instance.transform.eulerAngles.y;
		}
	}

	// The last truck stays for a few seconds after its launch, longer than the hangar waits.
	private static void ClearDeck(Hangar hangar)
	{
		foreach (var truck in Object.FindObjectsByType<DeckTruck>(FindObjectsSortMode.None))
			if (truck.Hangar == hangar) Object.Destroy(truck.gameObject);
	}

	private static MethodBase Method(string type, string name) =>
		AccessTools.Method(AccessTools.TypeByName("Hydra." + type), name) ?? throw new MissingMethodException("Hydra." + type, name);
}

// Carries the launcher truck, which Hydra leaves standing in the world, along with the ship or its elevator.
internal class DeckTruck : MonoBehaviour
{
	internal Hangar Hangar { get; private set; }
	private Aircraft drone;
	private Turbojet[] engines;
	private Transform deck;
	private Rigidbody body;
	private Vector3 position;
	private Quaternion rotation;

	internal void Attach(Hangar hangar, Aircraft drone)
	{
		Hangar = hangar;
		this.drone = drone;
		engines = drone.GetComponentsInChildren<Turbojet>();
		deck = hangar.elevator && hangar.doors.Length > 0 ? hangar.doors[0].transform : hangar.spawnTransform;
		position = deck.InverseTransformPoint(transform.position);
		rotation = Quaternion.Inverse(deck.rotation) * transform.rotation;

		var ship = (Aircraft)hangar.attachedUnit;
		var hull = ship.GetComponentsInChildren<Collider>(true)
			.Concat(ship.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Collider>(true)))
			.Distinct().ToArray();
		foreach (var mine in GetComponentsInChildren<Collider>(true))
			foreach (var theirs in hull)
				Physics.IgnoreCollision(mine, theirs);

		// Kinematic, so that the drone standing on it is carried along.
		body = gameObject.AddComponent<Rigidbody>();
		body.isKinematic = true;
		body.interpolation = RigidbodyInterpolation.Interpolate;
	}

	private void FixedUpdate()
	{
		if (deck == null || Hangar == null) return;
		var target = deck.TransformPoint(position);
		// Where the deck will be after this physics step, or the truck would trail behind.
		var ship = Hangar.attachedUnit.rb;
		if (ship != null) target += ship.GetPointVelocity(target) * Time.fixedDeltaTime;
		body.MovePosition(target);
		body.MoveRotation(deck.rotation * rotation);

		// At full thrust the drone would slide off, so the engine only spools up during the countdown.
		if (HydraLaunch.BelowDeck(drone))
			foreach (var engine in engines)
				if (engine != null) engine.rpm = 0f;
	}
}
