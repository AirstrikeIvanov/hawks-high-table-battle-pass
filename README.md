# Hawks's Battlepass : The High Table

A second, four-page battle pass for SPT 5.0.0. Collect Continental coins in raids and exchange them for progress. Coins can spawn alongside valuables and on bosses and guards. The default chances are 75% per boss and 15% per guard.

## Rewards

Claiming a weapon card unlocks the corresponding weapon and compatible High Table parts at Peacekeeper loyalty level 1. Shared parts unlock with the first compatible weapon you claim. The compound bow unlocks all five arrow types, and the HK Mark 23 unlocks .45 Super. Arrows and .45 Super remain tradable on the flea market regardless of pass progress. Weapons are excluded from flea sales by default, and other mods can override that setting. Tarcoin rewards go to the player balance.

| Page | Weapons |
| --- | --- |
| 1 | Kimber Custom TLE/RL II in black and stainless, STI 2011 TTI Combat Master, CMMG Banshee in black and FDE |
| 2 | HK Mark 23, Kimber LAPD, Standard Manufacturing DP-12 in black and FDE |
| 3 | TTI Pit Viper, compound bow, TTI Sand Viper |
| 4 | Italian stiletto, Thompson/Center Contender, QBZ-95 |

## Compound bow

Hold fire to draw and release to shoot. Use the shoulder swap control to cancel a draw. The configuration menu includes arrow velocity, damage and gravity. The default full-draw speed is 110 m/s before attachment bonuses.

## Project layout

The client project contains the BepInEx plugin and its embedded resources. The server project contains the item definitions, trader rules and pass data. Both target .NET 10. Set the MSBuild property `SPTRoot` to the SPT 5.0.0 game directory when building the server. Use the matching release for external Unity bundles and UI assets. These are separate from the two compiled assemblies.
