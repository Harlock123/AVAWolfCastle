# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` covers playing the game, its controls and what
the tests check; this file covers how the code is put together and the rules that keep it working.

## What this is

A top-down stealth game in C# on .NET 10 and Avalonia 12, in the style of the 1981 Castle Wolfenstein: generated
castles of rooms, guards with sight cones who give up at gunpoint, chests, a disguise, grenades, and eight ranks. One
self-contained executable per platform (Windows, macOS and Linux, x64 and ARM). Everything is drawn in code
(`Views/`), and the sounds are synthesised by `tools/make_sounds.py`. The regime and its emblem (a gold crown on red)
are invented: keep it free of real-world insignia.

## Commands

```bash
dotnet build AVAWolfCastle.slnx           # the SDK version is in global.json (10.0.400 or later)
dotnet test AVAWolfCastle.slnx            # every test runs headless: no window opens
dotnet run --project src/AVAWolfCastle    # play it; --no-audio for silence
WOLF_SHOTS=$PWD/Images dotnet test tests/AVAWolfCastle.Tests --filter ScreenshotTests   # refresh the README's pictures
WOLF_BALANCE=1 dotnet test tests/AVAWolfCastle.Tests --filter BalanceProbe --logger "console;verbosity=detailed"
python3 tools/make_sounds.py              # rebuild src/AVAWolfCastle/Sounds (standard-library Python only)
```

`Directory.Build.props` sets `TreatWarningsAsErrors`, nullable reference types and implicit usings for every project:
a warning fails the build, so keep it at zero (the xUnit analyzers count too).

## Layout

- `src/AVAWolfCastle/Engine/`: the game, with no Avalonia drawing in it.
  - `GameEngine.cs` runs the states (title, attract mode, play, escaped, captured, high scores) and the fixed-step
    loop. It also holds the player and the castle, and does the player's side:
    - input (`SetInput` takes a `PlayerInput`, and presses are kept until a step uses them);
    - moving with wall-sliding (`Slide`, `Fits`) and changing rooms (`CheckDoors`, `EnterRoom`);
    - firing and throwing; searching (`SearchTarget`, `RunSearch`) and taking items (`Take`);
    - being hit (`HurtPlayer`), and escaping or being captured.
  - `GameEngine.Action.cs` is the other side. Guards:
    - seeing (`CanSee`), and being covered by the player's gun (`Covers`);
    - noise and the alarm (`Noise`, `RaiseAlarm`, and `SpawnHunter` every third alarm);
    - each state: `Patrol`, `Investigate`, `Fight`, `Hold` (hands up), and walking by tile paths.

    Also bullets, grenades and blasts, and hunters crossing rooms (`Hunt`).
  - `Castle.cs`:
    - `Room`: tiles, doors, chests and guards; `ClearLine` for sight and shots, and `PathTo` (breadth-first over
      walkable tiles).
    - `Castle`: the grid of rooms joined by a randomized maze plus loops, the gatehouse, the plans in the furthest
      room, furniture that never cuts a room in two, chests, and guards.
  - `Units.cs`: `Guard` and `GuardSpec` (all the guard numbers), `Chest`, `Bullet`, `Grenade`, `Effect`,
    `PlayerInput`, and `Rank` (each castle's size, garrison and supplies).
  - `AttractPilot.cs` is the computer player: the demonstration, the tests' long games and the balance probe.
  - `InputHandler.cs` reads the gamepad through `ControllerManager.cs` (SDL2). The keyboard and mouse are read in
    `Views/GameCanvas.cs`, which builds a `PlayerInput` each frame.
  - `HighScoreTable.cs`, `InitialsEntry.cs` and `SoundManager.cs` do what their names say.
- `src/AVAWolfCastle/Models/Geometry.cs`: a room's grid (`Field`, 30×20 tiles), `Cell`, `Vec` and `Angles`.
- `src/AVAWolfCastle/Views/`:
  - `GameCanvas` fits the fixed 1024×768 screen to the window, runs the 60 Hz timer and turns input into a
    `PlayerInput`.
  - `GameCanvas.Draw.cs` draws the room, sight cones (rays that stop at walls), guards, chests, the player, shots
    and effects.
  - `GameCanvas.Screens.cs` draws the top bar and castle map, the footer, banners, the title, tables and initials.
- `tests/AVAWolfCastle.Tests/`: xUnit v3 with `Avalonia.Headless.XUnit`: gameplay and screenshot tests, and
  `BalanceProbe` (does nothing unless `WOLF_BALANCE=1`).

## Rules that keep it working

- **Fixed steps.** `GameEngine.Update` runs the game in fixed 1/60 s steps (`Field.Step`), so a seed always plays the
  same game. Draw random numbers from the engine's seeded `_rng` (or the castle's), never `Random.Shared`.
- **Engine first, drawing second.** Gameplay belongs in `Engine/` and `Models/`, where tests reach it without a
  window. `Views/` only reads the game, draws it, and hands the engine its input.
- **Rooms stay whole.** `Castle.Build` takes back any furniture that cuts a room in two or blocks a doorway, and
  `Castle.Place` any chest that would. A test checks every door, chest and guard post is in reach.
- **Sight and shots share a rule.** Walls, cracked walls, crates and pillars block both; tables block walking only.
  `Room.BlocksSight` and `Room.BlocksWalk` are the two lists; the drawing of cones uses the first.
- **Fairness.** Guards start at least 7 tiles from every door, and the player has a moment unseen on entering a room
  and after a fall (`Grace`).
- **Balance with the probe.** After changing a number in `GuardSpec`, `Rank` or the loot, run the balance probe. The
  gameplay test needs the computer player to steal the first castle's plans with four seeds.
- **SDL under one lock.** `ControllerManager` starts, polls and stops SDL only inside `lock (Sdl)`. The tests create
  many handlers in parallel, and unlocked SDL calls corrupt its heap.
- **Audio.** OpenAL Soft through Silk.NET. `Directory.Build.targets` swaps in the official Windows `soft_oal.dll` from
  `Audio/native/`, which needs no Visual C++ runtime. Every `Sfx` needs a `Sounds/<name>.wav` (a test checks).
  `SoundManager.IsTune` lists the ones played as music.
- **Tests never touch the player's files.** High scores live in the app-data folder (`AVAWolfCastle`); tests load the
  table from a fresh folder under the system temp path, and use a silent `SoundManager`.
- **Line endings.** Keep each file's existing line endings (`Engine/ControllerManager.cs` is CRLF).

## Making a change

- Add or update tests with every gameplay change. `dotnet test` must pass, with no warnings.
- If the change shows on screen, refresh the screenshots with the command above, and look at them.
- Update `README.md` (features, controls, the rules and its table, the test list) to match.
- New sounds go into `tools/make_sounds.py`, not as hand-edited WAV files.

## CI and releases

`.github/workflows/build.yml` builds and tests every push. It then publishes self-contained single-file builds for
win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64. Every run keeps the builds as workflow artifacts. Only pushes
to `main` replace the assets of the `latest` pre-release, and a `v*` tag makes a proper release. After a release it
asks the portfolio site (Harlock123.github.io) to rebuild, if the `SITE_REFRESH_TOKEN` secret is set.
