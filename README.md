# BoteCustom
A custom fork of MinecrackTyler's Boscali Ocean Training Exercise (BOTE) mod for the game Nuclear Option, adding combined support for additional ships, launching modded aircraft, and modded weapons systems.

Install it once. The ships, aircraft and missiles of the mods below appear in BOTE as you add those mods.

## What each mod adds
| Mod | Adds to BOTE |
| --- | --- |
| [Expansion 2082](https://github.com/kingwixly/Expansion2082) | Kairos, Atrox, Nekton, Mohawk and the Aethel supercarrier |
| [Aryx Naval Expansion](https://github.com/Aryx3D/Aryx-Naval-Expansion) | Atlas, Prometheus, Ironside, Andromeda, Devotion, Styx, the gunboat and the unmanned boat |
| [Phoenix's Ship Pack](https://github.com/phoenix15099/NO_1509_ShipPack) | Destrier, nuclear Destrier and Rayleigh |
| Resolute, in its version for game 0.35 | The Resolute battlecruiser, with its default loadout |
| Aircraft mods | Their aircraft, on the BOTE versions of the ships they fit |
| Weapon mods | Their missiles, in the launchers they fit |

Automatic turrets on BOTE ships also fire only at their own targets.

The FQ-102 Hydra takes off from its launcher truck on BOTE ships too, facing the stern. On the Atlas, whose pad is ahead of the bridge, it faces the bow.

The bridge screens show what each turret is tracking, the state of the hull, incoming missiles and, where there is room, what is on board to deploy. The radar sweep shows what the ship's radar really covers. The Annex keeps its own screen.

Ships can fire their launch cells by themselves too, at will like the turrets. This is off until you switch on "Launch Cells at Will" in the radial menu, or with a key under BOTE in the controls. The weapon you have selected stays yours to fire, and nuclear weapons are never fired this way.

## Installing
You need Nuclear Option 0.35.4, [BepInEx 5](https://github.com/BepInEx/BepInEx/releases), [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) 2.2.2 and BOTE 1.5.5 for game version 0.35.

1. Close the game.
2. Put `BoteCustom.dll` next to BOTE in `BepInEx/plugins/com.nikkorap.blueprinter/addons/bote`.
3. Delete these files if you have them, since this mod replaces them: `Bote2082Compat_1.0.0.dll`, `PhoenixBote.dll`, `BoteModdedAircraft.dll` and `BoteTurretFix.dll`.

In multiplayer, every player needs the same mods.

## Building
See [BUILDING.md](BUILDING.md).

## Credits
- [MinecrackTyler](https://github.com/MinecrackTyler) for BOTE and the Expansion 2082 compatibility pack, whose ships are included here.
- The authors of the supported mods. Their files are not included.
