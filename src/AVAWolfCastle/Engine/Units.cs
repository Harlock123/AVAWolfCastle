using AVAWolfCastle.Models;

namespace AVAWolfCastle.Engine;

/// <summary>What a chest (or a guard's pockets) can hold.</summary>
public enum ItemKind { Empty, Bullets, Grenades, Uniform, Vest, Plans, Treasure }

/// <summary>A locked chest standing in a room. Searching picks the lock; a bullet bursts it open (and sets off grenades).</summary>
public sealed class Chest
{
    public Cell Cell { get; init; }
    public ItemKind Contents { get; set; }
    public int Amount { get; set; }
    public string Treasure { get; set; } = "";
    public bool Opened { get; set; }
    /// <summary>Burst open by a bullet: a moment's search empties it.</summary>
    public bool Broken { get; set; }
    public Vec Center => Cell.Center;
}

public enum GuardKind { Sentry, Elite }

/// <summary>What a guard is doing: walking his round, looking into something, fighting, giving up, or dead.</summary>
public enum GuardState { Patrol, Look, Alert, Yield, Fled, Dead }

public sealed record GuardSpec(string Name, int Health, double Walk, double Run, double Sight, double Reaction, double FireEvery, double Spread, int Points)
{
    public static readonly IReadOnlyDictionary<GuardKind, GuardSpec> All = new Dictionary<GuardKind, GuardSpec>
    {
        // The castle's watch: grey coats, slow to react, and they give up if a gun is levelled at them.
        [GuardKind.Sentry] = new("SENTRY", 1, 1.6, 2.6, 8, 0.6, 1.4, 0.16, 50),
        // The Iron Guard: black armour, two bullets to drop, quick, a sharp eye, and they never give up.
        [GuardKind.Elite] = new("IRON GUARD", 2, 1.9, 3.3, 10, 0.35, 0.85, 0.09, 150),
    };
}

/// <summary>A guard in a room.</summary>
public sealed class Guard
{
    /// <summary>Half the field of view, in radians: 45 degrees either side of where he faces.</summary>
    public const double ViewHalfAngle = Math.PI / 4;

    public GuardKind Kind { get; init; }
    public GuardSpec Spec => GuardSpec.All[Kind];
    public Vec Pos { get; set; }
    public double Facing { get; set; }
    public GuardState State { get; set; }
    public int Health { get; set; }
    /// <summary>The round he walks (one point: he stands there and looks about).</summary>
    public List<Vec> Route { get; init; } = [];
    public int RouteIndex { get; set; }
    public Vec Home { get; init; }
    public double HomeFacing { get; init; }
    /// <summary>Seconds in the current state.</summary>
    public double StateTime { get; set; }
    /// <summary>Where his attention is: a noise, or where the intruder was last seen.</summary>
    public Vec? Target { get; set; }
    /// <summary>Counts up while he can see the intruder, to his reaction time.</summary>
    public double Spotting { get; set; }
    public double FireTimer { get; set; }
    /// <summary>Seconds since he last saw the intruder, while fighting.</summary>
    public double Lost { get; set; }
    /// <summary>Seconds a levelled gun has been on him (a sentry gives up after a moment).</summary>
    public double Covered { get; set; }
    /// <summary>Seconds since the gun left him, while he has his hands up.</summary>
    public double Uncovered { get; set; }
    /// <summary>Whether, once fighting, this sentry would still give up at gunpoint.</summary>
    public bool Craven { get; init; }
    public bool Searched { get; set; }
    /// <summary>He has given up once already (a surrender scores only the first time).</summary>
    public bool HasYielded { get; set; }
    public bool Disarmed { get; set; }
    public List<Cell> Path { get; set; } = [];
    public double Hit { get; set; }
    public double Step { get; set; }
    /// <summary>An Iron Guard hunting the intruder from room to room.</summary>
    public bool Hunter { get; set; }
    public bool Alive => State is not (GuardState.Dead or GuardState.Fled);
    public bool Searchable => !Searched && State is GuardState.Dead or GuardState.Yield;
}

/// <summary>A bullet in flight.</summary>
public sealed class Bullet
{
    public Vec Pos { get; set; }
    public Vec Velocity { get; init; }
    public bool FromPlayer { get; init; }
    public double Age { get; set; }
    public Guard? Shooter { get; init; }
}

/// <summary>A grenade: it flies to where it was thrown and goes off when its fuse runs out.</summary>
public sealed class Grenade
{
    public const double Fuse = 1.4;
    public const double Radius = 1.7;

    public Vec From { get; init; }
    public Vec To { get; init; }
    public double Flight { get; init; }
    public double Age { get; set; }
    public Vec Pos => Vec.Lerp(From, To, Math.Clamp(Age / Flight, 0, 1));
    public double Height => Age >= Flight ? 0 : 1.2 * Math.Sin(Math.PI * Age / Flight);
}

public enum EffectKind { Flash, Puff, Blast, Popup, Dust, Spark }

/// <summary>Something brief to draw: a muzzle flash, a puff of plaster, a blast, a word floating up.</summary>
public sealed class Effect
{
    public EffectKind Kind { get; init; }
    public Vec Pos { get; init; }
    public double Life { get; init; } = 0.4;
    public double Age { get; set; }
    public double Angle { get; init; }
    public double Size { get; init; } = 1;
    public string Text { get; init; } = "";
    public uint Color { get; init; } = 0xFFFFFFFF;
    public double T => Math.Clamp(Age / Life, 0, 1);
    public bool Done => Age >= Life;
}

/// <summary>The input for one step: from the keys, mouse and pad, or from the computer player.</summary>
public struct PlayerInput
{
    public double MoveX, MoveY;
    public bool Run;
    /// <summary>Where the player aims, in tiles (the facing turns toward it).</summary>
    public Vec? AimAt;
    /// <summary>Or a facing to take directly (keys and pad), radians.</summary>
    public double? Facing;
    public bool Fire, Grenade, Search, Uniform;
}

/// <summary>The ranks, from the first castle to the last: each castle is bigger and better guarded.</summary>
public sealed record Rank(string Name, int Width, int Height, int MinSentries, int MaxSentries, double EliteChance, int Bullets, int Grenades)
{
    public static readonly IReadOnlyList<Rank> All =
    [
        new("PRIVATE", 4, 3, 1, 2, 0.00, 10, 2),
        new("CORPORAL", 4, 3, 1, 2, 0.10, 10, 2),
        new("SERGEANT", 5, 3, 1, 3, 0.15, 9, 2),
        new("LIEUTENANT", 5, 3, 1, 3, 0.20, 9, 2),
        new("CAPTAIN", 5, 4, 2, 3, 0.25, 8, 2),
        new("COLONEL", 5, 4, 2, 3, 0.30, 8, 1),
        new("GENERAL", 6, 4, 2, 4, 0.35, 8, 1),
        new("FIELD MARSHAL", 6, 4, 2, 4, 0.40, 8, 1),
    ];
}
