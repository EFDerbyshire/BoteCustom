using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// The bridge screen of a player's ship: what the turrets are tracking, the state of the hull and the missiles on their way in,
// in place of the readouts that only mean something on an aircraft.
[HarmonyPatch(typeof(TacScreen), nameof(TacScreen.Initialize))]
internal static class ShipScreenPatch
{
	private static void Postfix(TacScreen __instance, Aircraft aircraft)
	{
		if (aircraft.definition.IsShipDefinition()) ShipScreen.Build(__instance);
	}
}

// The game always draws a fighter's sweep, 26 degrees to either side of the bow. This draws what the ship's radar really covers.
[HarmonyPatch(typeof(TacScreen), nameof(TacScreen.ScanRadar))]
internal static class RadarSweepPatch
{
	private static void Postfix(TacScreen __instance)
	{
		if (!__instance.aircraft.definition.IsShipDefinition() || __instance.aircraft.radar is not Radar radar) return;
		__instance.scanLine.transform.localEulerAngles = Vector3.forward * SweepAngle(radar.radarCone, Time.timeSinceLevelLoad);
	}

	// One turn or one swing there and back in 4 seconds, the time between scans. The cone is measured from the bow, and 0 is no limit.
	internal static float SweepAngle(float cone, float time) =>
		cone <= 0f || cone >= 180f ? time * -90f % 360f : Mathf.Sin(time * 0.5f * Mathf.PI) * cone;
}

internal sealed class ShipScreen : HUDApp
{
	private const float Interval = 0.25f;
	private const int TurretRows = 13, SectionRows = 3, MissileRows = 3;

	// The Destrier's own names. Those of the other ships follow from what a section is and where it sits.
	private static readonly Dictionary<string, string> SectionNames = new()
	{
		["Armour_L"] = "Port belt", ["Armour_R"] = "Stbd belt",
		["Armour_RL"] = "Port belt aft 1", ["Armour_RR"] = "Stbd belt aft 1",
		["Armour_RRL"] = "Port belt aft 2", ["Armour_RRR"] = "Stbd belt aft 2",
		["Armour_FL"] = "Port belt fwd 1", ["Armour_FR"] = "Stbd belt fwd 1",
		["Armour_FFL"] = "Port belt fwd 2", ["Armour_FFR"] = "Stbd belt fwd 2",
		["Armour_FFFL"] = "Port belt fwd 3", ["Armour_FFFR"] = "Stbd belt fwd 3",
		["Turret_A_Base"] = "Turret 1 base", ["Turret_X_Base"] = "Turret 2 base", ["Turret_C_Base"] = "Turret 3 base",
		["Bow_F"] = "Bow", ["Bow_R"] = "Forward hull", ["Missile_Deck"] = "Missile deck", ["Exhaust"] = "Funnel",
		["SuperStructure_F"] = "Fwd structure", ["SuperStructure_R"] = "Aft structure",
		["Mast_F"] = "Fwd mast", ["Mast_R"] = "Aft mast", ["Platform_L"] = "Port platform", ["Platform_R"] = "Stbd platform"
	};
	private static readonly Regex ShipPrefix = new(@"^(?:(?:Aryx|P|1509)_)?[A-Za-z]*(?:Frigate|Carrier|cruiser|boat|USV|Ship)\d*_", RegexOptions.IgnoreCase);
	// First match wins; anything else is part of the hull.
	private static readonly (string Part, string Name)[] SectionKinds =
	{
		("hangar", "hangar"), ("helipad", "helipad"), ("radar", "radar"), ("radome", "radar"), ("arrays", "radar"), ("antenna", "mast"), ("mast", "mast"),
		("tower", "tower"), ("bridge", "bridge"), ("super", "structure"), ("elevator", "elevator"), ("exhaust", "funnel"), ("missile", "missile deck"),
		("launcher", "missile deck"), ("deck", "deck"), ("crane", "crane"), ("sponson", "sponson"), ("rudder", "rudder"), ("waterjet", "waterjet"),
		("cover", "cover"), ("bow", "bow"), ("stern", "stern")
	};

	private Aircraft ship;
	private ShipPartBridge damage;
	private PlayerShipPropulsion[] engines;
	private TurbineEngine[] turbines;
	private float repairCapacity, nextUpdate;
	private bool failed, hasRadar;
	private TextMeshProUGUI turretText, damageText, missileText;
	private StatusGauges gauges;
	private List<(string Name, Turret Turret)> turrets;
	private List<(string Name, AircraftShipPart Part)> sections;
	private string good, warn, bad;

	internal static void Build(TacScreen screen)
	{
		var canvas = screen.canvas.transform;
		var gauges = canvas.GetComponentInChildren<StatusGauges>(true);
		var apps = screen.GetComponent<MFDAppManager>();
		var hidden = new[] { "SystemStatus", "BasicFlightInstrument" }.Select(canvas.Find).ToArray();
		// BOTE's Annex has a smaller console, filled by its radar.
		if (gauges == null || apps == null || hidden.Any(h => h == null))
		{
			Plugin.Log.LogInfo($"{screen.name} has another layout, so it stays as it is");
			return;
		}
		// The Expansion 2082 ships have no weapon panel.
		foreach (var panel in hidden.Append(canvas.Find("RightPanel/WeaponPanel")).Where(p => p != null)) panel.gameObject.SetActive(false);

		if (screen.radarCone != null) screen.radarCone.gameObject.SetActive(false); // the fighter's cone, see RadarSweepPatch

		var display = new GameObject("ShipScreen", typeof(RectTransform)).AddComponent<ShipScreen>();
		display.gameObject.layer = canvas.gameObject.layer;
		display.transform.SetParent(canvas, false);
		var area = (RectTransform)display.transform;
		area.anchorMin = Vector2.zero;
		area.anchorMax = Vector2.one;
		area.offsetMin = area.offsetMax = Vector2.zero;
		display.gauges = gauges;
		// The console shows parts of the 1024 x 512 canvas: the top 361 rows on the upper monitor, with the target camera over
		// the left 589 columns, and below it 428-618 x 366-511 and 798-988 x 362-508 on two small ones. The rest is never seen.
		display.turretText = Text(area, gauges.massValue.font, 18f, 600f, 8f, 418f, 344f);
		display.damageText = Text(area, gauges.massValue.font, 14f, 436f, 374f, 178f, 132f);
		display.missileText = Text(area, gauges.massValue.font, 14f, 805f, 370f, 178f, 132f);
		// Last, so it writes over the mass and thrust readouts after the gauges have.
		apps.apps = apps.apps.Where(a => a.gameObject.activeInHierarchy).Append(display).ToArray();
	}

	private static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, float size, float left, float top, float width, float height)
	{
		var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
		text.gameObject.layer = parent.gameObject.layer;
		text.transform.SetParent(parent, false);
		var area = text.rectTransform;
		area.anchorMin = area.anchorMax = area.pivot = new Vector2(0f, 1f);
		area.anchoredPosition = new Vector2(left, -top);
		area.sizeDelta = new Vector2(width, height);
		text.font = font;
		text.fontSize = size;
		text.richText = true;
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Truncate;
		text.alignment = TextAlignmentOptions.TopLeft;
		return text;
	}

	public override void Initialize(Aircraft aircraft)
	{
		ship = aircraft;
		damage = aircraft.GetComponent<ShipPartBridge>();
		engines = aircraft.GetComponentsInChildren<PlayerShipPropulsion>(true);
		turbines = aircraft.GetComponentsInChildren<TurbineEngine>(true); // BOTE's landing craft is a hovercraft
		hasRadar = aircraft.radar != null;
		// From the template, as this ship may have used some already.
		repairCapacity = aircraft.definition.unitPrefab.GetComponent<ShipPartBridge>().damageControlAvailable;
		var parts = damage.parts.Where(p => p != null && p.GetComponent<Turret>() == null).ToList();
		var names = NameSections(parts.Select(p => p.transform == ship.transform ? null : p.name).ToArray(),
			parts.Select(p => ship.transform.InverseTransformPoint(p.transform.position)).ToArray());
		sections = parts.Select((p, i) => (names[i], p)).ToList();
		ship.weaponManager.OnWeaponsLoaded += ListTurrets;
		ListTurrets();
	}

	private void OnDestroy()
	{
		if (ship != null && ship.weaponManager != null) ship.weaponManager.OnWeaponsLoaded -= ListTurrets;
	}

	// Side, kind and, where there are several, a number counted from the bow, like the turrets. The hull itself has no part name.
	internal static string[] NameSections(string[] parts, Vector3[] places)
	{
		var offCentre = places.Max(p => Mathf.Abs(p.x)) * 0.15f;
		var names = new string[parts.Length];
		foreach (var group in Enumerable.Range(0, parts.Length).GroupBy(i => Name(parts[i], places[i].x)))
		{
			var foreToAft = group.OrderByDescending(i => places[i].z).ToList();
			foreach (var i in foreToAft) names[i] = group.Key + (foreToAft.Count > 1 ? $" {foreToAft.IndexOf(i) + 1}" : "");
		}
		return names;

		string Name(string part, float x)
		{
			if (part == null) return "Midships";
			if (SectionNames.TryGetValue(part, out var own)) return own;
			part = ShipPrefix.Replace(part, "");
			var kind = SectionKinds.FirstOrDefault(k => part.IndexOf(k.Part, StringComparison.OrdinalIgnoreCase) >= 0).Name ?? "hull";
			if (kind is not ("bow" or "stern") && Mathf.Abs(x) > offCentre) return (x < 0f ? "Port " : "Stbd ") + kind;
			return char.ToUpperInvariant(kind[0]) + kind.Substring(1);
		}
	}

	private void ListTurrets()
	{
		turrets = new List<(string, Turret)>();
		foreach (var set in ship.weaponManager.hardpointSets)
		{
			var fitted = set.hardpoints.Select(WeaponPatches.Fitted).Where(t => t != null)
				.Select(t => (Turret: t, Place: ship.transform.InverseTransformPoint(t.transform.position)))
				.Select(t => (t.Turret, t.Place.z, Side: t.Place.x < -1f ? " P" : t.Place.x > 1f ? " S" : ""))
				.OrderByDescending(t => t.z).ToList();
			var name = set.name.Replace(" Cannon", "").Replace("Starboard", "Stbd").Replace("Defensive Mount", "Defence");
			var placed = new[] { "Port", "Stbd", "Left", "Right" }.Any(name.Contains);
			foreach (var (turret, _, side) in fitted)
			{
				var same = fitted.Where(t => t.Side == side).ToList();
				var suffix = (same.Count > 1 ? $" {same.FindIndex(t => t.Turret == turret) + 1}" : "") + (placed ? "" : side);
				turrets.Add((Short(name, 13 - suffix.Length) + suffix, turret));
			}
		}
	}

	public override void Refresh()
	{
		if (failed || ship == null) return;
		try
		{
			gauges.massValue.text = UnitConverter.SpeedReading(ship.speed);
			gauges.twrValue.text = $"{Mathf.RoundToInt(ship.transform.eulerAngles.y) % 360:000}°";
			if (Time.timeSinceLevelLoad < nextUpdate) return;
			nextUpdate = Time.timeSinceLevelLoad + Interval;
			Title(gauges.massValue, "SPEED");
			Title(gauges.twrValue, "HEADING");

			foreach (var text in new[] { turretText, damageText, missileText }) text.font = gauges.massValue.font; // the player's theme can change it

			var theme = ThemeManager.Active.ColorTheme;
			good = "#" + ColorUtility.ToHtmlStringRGB(theme.AllClear);
			warn = "#" + ColorUtility.ToHtmlStringRGB(theme.Warning);
			bad = "#" + ColorUtility.ToHtmlStringRGB(theme.Alert);
			turretText.text = Turrets();
			damageText.text = Damage();
			missileText.text = Missiles();
		}
		catch (Exception e)
		{
			// Once, not on every frame.
			failed = true;
			Plugin.Log.LogError($"The bridge screen stopped updating: {e}");
		}
	}

	private static void Title(TextMeshProUGUI value, string title)
	{
		foreach (var text in value.transform.parent.GetComponentsInChildren<TextMeshProUGUI>(true))
			if (text != value) text.text = title;
	}

	private string Turrets()
	{
		var lines = Header(24f);
		var holding = !SceneSingleton<CombatHUD>.i.turretAutoControl;
		lines.Append($"TURRETS<pos=60%>{(holding ? Colour(warn, "HOLD FIRE") : Colour(good, "ENGAGE AT WILL"))}\n");
		var rows = TurretRows;
		if (LaunchCells.Has(ship))
		{
			rows--;
			lines.Append($"LAUNCH CELLS<pos=60%>{(!LaunchCells.AtWill.Value ? "BY HAND" : holding ? Colour(warn, "HOLD FIRE") : Colour(good, "ENGAGE AT WILL"))}\n");
		}
		// The last line is for either one more turret or the number that did not fit.
		var shown = turrets.Count > rows ? rows - 1 : turrets.Count;
		foreach (var (name, turret) in turrets.Take(shown))
		{
			lines.Append($"{name}<pos=31%>");
			if (turret == null || turret.disabled)
			{
				lines.Append(Colour(bad, "OUT OF ACTION")).Append('\n');
				continue;
			}
			var weapons = turret.GetComponentsInChildren<Weapon>();
			var rounds = weapons.Sum(w => w.GetAmmoTotal());
			var target = turret.target;
			if (rounds <= 0) lines.Append(Colour(bad, "EMPTY"));
			else if (target != null && !target.disabled)
				lines.Append(Colour(turret.onTarget ? good : warn, Short(target.unitName, 17)))
					.Append($"<pos=71%>{UnitConverter.DistanceReading(Vector3.Distance(target.transform.position, turret.transform.position))}");
			else if (weapons.All(w => w.GetAmmoLoaded() <= 0)) lines.Append(Colour(warn, "RELOADING"));
			else lines.Append(turret.manual ? "MANUAL" : "<alpha=#80>SEARCHING<alpha=#FF>");
			if (rounds > 0) lines.Append($"<pos=87%>{rounds}");
			lines.Append('\n');
		}
		if (turrets.Count > shown) lines.Append($"+{turrets.Count - shown} more turrets");
		else Stores(lines, rows - shown);
		return lines.ToString();
	}

	// What is on board to deploy, in the rows the turrets leave free.
	private void Stores(StringBuilder lines, int rows)
	{
		if (rows < 3 || damage.deploymentManager == null) return;
		var stored = damage.deploymentManager.UnitManifest.Where(u => u.Key != null && u.Value > 0).ToList();
		if (stored.Count == 0) return;
		lines.Append("\nON BOARD\n");
		rows -= 2;
		var shown = stored.Count > rows ? rows - 1 : stored.Count;
		foreach (var unit in stored.Take(shown)) lines.Append($"{Short(unit.Key.unitName, 34)}<pos=87%>{unit.Value}\n");
		if (stored.Count > shown) lines.Append($"+{stored.Skip(shown).Sum(u => u.Value)} more");
	}

	private string Damage()
	{
		var states = sections.Select(s => (s.Name, State: State(s.Part), Health: Health(s.Part))).ToList();
		var capacity = Mathf.Clamp01(damage.damageControlAvailable / repairCapacity);
		var lines = Header(18f);
		lines.Append("DAMAGE CONTROL\n");
		lines.Append($"Flood control<pos=80%>{Colour(capacity > 0.5f ? good : capacity > 0f ? warn : bad, $"{capacity * 100f:0}%")}\n");
		lines.Append($"Hull<pos=80%>{states.Average(s => s.Health) * 100f:0}%\n");
		lines.Append(engines.Any(e => e != null && e.enabled && e.thrust > 0f) || turbines.Any(t => t != null && t.operable) ? Colour(good, "ENGINE") : Colour(bad, "ENGINE OUT"));
		if (hasRadar) lines.Append("<pos=60%>").Append(ship.radar == null ? Colour(bad, "NO RADAR") : ship.radar.activated ? Colour(good, "RADAR") : "RADAR OFF");
		lines.Append('\n');

		var hurt = states.Where(s => s.State != Condition.Sound).OrderByDescending(s => s.State).ThenBy(s => s.Health).ToList();
		if (hurt.Count == 0) lines.Append(Colour(good, "All sections sound"));
		// The last line is for either one more section or the number that did not fit.
		var shown = hurt.Count > SectionRows ? SectionRows - 1 : hurt.Count;
		foreach (var section in hurt.Take(shown))
			lines.Append($"{section.Name}<pos=69%>{Colour(section.State >= Condition.Leaking ? bad : warn, section.State == Condition.Damaged ? $"{section.Health * 100f:0}%" : section.State.ToString().ToUpperInvariant())}\n");
		if (hurt.Count > shown) lines.Append($"+{hurt.Count - shown} more damaged");
		return lines.ToString();
	}

	private enum Condition { Sound, Damaged, Pumping, Leaking, Sealed, Flooded, Lost }

	private static float Health(AircraftShipPart part) =>
		part == null || part.IsDetached() ? 0f : Mathf.Clamp01(part.hitPoints / part.originalHitPoints);

	private Condition State(AircraftShipPart part)
	{
		if (part == null || part.IsDetached()) return Condition.Lost;
		if (part.submerged) return Condition.Flooded;
		if (part.compartmentalized) return Condition.Sealed;
		var holed = part.leakToDisplacement < part.displacement && part.leakRate > 0f;
		// Only what is below the waterline takes on water.
		if (holed && part.transform.position.y - part.height < Datum.LocalSeaY) return Condition.Leaking;
		if (part.displacement < part.originalDisplacement * 0.999f && damage.damageControlAvailable > 0f) return Condition.Pumping;
		return part.hitPoints < part.originalHitPoints ? Condition.Damaged : Condition.Sound;
	}

	private string Missiles()
	{
		var here = ship.transform.position;
		var known = ship.GetMissileWarningSystem().knownMissiles.Where(m => m != null && !m.disabled)
			.Select(m => (Missile: m, Offset: m.transform.position - here)).OrderBy(m => m.Offset.sqrMagnitude).ToList();
		var lines = Header(18f);
		lines.Append(known.Count == 0 ? $"INCOMING\n{Colour(good, "NONE DETECTED")}" : Colour(bad, $"INCOMING<pos=80%>{known.Count}\n"));
		foreach (var (missile, offset) in known.Take(MissileRows))
		{
			var time = TimeToImpact(offset, missile.rb.linearVelocity - ship.rb.linearVelocity);
			lines.Append($"{Short(missile.definition.unitName, 15)}<pos=69%>{missile.GetSeekerType().Replace("INS / Opt.", "INS/OPT")}\n");
			lines.Append($"<pos=4%>{Bearing(ship.transform.forward, offset)}<pos=47%>{UnitConverter.DistanceReading(offset.magnitude)}<pos=77%>{(time < 1000f ? $"~{time:0}s" : "")}\n");
		}
		return lines.ToString();
	}

	// Straight-line estimate from how fast it is closing; infinite when it is not.
	internal static float TimeToImpact(Vector3 offset, Vector3 relativeVelocity)
	{
		var closing = -Vector3.Dot(offset.normalized, relativeVelocity);
		return closing > 1f ? offset.magnitude / closing : float.PositiveInfinity;
	}

	// Off the bow, like the radar next to it, which has the bow at the top.
	internal static string Bearing(Vector3 bow, Vector3 offset)
	{
		var angle = Mathf.RoundToInt(Mathf.DeltaAngle(Mathf.Atan2(bow.x, bow.z) * Mathf.Rad2Deg, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg));
		return angle == 0 ? "AHEAD" : Math.Abs(angle) == 180 ? "ASTERN" : $"{(angle < 0 ? "PORT" : "STBD")} {Math.Abs(angle)}°";
	}

	private static StringBuilder Header(float lineHeight) => new($"<line-height={lineHeight}>");
	private static string Colour(string colour, string text) => $"<color={colour}>{text}</color>";
	// Player names can hold anything, so they are never read as formatting.
	private static string Short(string text, int length) => $"<noparse>{(text.Length <= length ? text : text.Substring(0, length - 1) + ".")}</noparse>";
}
