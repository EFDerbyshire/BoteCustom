using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using Blueprinter.Ops;
using HarmonyLib;

namespace BoteCustom;

// Adds the ships, missiles and aircraft of whichever supported mods are installed to BOTE.
[BepInDependency("com.nikkorap.blueprinter")]
[BepInDependency("com.minec.bote")]
[BepInDependency(Expansion2082.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("AryxNavalExpansion", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(HydraLaunch.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.resolute.nuclearoption", BepInDependency.DependencyFlags.SoftDependency)]
// The separate patches this one replaces. Together they would add everything twice.
[BepInIncompatibility("com.minec.Bote2082Compat")]
[BepInIncompatibility("phoenix.shippack.bote")]
[BepInIncompatibility("bote.moddedaircraft")]
[BepInIncompatibility("bote.turretfix")]
[BepInPlugin("bote.custom", "BOTE Custom", "1.5.0")]
public class Plugin : BaseUnityPlugin
{
	internal static ManualLogSource Log;

	private void Awake()
	{
		Log = Logger;
		LaunchCells.Setup(Config);
		var harmony = new Harmony("bote.custom");
		// One at a time, so a patch that a mod or game update breaks does not take the others down with it.
		foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
		{
			try
			{
				harmony.CreateClassProcessor(type).Patch();
			}
			catch (Exception e)
			{
				Log.LogError($"Could not apply {type.Name}: {e}");
			}
		}
		if (Expansion2082.Installed) SupercarrierRules.Revive(harmony);
	}

	private void Update() => LaunchCells.Update();

	internal static bool Has(string guid) => Chainloader.PluginInfos.ContainsKey(guid);
}

[HarmonyPatch(typeof(EncyclopediaLoader), nameof(EncyclopediaLoader.Load))]
internal static class EncyclopediaLoaderPatch
{
	private static HashSet<string> stock;

	// The units the game itself has, seen before Blueprinter adds the mods'.
	private static void Prefix() => stock ??= new HashSet<string>(Encyclopedia.Lookup?.Keys ?? Enumerable.Empty<string>());

	// Every bundle is patched and registered by now; BOTE collects its addons right after this.
	private static void Postfix(Encyclopedia encyclopedia)
	{
		// Missiles first: converted ships are offered the ones the Dynamo gets.
		Try("missiles", () => ModMissiles.Register(encyclopedia, stock));
		Try("ships", () => PlayerShips.Register(encyclopedia));
		Try("Expansion 2082 check", Expansion2082.Check);
	}

	private static void Try(string what, Action action)
	{
		try
		{
			action();
		}
		catch (Exception e)
		{
			Plugin.Log.LogError($"Could not set up the {what}: {e}");
		}
	}
}
