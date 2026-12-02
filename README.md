# AVAWolfCastle

[![Build](https://github.com/Harlock123/AVAWolfCastle/actions/workflows/build.yml/badge.svg)](https://github.com/Harlock123/AVAWolfCastle/actions/workflows/build.yml)

A top-down stealth game in the style of the 1981 classic Castle Wolfenstein, built with .NET 10 and Avalonia UI.
You are an agent inside an enemy castle with a pistol, a few grenades and a mission: find the war plans, which lie
in the room furthest from the gate, and get them out. Creep past the watch, level your gun at a sentry and he puts
his hands up, search chests and the fallen, wear a stolen uniform, and blow through cracked walls. Each castle you
escape with the plans earns a promotion, from Private to Field Marshal, and a bigger, better-guarded castle.

## Features

- **Castles of rooms**: from 12 rooms for a Private to 24 for a Field Marshal. Each castle is generated with doors
  between its rooms, a few loops, and furniture in every room: pillars, partition walls, crates and long tables. A
  map of the rooms you've seen is kept in the corner.
- **Guards with eyes**: each guard sees in a 90-degree cone, drawn on the floor and stopped by walls, crates and
  pillars (tables don't block sight). A guard who half-glimpses you comes to look. Running footsteps carry; creeping
  ones don't. A shot or a blast rouses the whole room.
- **"I yield!"**: level your gun at a sentry who hasn't seen you, from close enough, and he puts his hands up. Search
  him for bullets and he is disarmed. Take the gun off him for too long, and he either fights again or, if disarmed,
  runs off to raise the alarm.
- **Two kinds of guard**:
  - **Sentries** in grey: one bullet drops them, and some will give up even in a fight.
  - The **Iron Guard** in black: quicker, sharper-eyed, two bullets to drop. They never give up and aren't fooled by
    a uniform, and when you flee a room they follow you through the door.
- **Chests**: picking a lock takes two seconds; a bullet bursts it at once, but a chest full of grenades goes up. Inside:
  bullets, grenades, treasure, the **guard's uniform**, the **armoured vest**, or the **war plans**.
- **The uniform**: put it on and the sentries take you for one of their own unless you come right up close. A shot
  gives you away.
- **Grenades**: thrown where you aim, with a fuse. They blow **cracked walls** and crates apart, which opens short cuts.
- **The alarm**: every third time a room is roused, an Iron Guard sets out to hunt you, room by room.
- **Eight ranks**, three lives, a top-ten table, attract mode, and synthesised sound with short original tunes.
- **Keyboard and mouse, or a gamepad**. **Any window size**: the screen scales to fit, letterboxed. **Ctrl+S** saves
  a screenshot.
- **One self-contained executable** per platform: Windows, macOS and Linux on Intel/AMD and ARM.

## Screenshots

| Title screen | Sneaking | A sentry yields |
|:------------:|:--------:|:---------------:|
| ![Title screen](Images/AVAWolfCastle-title.png) | ![Sneaking past the watch](Images/AVAWolfCastle-sneak.png) | ![A sentry puts his hands up](Images/AVAWolfCastle-yield.png) |
| The mission, the rules, and the eight ranks. | Out of every guard's sight cone, with an Iron Guard close by. | A levelled gun from behind: "I yield!" |

| Picking a lock | A firefight | A grenade |
|:--------------:|:-----------:|:---------:|
| ![Picking a chest's lock](Images/AVAWolfCastle-search.png) | ![A firefight](Images/AVAWolfCastle-firefight.png) | ![A grenade blows a cracked wall](Images/AVAWolfCastle-grenade.png) |
| Two seconds with a chest, the fallen searched. | The room roused, cones turned red, shots both ways. | A cracked wall blown to rubble. |

| In uniform | The war plans | Out of the gate |
|:----------:|:-------------:|:---------------:|
| ![In a stolen uniform](Images/AVAWolfCastle-uniform.png) | ![The war plans](Images/AVAWolfCastle-plans.png) | ![Escaped with the plans](Images/AVAWolfCastle-escape.png) |
| Walking among the sentries in grey. | Found, in the room furthest from the gate. | Promoted to Corporal. |

| Captured | A new high score | The roll of honour |
|:--------:|:----------------:|:------------------:|
| ![Captured](Images/AVAWolfCastle-captured.png) | ![Entering initials](Images/AVAWolfCastle-initials.png) | ![The high-score table](Images/AVAWolfCastle-high-scores.png) |
| The last life gone. | Three initials for a top-ten score. | The new entry flashes. |

The screenshots are made by the tests, which play the game in a real (headless) window; see [Tests](#tests).

## Download and run

Ready-to-run builds for Windows, macOS and Linux, on both Intel/AMD and ARM, are on the
[Releases page](https://github.com/Harlock123/AVAWolfCastle/releases/tag/latest). **Latest build** is rebuilt on
every push to `main`. Each download is one self-contained executable: no .NET install is needed.

| Platform | Archive |
|---|---|
| Windows | `AVAWolfCastle-win-x64.zip`, `AVAWolfCastle-win-x86.zip`, `AVAWolfCastle-win-arm64.zip` |
| macOS | `AVAWolfCastle-osx-arm64.tar.gz` (Apple silicon), `AVAWolfCastle-osx-x64.tar.gz` (Intel) |
| Linux | `AVAWolfCastle-linux-x64.tar.gz`, `AVAWolfCastle-linux-arm64.tar.gz`, `AVAWolfCastle-linux-arm.tar.gz` |

```bash
tar -xzf AVAWolfCastle-linux-x64.tar.gz     # or linux-arm64, linux-arm, osx-arm64, osx-x64
./AVAWolfCastle
```

On Windows, unzip and run `AVAWolfCastle.exe`. On macOS, if Gatekeeper refuses to open it, run
`xattr -d com.apple.quarantine AVAWolfCastle` once. Run with `--no-audio` for silence.

**Sound** comes through OpenAL Soft, which is built in for every platform: nothing to install. In a virtual machine
the game detects it and uses a larger audio buffer, so the sound doesn't break up.

**Gamepads** use SDL2, which is bundled for Windows, macOS and Intel/AMD Linux. ARM Linux builds need it installed;
without it the keyboard and mouse still work:

```bash
sudo apt install libsdl2-dev            # Debian / Ubuntu / Raspberry Pi OS
sudo pacman -S --needed sdl2-compat     # Arch / Omarchy
```

## Controls

| Keyboard and mouse | Action |
|--------------------|--------|
| **W A S D** or **arrows** | Move (creeping, silent) |
| **Shift** (held) | Run: faster, but guards nearby hear you |
| **Mouse** | Aim (with the keys alone, you face the way you move) |
| **Left-click**, **Space** or **Ctrl** | Fire |
| **Right-click**, **G** or **Q** | Throw a grenade where you aim (up to 7 tiles) |
| **E** or **Enter** | Search the chest or the guard beside you |
| **U** | Put the uniform on or take it off |
| **P** / **Esc** | Pause (Esc while paused quits) |
| **M** | Mute |
| **Ctrl+S** / **Cmd+S** | Save a screenshot to the Pictures folder |

**Gamepad** (Xbox/PlayStation/Switch Pro): left stick or D-pad moves (and aims); **A** or **RT** fires; **B** or
**LT** throws a grenade; **X** searches; **Y** puts the uniform on or off; **LB** / **RB** run; **Start** starts and
pauses; **Back** (while paused) quits.

**Entering initials**: type letters, or dial with **Up**/**Down** and accept with **Space**; **Left** / **Backspace** go
back; **Enter** finishes.

## The rules

You come in by the gate with three health and the rank's pistol rounds and grenades (10 and 2 for a Private, fewer
later). Nothing else comes with you from one castle to the next.

| Guard | Bullets to drop | Sight | Reacts in | Fires every | Gives up at gunpoint | Points |
|-------|:---------------:|------:|----------:|------------:|----------------------|-------:|
| Sentry | 1 | 8 tiles | 0.6 s | 1.4 s | if unaware (half of them even mid-fight), from 5 tiles | 50 |
| Iron Guard | 2 | 10 tiles | 0.35 s | 0.85 s | never | 150 |

- **Seeing**: a guard sees in a 90-degree cone, and all round him once he's fighting. A sentry fooled by your
  uniform looks twice only within about 2 tiles, and takes longer to be sure.
- **Giving up**: hold your aim on him for half a second (with bullets in the gun). He stays cowed while the gun is on
  him or you're beside him; after 5 seconds without, or once you're 7.5 tiles away, he acts again. A surrender
  scores 100, once per guard.
- **Hits**: a guard's bullet takes one health; the vest takes the first two hits. A grenade blast takes two. Out of
  health, you lose a life and come back at the door you came in by. You have a moment unseen, and the room's guards
  are back at their posts. Lose all three lives and you are captured.
- **Points**: the plans 1,000; treasure 200 to 1,000; a sentry 50, an Iron Guard 150; escaping with the plans
  2,000 × the number of the rank you escape at (1 for a Private, 8 for a Field Marshal). Escaping without the plans gives no promotion: just another castle of the same rank.
- **The last rank**: escape with the Field Marshal's plans and the war is won.

## Tests

```bash
dotnet test AVAWolfCastle.slnx
```

The engine has no UI and runs in fixed 60 Hz steps, so it plays the same at any frame rate, and a seed always plays
the same game. The tests check:
- The castles: every room reachable, one set of plans in the furthest room, one uniform, one vest, and every door,
  chest and guard post in reach. Castles grow with rank.
- Moving: walls stop you, doors lead on, and the gate promotes you only with the plans.
- Chests: picking locks (and giving up when you move), bullets bursting locks, chests of grenades going up.
- Guards: sight cones blocked by walls but not tables, spotting, the alarm, surrender and recovery, searching and
  disarming, the uniform, noise, and the bullets each kind takes.
- Hits, the vest, lost lives, and capture.
- Grenades blowing walls and crates apart, and hurting whoever is too close.
- The hunting Iron Guard.
- The demonstration, the high-score table, initials, and the sound files.

A computer player steals the plans from the first castle with four different seeds.

The screenshot tests draw the real screen in a headless window, and check that a click aims and fires. To refresh
the README's pictures:

```bash
WOLF_SHOTS=$PWD/Images dotnet test tests/AVAWolfCastle.Tests --filter ScreenshotTests
```

`WOLF_BALANCE=1 dotnet test tests/AVAWolfCastle.Tests --filter BalanceProbe --logger "console;verbosity=detailed"`
prints how far the computer player gets, castle by castle.

## Building

```bash
dotnet build AVAWolfCastle.slnx
dotnet run --project src/AVAWolfCastle
```

Needs the .NET 10 SDK. The sounds are made by `tools/make_sounds.py` (standard-library Python):
`python3 tools/make_sounds.py` rewrites `src/AVAWolfCastle/Sounds`.

## Project structure

```
AVAWolfCastle/
├── AVAWolfCastle.slnx
├── src/AVAWolfCastle/
│   ├── Engine/
│   │   ├── GameEngine.cs          # States, castles and ranks, the player: moving, firing, searching, escaping
│   │   ├── GameEngine.Action.cs   # Guards seeing, hearing, giving up and fighting; bullets, grenades, the hunt
│   │   ├── Castle.cs              # Rooms and doors, furniture, chests and guards, paths over the tiles
│   │   ├── Units.cs               # Guards, chests, bullets, grenades, effects, the input, the ranks
│   │   ├── AttractPilot.cs        # The computer player (demonstration and tests)
│   │   ├── HighScoreTable.cs, InitialsEntry.cs
│   │   ├── InputHandler.cs, ControllerManager.cs  # SDL2 gamepads
│   │   └── SoundManager.cs        # Effects and tunes through OpenAL
│   ├── Audio/                     # The OpenAL engine (from the author's AVABand)
│   ├── Models/Geometry.cs         # The room's grid, cells, vectors and angles
│   ├── Views/                     # The screen: rooms, guards and cones, the bars and map, title and tables
│   └── Sounds/                    # The synthesised effects and tunes
├── tests/AVAWolfCastle.Tests/     # Gameplay and screenshot tests, and the balance probe
├── tools/make_sounds.py
└── Images/                        # Screenshots
```

## About and licence

AVAWolfCastle © 2026 Lonnie Watson, under the [MIT License](LICENSE). It is a fan-made game in the style of an early
computer classic. Its castles, regime, guards, drawings, sounds and tunes are its own, and it has no real-world
insignia. It is not affiliated with or endorsed by the owners of the original.

Bundled components keep their own licences: the VT323 font (SIL Open Font License 1.1, by Peter Hull;
`src/AVAWolfCastle/Assets/Fonts/VT323-OFL.txt`), OpenAL Soft (LGPL-2.0-or-later; loaded as a separate library;
`src/AVAWolfCastle/Audio/native/COPYING-openal-soft.txt`), and the MIT-licensed Avalonia, Silk.NET, NVorbis, NLayer
and SDL2-CS (with SDL2 under the zlib licence).
