<p align="center">
  <img src="icon.png" alt="UndeFATEable" width="128" height="128">
</p>

# UndeFATEable

**FATE farming that always takes the FATE worth the most.**

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for Final Fantasy XIV that farms FATEs for you, in every expansion, and spends the bicolor gemstones while it's at it.

[![Website](https://img.shields.io/badge/Website-githixypluginffxiv.vercel.app-D6B068?logo=googlechrome&logoColor=white)](https://githixypluginffxiv.vercel.app/plugins/undefateable)
[![Patreon](https://img.shields.io/badge/Patreon-Support%20me-FF424D?logo=patreon&logoColor=white)](https://www.patreon.com/GitHixy)
[![Discord](https://img.shields.io/badge/Discord-Join-5865F2?logo=discord&logoColor=white)](https://discord.gg/9kjUjWDBkJ)

[![License](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)
![Dalamud API](https://img.shields.io/badge/Dalamud%20API-15-6FB8E0)

> [!IMPORTANT]
> **UndeFATEable plays the game for you.** That's against the game's terms of service, which is why it lives only in a custom repository and will never be on the official one. Use it at your own risk.

## Install

1. In `/xlsettings`, **Experimental**, add this custom plugin repository and save:

   ```
   https://raw.githubusercontent.com/GitHixy/GitHixy-CustomRepo-FFXIV/main/repo.json
   ```

2. Install **UndeFATEable** from `/xlplugins`, and the plugins it needs from the table below.
3. Type `/uf`, pick a goal and your zones, and press Start.

## What it needs

| Plugin | Why | |
| --- | --- | --- |
| **BossMod (VBM)** | Fights, dodges, gathers and hands in. | Needed |
| **Mapping the Realm** 2.0 or later | Flies, walks and teleports. | Needed |
| **Knightshopper** | Spends the gemstones, buys dark matter and Gysahl Greens. | For shopping |
| **AutoRetainer** | Sees to your retainers between FATEs. | For retainers |
| **RotationSolver Reborn** | Attacks in VBM's place. | If you choose it |
| **Lifestream** | Changes instance when a zone has run dry. | Optional |
| **TextAdvance** | Hands items over in collect FATEs. | Optional |
| **FateLimit** | Shows the edge of the FATE you're in. | Optional |

The Plugins page says which ones are missing and where to get them.

## How it chooses

Every FATE in the zone gets an estimate: the trip, the fight, what other players will have done by the time you arrive, and the gemstones it pays. It goes for the most per minute. The times come from your own fights and trips, so the choice gets better as you use it.

Kinds of FATE you don't like can be turned off, and right-clicking one in Run skips it for good.

## Goals

- **Gemstones**: the zones you pick, in turn.
- **Shared FATE ranks**: each zone up to its highest rank, then it stops.
- **Items and relics**: goes where the missing ones drop, until you have them all. Or any item FATEs give.
- **Job levels**: the jobs you pick, one after the other, in zones that suit their level.

## Spending the gemstones

Put what you want in order on the Gemstones page and turn on **Spend them during the run**. When you have enough, it goes to the vendor, buys and comes back. A dear item is saved for before anything under it.

A green check marks the minions, orchestrion rolls, Triple Triad cards and other unlocks your character has already learned. Those are never bought, even when they're on the list.

Knightshopper asks you to allow other plugins once: the page tells you what to turn on in its settings. UndeFATEable never changes them for you.

## Between one FATE and the next

Repairs with your own dark matter or at a mender, materia extraction, food, the chocobo and its stance, retainers. Each has its own switch on the Upkeep page.

## In a party

One player leads and chooses the FATEs, the others set **Follow**. Everyone lands on their own side of the FATE, and **Vary spots and pauses** keeps two characters from moving alike.

## Commands

| Command | |
| --- | --- |
| `/undefateable`, `/uf` | Open the window |
| `/uf start`, `/uf stop` | Start or stop farming |
| `/uf skip` | Leave this FATE for another |
| `/uf film` | Cinematic view (also F10 during a run) |

## Privacy

It sends nothing anywhere. Settings stay on your PC.

## Building

```
git clone https://github.com/GitHixy/UndeFATEable
dotnet build UndeFATEable.csproj -c Release
dotnet test tests/UndeFATEable.Tests
```

## License

GPL-3.0.
