using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// The Resolute battlecruiser brings its own scripts for damage, hatches, propellers and more. Most work on a player's ship too.
internal static class Resolute
{
	internal const string Key = "rsl_resolute";

	// These steer the AI's weapons, or need the AI's kind of ship or launcher.
	private static readonly string[] AiOnly =
	{
		"NaturalFireControlGroups", "ResoluteCombatDiagnostics", "ResoluteStructureDiagnostics", "ResoluteEsmReceiver",
		"ResoluteLiferafts", "ResoluteMagazineCookoff", "VlsStructuralAttachments"
	};

	internal static void Strip(GameObject ship)
	{
		foreach (var script in ship.GetComponentsInChildren<MonoBehaviour>(true))
			if (script != null && script.GetType() is { Namespace: "Resolute" } type && AiOnly.Contains(type.Name)) Object.DestroyImmediate(script);
	}

	// Its hull floats level only around the centre of mass its own script works out, not the one Unity guesses from the colliders.
	internal static void Balance(Aircraft ship) => (ship.GetComponent("ResoluteMassDistribution") as MonoBehaviour)?.Invoke("MarkDirty", 0f);
}
