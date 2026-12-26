using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BoscaliOceanTrainingExercise;
using BoscaliOceanTrainingExercise.Systems;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace BoteCustom;

// Lets a player's ship fire its launch cells by itself, the way its turrets do. Holding the turrets' fire holds these too,
// and the weapon the player has selected stays theirs, as with a turret.
internal static class LaunchCells
{
	private const string Key = "Launch Cells at Will";
	private const float Interval = 0.5f;
	// A shot counts for this long even if the missile has not shown up yet: hatches have to open, and a server has to answer.
	private const float ShotMemory = 5f;

	internal static ConfigEntry<bool> AtWill;

	private static readonly List<(Unit Target, float At)> shots = new();
	private static List<TrackingInfo> tracks = new();
	private static float next;

	internal static void Setup(ConfigFile config)
	{
		AtWill = config.Bind("Ships", "Launch cells engage at will", false,
			"Your ship fires its missile cells by itself while its turrets are set to engage at will. Never nuclear weapons, or the weapon you have selected. Can also be switched in the radial menu, or with a key under BOTE in the controls.");
		Mod_Input.customActions.Add((Key, KeyboardKeyCode.None));
	}

	internal static bool Has(Aircraft ship) => ship.definition.IsShipDefinition() && ship.weaponStations.Any(IsCells);

	private static bool IsCells(WeaponStation station) =>
		!station.HasTurret() && station.Weapons.Count > 0 && station.Weapons[0] is NetworkMissileLauncher
		&& station.WeaponInfo is { nuclear: false, strategic: false, laserGuided: false };

	internal static void Toggle()
	{
		AtWill.Value = !AtWill.Value;
		SceneSingleton<AircraftActionsReport>.i.ReportText("Launch cells set to " + (AtWill.Value ? "engage at will" : "fire by hand"), 4f);
	}

	internal static void Update()
	{
		if (!GameManager.GetLocalAircraft(out var ship) || ship.disabled || !Has(ship)) return;
		if (GameManager.flightControlsEnabled && GameManager.playerInput.GetButtonDown("BOTE:" + Key)) Toggle();
		if (!AtWill.Value || Time.time < next) return;
		next = Time.time + Interval;
		if (ship.LocalSim && ship.NetworkHQ != null && SceneSingleton<CombatHUD>.i.turretAutoControl) Engage(ship);
	}

	// One missile at a time, at whatever needs it most, from the cheapest cells that can do it.
	private static void Engage(Aircraft ship)
	{
		var ready = ship.weaponStations.Where(s => IsCells(s) && s != ship.weaponManager.currentWeaponStation
			&& s.Ready() && !s.SalvoInProgress && !s.SafetyIsOn(ship)).ToList();
		if (ready.Count == 0) return;
		shots.RemoveAll(s => Time.time - s.At > ShotMemory);

		WeaponStation chosen = null;
		Unit target = null;
		var best = 0f;
		tracks = ship.NetworkHQ.GetTargetsWithinRange(tracks, ship.transform, ready.Max(s => s.WeaponInfo.targetRequirements.maxRange), false);
		foreach (var track in tracks)
		{
			if (!track.TryGetUnit(out var unit) || unit.disabled) continue;
			var distance = FastMath.Distance(ship.GlobalPosition(), track.GetPosition());
			var underway = Mathf.Max(track.missileAttacks, shots.Count(s => s.Target == unit));
			var cheapest = float.MaxValue;
			foreach (var station in ready)
			{
				var info = station.WeaponInfo;
				var needed = info.CalcAttacksNeeded(unit);
				var cost = info.costPerRound * Mathf.Ceil(needed);
				if (underway >= needed || cost >= cheapest || distance < info.targetRequirements.minRange || !Worth(unit, cost)) continue;
				var score = CombatAI.AnalyzeTarget(station, ship, track, out _, 0f, distance);
				if (score.opportunity <= 0f || info.targetRequirements.lineOfSight && !unit.LineOfSight(ship.transform.position, 1000f)) continue;
				cheapest = cost;
				var rank = score.GetCombinedScore() * (unit is Missile missile && missile.targetID == ship.persistentID ? 1e6f : 1f);
				if (target != unit && rank <= best) continue;
				(chosen, target, best) = (station, unit, rank);
			}
		}
		if (target == null) return;
		shots.Add((target, Time.time));
		chosen.LaunchMount(ship, target, default);
	}

	// Guided shells and small rockets are left to the guns, and nothing is worth more missiles than it costs itself.
	private static bool Worth(Unit unit, float cost) => unit.definition.value >= (unit is Missile ? 0.06f : cost);
}

internal sealed class LaunchCellsAction : CustomMenuAction
{
	public override bool AllowedOnAircraft(Aircraft aircraft) => LaunchCells.Has(aircraft);

	public override void TriggerAction(Aircraft aircraft) => LaunchCells.Toggle();
}

[HarmonyPatch(typeof(RadialMenuMain), nameof(RadialMenuMain.SetupMain))]
internal static class LaunchCellsMenuPatch
{
	private static LaunchCellsAction action;

	private static void Prefix(RadialMenuMain __instance)
	{
		var actions = __instance.actionsMain;
		// BOTE swaps in menus of its own; only the game's main menu has the game's actions.
		if (actions.All(a => a is CustomMenuAction) || action != null && actions.Contains(action)) return;
		var turrets = actions.Concat(__instance.actionsWeapons).FirstOrDefault(a => a.actionType == RadialMenuAction.ActionType.TurretAuto) ?? actions[0];
		if (action == null)
		{
			action = ScriptableObject.CreateInstance<LaunchCellsAction>();
			action.hideFlags = HideFlags.DontUnloadUnusedAsset;
			action.DisplayName = "Launch Cells at Will";
		}
		action.iconSprite = turrets.iconSprite;
		action.backgroundSprite = turrets.backgroundSprite;
		action.backgroundColorActive = turrets.backgroundColorActive;
		action.backgroundColorInactive = turrets.backgroundColorInactive;
		__instance.actionsMain = actions.Append(action).ToArray();
	}
}
