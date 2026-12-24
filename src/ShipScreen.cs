using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BoscaliOceanTrainingExercise;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// The Destrier's bridge screen: what the turrets are tracking, the state of the hull and the missiles on their way in,
// in place of the readouts that only mean something on an aircraft.
[HarmonyPatch(typeof(TacScreen), nameof(TacScreen.Initialize))]
internal static class ShipScreenPatch
{
	private static void Postfix(TacScreen __instance, Aircraft aircraft)
	{
		if (PlayerShips.IsOurs(aircraft) && aircraft.definition.jsonKey.StartsWith("1509_Battleship1", StringComparison.Ordinal)) ShipScreen.Build(__instance);
	}
}

internal sealed class ShipScreen : HUDApp
{
	private const float Interval = 0.25f, LineHeight = 24f;
	private const int SectionRows = 3, MissileRows = 4;

	private static readonly Dictionary<string, string> SectionNames = new()
	{
		["Armour_L"] = "Port belt", ["Armour_R"] = "Stbd belt",
		["Armour_RL"] = "Port belt aft 1", ["Armour_RR"] = "Stbd belt aft 1",
		["Armour_RRL"] = "Port belt aft 2", ["Armour_RRR"] = "Stbd belt aft 2",
		["Armour_FL"] = "Port belt fwd 1", ["Armour_FR"] = "Stbd belt fwd 1",
		["Armour_FFL"] = "Port belt fwd 2", ["Armour_FFR"] = "Stbd belt fwd 2",
		["Armour_FFFL"] = "Port belt fwd 3", ["Armour_FFFR"] = "Stbd belt fwd 3",
		["Turret_A_Base"] = "Main turret 1 base", ["Turret_X_Base"] = "Main turret 2 base", ["Turret_C_Base"] = "Main turret 3 base",
		["Bow_F"] = "Bow", ["Bow_R"] = "Forward hull", ["Missile_Deck"] = "Missile deck", ["Exhaust"] = "Funnel",
		["SuperStructure_F"] = "Fwd superstructure", ["SuperStructure_R"] = "Aft superstructure",
		["Mast_F"] = "Fwd mast", ["Mast_R"] = "Aft mast", ["Platform_L"] = "Port platform", ["Platform_R"] = "Stbd platform"
	};

	private Aircraft ship;
	private ShipPartBridge damage;
	private PlayerShipPropulsion[] engines;
	private float repairCapacity, nextUpdate;
	private bool failed;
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
		var hidden = new[] { "RightPanel/WeaponPanel", "SystemStatus", "BasicFlightInstrument" }.Select(canvas.Find).ToArray();
		if (gauges == null || apps == null || hidden.Any(h => h == null))
		{
			Plugin.Log.LogWarning("BOTE's bridge screen has changed, the Destrier keeps the standard one");
			return;
		}
		foreach (var panel in hidden) panel.gameObject.SetActive(false);

		var display = new GameObject("ShipScreen", typeof(RectTransform)).AddComponent<ShipScreen>();
		display.gameObject.layer = canvas.gameObject.layer;
		display.transform.SetParent(canvas, false);
		var area = (RectTransform)display.transform;
		area.anchorMin = Vector2.zero;
		area.anchorMax = Vector2.one;
		area.offsetMin = area.offsetMax = Vector2.zero;
		display.gauges = gauges;
		// The canvas is 1024 x 512, the target camera covers the top left of it.
		display.turretText = Text(area, gauges.massValue.font, 600f, 8f, 418f, 344f);
		display.damageText = Text(area, gauges.massValue.font, 10f, 372f, 494f, 134f);
		display.missileText = Text(area, gauges.massValue.font, 524f, 372f, 494f, 134f);
		// Last, so it writes over the mass and thrust readouts after the gauges have.
		apps.apps = apps.apps.Where(a => a.gameObject.activeInHierarchy).Append(display).ToArray();
	}

	private static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, float left, float top, float width, float height)
	{
		var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
		text.gameObject.layer = parent.gameObject.layer;
		text.transform.SetParent(parent, false);
		var area = text.rectTransform;
		area.anchorMin = area.anchorMax = area.pivot = new Vector2(0f, 1f);
		area.anchoredPosition = new Vector2(left, -top);
		area.sizeDelta = new Vector2(width, height);
		text.font = font;
		text.fontSize = 18f;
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
		// From the template, as this ship may have used some already.
		repairCapacity = aircraft.definition.unitPrefab.GetComponent<ShipPartBridge>().damageControlAvailable;
		sections = damage.parts.Where(p => p != null && p.GetComponent<Turret>() == null).Select(p => (SectionName(p), p)).ToList();
		ship.weaponManager.OnWeaponsLoaded += ListTurrets;
		ListTurrets();
	}

	private void OnDestroy()
	{
		if (ship != null && ship.weaponManager != null) ship.weaponManager.OnWeaponsLoaded -= ListTurrets;
	}

	private string SectionName(AircraftShipPart part) =>
		part.transform == ship.transform ? "Midships" : SectionNames.TryGetValue(part.name, out var name) ? name : part.name.Replace('_', ' ');

	private void ListTurrets()
	{
		turrets = new List<(string, Turret)>();
		foreach (var set in ship.weaponManager.hardpointSets)
		{
			var fitted = set.hardpoints.Select(WeaponPatches.Fitted).Where(t => t != null)
				.Select(t => (Turret: t, Place: ship.transform.InverseTransformPoint(t.transform.position)))
				.Select(t => (t.Turret, t.Place.z, Side: t.Place.x < -1f ? " P" : t.Place.x > 1f ? " S" : ""))
				.OrderByDescending(t => t.z).ToList();
			var name = set.name.Replace(" Cannon", "");
			foreach (var (turret, _, side) in fitted)
			{
				var same = fitted.Where(t => t.Side == side).ToList();
				turrets.Add((name + (same.Count > 1 ? $" {same.FindIndex(t => t.Turret == turret) + 1}" : "") + side, turret));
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
		var lines = Header();
		var holding = !SceneSingleton<CombatHUD>.i.turretAutoControl;
		lines.Append($"TURRETS<pos=60%>{(holding ? Colour(warn, "HOLD FIRE") : Colour(good, "ENGAGE AT WILL"))}\n");
		foreach (var (name, turret) in turrets)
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
		return lines.ToString();
	}

	private string Damage()
	{
		var states = sections.Select(s => (s.Name, State: State(s.Part), Health: Health(s.Part))).ToList();
		var capacity = Mathf.Clamp01(damage.damageControlAvailable / repairCapacity);
		var lines = Header();
		lines.Append($"DAMAGE CONTROL<pos=52%>REPAIR CAPACITY {Colour(capacity > 0.5f ? good : capacity > 0f ? warn : bad, $"{capacity * 100f:0}%")}\n");
		lines.Append(engines.Any(e => e != null && e.enabled && e.thrust > 0f) ? Colour(good, "ENGINE") : Colour(bad, "ENGINE OUT"));
		lines.Append("<pos=26%>").Append(ship.radar == null ? Colour(bad, "NO RADAR") : ship.radar.activated ? Colour(good, "RADAR") : "RADAR OFF");
		lines.Append($"<pos=52%>HULL {states.Average(s => s.Health) * 100f:0}%\n");

		var hurt = states.Where(s => s.State != Condition.Sound).OrderByDescending(s => s.State).ThenBy(s => s.Health).ToList();
		if (hurt.Count == 0) lines.Append(Colour(good, "All sections sound"));
		// The last line is for either one more section or the number that did not fit.
		var shown = hurt.Count > SectionRows ? SectionRows - 1 : hurt.Count;
		foreach (var section in hurt.Take(shown))
			lines.Append($"{section.Name}<pos=52%>{Colour(section.State >= Condition.Leaking ? bad : warn, section.State.ToString().ToUpperInvariant())}<pos=87%>{section.Health * 100f:0}%\n");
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
		var lines = Header();
		lines.Append($"INCOMING MISSILES<pos=53%>{(known.Count == 0 ? Colour(good, "NONE DETECTED") : Colour(bad, known.Count.ToString()))}\n");
		var shown = known.Count > MissileRows ? MissileRows - 1 : known.Count;
		foreach (var (missile, offset) in known.Take(shown))
		{
			var time = TimeToImpact(offset, missile.rb.linearVelocity - ship.rb.linearVelocity);
			lines.Append($"{Short(missile.definition.unitName, 15)}<pos=33%>{missile.GetSeekerType()}<pos=53%>{Bearing(ship.transform.forward, offset)}<pos=73%>{UnitConverter.DistanceReading(offset.magnitude)}<pos=88%>{(time < 1000f ? $"~{time:0}s" : "")}\n");
		}
		if (known.Count > shown) lines.Append($"+{known.Count - shown} more");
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

	private static StringBuilder Header() => new($"<line-height={LineHeight}>");
	private static string Colour(string colour, string text) => $"<color={colour}>{text}</color>";
	// Player names can hold anything, so they are never read as formatting.
	private static string Short(string text, int length) => $"<noparse>{(text.Length <= length ? text : text.Substring(0, length - 1) + ".")}</noparse>";
}
