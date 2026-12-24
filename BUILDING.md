# Building
You need the .NET 10 SDK, the game, Blueprinter and BOTE 1.5.5 for game version 0.35.

```
dotnet build -c Release -p:GameDir="<Nuclear Option folder>" -p:BoteDll="<BOTE dll>" -p:BlueprinterDll="<Blueprinter dll>"
```

The result is `bin/Release/netstandard2.1/BoteCustom.dll`.

`assets/bote_2082compat.nobp` holds the player versions of Expansion 2082's ships. Its two scripts are looked up by name in `BoteCustom.dll`, so `AircraftGroundEffectPart` and `ShipStabilizer` must keep their names and namespace.

## BOTE for 0.35
`bote-0.35/bote-0.35.patch` applies to [BOTE](https://github.com/MinecrackTyler/BoscaliOceanTrainingExercise) at commit `4c46156`. `fix_manifest.py <in.json> <out.json>` updates the asset names in the patch manifest of BOTE's bundle. The built DLL must then be woven with a Mirage 159.8.1 weaver, the version the game uses.
