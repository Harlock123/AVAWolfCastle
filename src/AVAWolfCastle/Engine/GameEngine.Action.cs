using AVAWolfCastle.Models;

namespace AVAWolfCastle.Engine;

public sealed partial class GameEngine
{
    public const double BulletSpeed = 18;
    public const double GuardBulletSpeed = 10;
    /// <summary>A sentry with a gun levelled at him from this close gives up.</summary>
    public const double YieldRange = 5;
    public const double YieldAngle = 0.2;
    public const double YieldSeconds = 0.45;
    /// <summary>A guard with his hands up lowers them once the gun has been off him this long, or the player this far.</summary>
    public const double RecoverSeconds = 5;
    public const double RecoverRange = 7.5;
    /// <summary>Running footsteps carry this far.</summary>
    public const double HearRange = 5;
    /// <summary>In uniform, a sentry looks twice only from this close.</summary>
    public const double DisguiseRange = 2.2;

    // ----- seeing and hearing --------------------------------------------------------------------

    /// <summary>Whether a guard can see the player: in range, inside his field of view (unless fighting), nothing between.</summary>
    public bool CanSee(Guard g)
    {
        // Just back on his feet after a fall, the player has a moment to slip away unseen.
        if (!InGame || !g.Alive || g.State == GuardState.Yield || Grace > 0) return false;
        var d = Pos - g.Pos;
        double range = g.State == GuardState.Alert ? g.Spec.Sight + 4 : g.Spec.Sight;
        if (d.Length > range) return false;
        if (g.State != GuardState.Alert && Math.Abs(Angles.Diff(d.Angle, g.Facing)) > Guard.ViewHalfAngle) return false;
        return Room.ClearLine(g.Pos, Pos);
    }

    /// <summary>Whether the player's gun is levelled at a guard: pointing at him, close, nothing between.</summary>
    public bool Covers(Guard g)
    {
        var d = g.Pos - Pos;
        return Bullets > 0 && Searching is null && d.Length <= YieldRange && Math.Abs(Angles.Diff(d.Angle, Facing)) <= YieldAngle && Room.ClearLine(Pos, g.Pos);
    }

    /// <summary>A shot or a blast puts the whole room on alert; running footsteps make the guards nearby look round.</summary>
    private void Noise(Vec at, bool gunshot)
    {
        if (gunshot)
        {
            RaiseAlarm(at);
            return;
        }
        foreach (var g in Room.Guards.Where(g => g.State == GuardState.Patrol && Vec.Distance(g.Pos, at) <= HearRange))
        {
            g.State = GuardState.Look;
            g.StateTime = 0;
            g.Target = at;
            g.Path.Clear();
            Play(Sfx.Huh);
        }
    }

    /// <summary>
    /// The room's guards all turn on the intruder. Each room raising the alarm counts; every third alarm in a castle sends
    /// an Iron Guard hunting the player from room to room.
    /// </summary>
    private void RaiseAlarm(Vec at)
    {
        bool fresh = false;
        foreach (var g in Room.Guards.Where(g => g.Alive && g.State != GuardState.Yield))
        {
            if (g.State != GuardState.Alert)
            {
                fresh = true;
                g.State = GuardState.Alert;
                g.StateTime = 0;
                g.FireTimer = g.Spec.Reaction + _rng.NextDouble() * 0.4;
                g.Path.Clear();
            }
            g.Target = at;
            g.Lost = 0;
        }
        if (!fresh) return;
        Alarms++;
        Play(Sfx.Alarm);
        Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = at + new Vec(0, -0.8), Life = 1, Text = "ALARM!", Color = 0xFFFF4A4A });
        if (Alarms % AlarmsPerHunter == 0) SpawnHunter();
    }

    private void SpawnHunter()
    {
        var rooms = Castle.All().Where(r => r != Room).OrderBy(r => Math.Abs(Castle.Route(r, Room).Count - 2)).ThenBy(_ => _rng.Next()).ToList();
        if (rooms.Count == 0) return;
        var room = rooms[0];
        var c = room.PathTo(Cell.At(Room.Entry(room.Doors.First())), c => true).FirstOrDefault();
        var pos = room.Walkable(c) ? c.Center : Room.Entry(room.Doors.First());
        room.Guards.Add(new Guard
        {
            Kind = GuardKind.Elite, Pos = pos, Home = pos, Health = GuardSpec.All[GuardKind.Elite].Health,
            Route = [pos], State = GuardState.Alert, Hunter = true,
        });
        Say("THE ALARM IS UP: AN IRON GUARD IS HUNTING YOU");
    }

    /// <summary>Hunters in other rooms close in, a room at a time, and come through the door already fighting.</summary>
    private void Hunt(double dt)
    {
        var moves = new List<(Room From, Guard G, Room To, Side By)>();
        foreach (var r in Castle.All())
        {
            if (r == Room) continue;
            foreach (var g in r.Guards.Where(g => g.Hunter && g.Alive))
            {
                g.StateTime += dt;
                if (g.StateTime < 6) continue;
                var route = Castle.Route(r, Room);
                if (route.Count == 0) continue;
                var next = Castle.Neighbour(r, route[0])!;
                moves.Add((r, g, next, Room.Opposite(route[0])));
            }
        }
        foreach (var (from, g, to, by) in moves)
        {
            from.Guards.Remove(g);
            to.Guards.Add(g);
            g.StateTime = 0;
            g.Path.Clear();
            g.Pos = Room.Entry(by);
            g.Facing = (new Vec(Field.Columns / 2.0, Field.Rows / 2.0) - g.Pos).Angle;
            if (to == Room)
            {
                g.State = GuardState.Alert;
                g.Target = Pos;
                g.FireTimer = 0.8;
                Say("AN IRON GUARD COMES THROUGH THE DOOR");
                Play(Sfx.Door);
            }
        }
        // Iron Guards who were fighting here when the player left follow a little behind.
        foreach (var r in Castle.All().Where(r => r != Room))
            foreach (var g in r.Guards.Where(g => g.Hunter && g.Alive && g.StateTime < 6 && r.Away < 0.1))
                g.StateTime = 3.5;
    }

    // ----- the guards ------------------------------------------------------------------------------

    private void RunGuards(double dt)
    {
        foreach (var g in Room.Guards)
        {
            g.Hit = Math.Max(0, g.Hit - dt);
            if (!g.Alive) continue;
            g.StateTime += dt;
            if (g.State == GuardState.Yield)
            {
                Hold(g, dt);
                continue;
            }
            // A sentry with a gun on him gives up: at once if unaware, and if he is a craven one even mid-fight.
            if (g.Kind == GuardKind.Sentry && Covers(g) && (g.State != GuardState.Alert || g.Craven))
            {
                g.Covered += dt;
                if (g.Covered >= YieldSeconds)
                {
                    g.State = GuardState.Yield;
                    g.StateTime = 0;
                    g.Uncovered = 0;
                    g.Path.Clear();
                    if (!g.HasYielded)
                    {
                        GuardsYielded++;
                        AddScore(YieldPoints);
                    }
                    g.HasYielded = true;
                    Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = g.Pos + new Vec(0, -0.7), Life = 1.2, Text = "I YIELD!", Color = 0xFF6CF07A });
                    Play(Sfx.Yield);
                    continue;
                }
            }
            else g.Covered = 0;

            bool sees = CanSee(g);
            double dist = Vec.Distance(g.Pos, Pos);
            // A sentry takes a player in uniform for one of the garrison, unless he comes right up close.
            bool fooled = Disguised && g.Kind == GuardKind.Sentry && g.State != GuardState.Alert && dist > DisguiseRange;
            switch (g.State)
            {
                case GuardState.Patrol:
                case GuardState.Look:
                    if (sees && !fooled)
                    {
                        g.Spotting += dt;
                        g.Facing = Angles.Toward(g.Facing, (Pos - g.Pos).Angle, 5 * dt);
                        if (g.Spotting >= g.Spec.Reaction * (Disguised ? 2.5 : 1)) RaiseAlarm(Pos);
                        break;
                    }
                    // Half-glimpsed and gone: he goes to look.
                    if (g.State == GuardState.Patrol && g.Spotting > 0.2)
                    {
                        g.State = GuardState.Look;
                        g.StateTime = 0;
                        g.Target = Pos;
                        g.Path.Clear();
                        Play(Sfx.Huh);
                    }
                    g.Spotting = Math.Max(0, g.Spotting - dt * 0.5);
                    if (g.State == GuardState.Look) Investigate(g, dt);
                    else Patrol(g, dt);
                    break;
                case GuardState.Alert:
                    Fight(g, dt, sees, dist);
                    break;
            }
        }
    }

    /// <summary>Hands up. He waits while the gun is on him; once it has been off him a while, he acts again.</summary>
    private void Hold(Guard g, double dt)
    {
        if (Covers(g) || Vec.Distance(g.Pos, Pos) < 1.6) g.Uncovered = 0;
        else g.Uncovered += dt;
        if (g.Uncovered < RecoverSeconds && Vec.Distance(g.Pos, Pos) < RecoverRange) return;
        if (g.Disarmed)
        {
            // Unarmed, he runs off to raise the alarm.
            g.State = GuardState.Fled;
            Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = g.Pos, Life = 1.2, Text = "HE RUNS FOR HELP", Color = 0xFFFF8A4A });
            Effects.Add(new Effect { Kind = EffectKind.Dust, Pos = g.Pos, Life = 0.5 });
            RaiseAlarm(Pos);
            return;
        }
        g.State = GuardState.Patrol;
        g.Covered = 0;
        RaiseAlarm(Pos);
    }

    private void Patrol(Guard g, double dt)
    {
        if (g.Route.Count <= 1)
        {
            // Standing watch: back to his post, then looking slowly from side to side.
            if (Vec.Distance(g.Pos, g.Home) > 0.3) { Walk(g, Cell.At(g.Home), g.Spec.Walk, dt); return; }
            g.Facing = g.HomeFacing + Math.Sin(g.StateTime * 0.5) * 1.0;
            return;
        }
        var goal = g.Route[g.RouteIndex % g.Route.Count];
        if (Vec.Distance(g.Pos, goal) < 0.3)
        {
            g.RouteIndex = (g.RouteIndex + 1) % g.Route.Count;
            g.Path.Clear();
            return;
        }
        Walk(g, Cell.At(goal), g.Spec.Walk, dt);
    }

    /// <summary>Gone to look at a noise: walks over, looks about, and goes back to his round.</summary>
    private void Investigate(Guard g, double dt)
    {
        if (g.Target is { } t && Vec.Distance(g.Pos, t) > 1.2 && g.StateTime < 6)
        {
            Walk(g, Cell.At(t), g.Spec.Walk * 1.2, dt);
            return;
        }
        g.Facing += dt * 1.5;
        if (g.StateTime > 8) Calm(g);
    }

    private void Fight(Guard g, double dt, bool sees, double dist)
    {
        g.FireTimer -= dt;
        if (sees)
        {
            g.Target = Pos;
            g.Lost = 0;
            g.Facing = Angles.Toward(g.Facing, (Pos - g.Pos).Angle, 6 * dt);
            if (g.FireTimer <= 0 && Math.Abs(Angles.Diff((Pos - g.Pos).Angle, g.Facing)) < 0.25)
            {
                g.FireTimer = g.Spec.FireEvery * (0.8 + _rng.NextDouble() * 0.4);
                double a = g.Facing + (_rng.NextDouble() * 2 - 1) * g.Spec.Spread;
                var dir = Vec.FromAngle(a);
                Shots.Add(new Bullet { Pos = g.Pos + dir * 0.45, Velocity = dir * GuardBulletSpeed, Shooter = g });
                Effects.Add(new Effect { Kind = EffectKind.Flash, Pos = g.Pos + dir * 0.55, Angle = a, Life = 0.08 });
                Play(Sfx.GuardShot);
            }
            // Close in to a few tiles, then hold and shoot.
            if (dist > 4.5) Walk(g, Cell.At(Pos), g.Spec.Run * 0.6, dt);
            return;
        }
        g.Lost += dt;
        g.FireTimer = Math.Max(g.FireTimer, g.Spec.Reaction);
        if (g.Target is { } t && Vec.Distance(g.Pos, t) > 0.6) Walk(g, Cell.At(t), g.Spec.Run, dt);
        else g.Facing += dt * 2;
        if (g.Lost > 10 && !g.Hunter) Calm(g);
    }

    /// <summary>Walks a guard toward a tile along a path round the furniture, re-planning now and then.</summary>
    private void Walk(Guard g, Cell goal, double speed, double dt)
    {
        var here = Cell.At(g.Pos);
        if (g.Path.Count == 0 || g.Path[^1] != goal || g.StateTime % 0.75 < dt)
        {
            if (!Room.Walkable(goal)) goal = goal.Neighbours().FirstOrDefault(Room.Walkable, here);
            g.Path = Room.PathTo(here, c => c == goal);
        }
        if (g.Path.Count == 0) return;
        var next = g.Path[0].Center;
        var d = next - g.Pos;
        if (d.Length < 0.12)
        {
            g.Path.RemoveAt(0);
            return;
        }
        var step = d.Normalized * Math.Min(d.Length, speed * dt);
        g.Pos = Slide(Room, g.Pos, step, 0.3);
        g.Step += speed * dt;
        if (g.State != GuardState.Alert || !CanSee(g)) g.Facing = Angles.Toward(g.Facing, d.Angle, 6 * dt);
    }

    // ----- bullets and grenades ------------------------------------------------------------------

    private void MoveBullets(double dt)
    {
        foreach (var b in Shots.ToList())
        {
            b.Age += dt;
            var step = b.Velocity * dt;
            int n = Math.Max(1, (int)(step.Length / 0.1));
            bool gone = b.Age > 2;
            for (int i = 0; i < n && !gone; i++)
            {
                b.Pos += step * (1.0 / n);
                var c = Cell.At(b.Pos);
                if (!Field.Inside(c)) { gone = true; break; }
                if (Room.BlocksSight(Room.Tiles[c.X, c.Y]))
                {
                    Effects.Add(new Effect { Kind = EffectKind.Puff, Pos = b.Pos - step * (0.5 / n), Life = 0.35 });
                    Play(Sfx.Ricochet);
                    gone = true;
                    break;
                }
                if (Room.ChestAt(c) is { } chest)
                {
                    gone = true;
                    Effects.Add(new Effect { Kind = EffectKind.Spark, Pos = b.Pos, Life = 0.3 });
                    if (b.FromPlayer && !chest.Opened) BreakChest(chest);
                    break;
                }
                if (b.FromPlayer)
                {
                    var hit = Room.Guards.FirstOrDefault(g => g.Alive && Vec.Distance(g.Pos, b.Pos) < 0.42);
                    if (hit is not null) { Wound(hit, 1); gone = true; }
                }
                else if (Vec.Distance(Pos, b.Pos) < 0.38)
                {
                    HurtPlayer(1);
                    gone = true;
                }
            }
            if (gone) Shots.Remove(b);
        }
    }

    /// <summary>A bullet bursts a chest's lock: it is quick to search now, but a chest of grenades goes up.</summary>
    private void BreakChest(Chest chest)
    {
        if (chest.Contents == ItemKind.Grenades)
        {
            chest.Opened = true;
            chest.Contents = ItemKind.Empty;
            Say("THE CHEST WAS FULL OF GRENADES!");
            Explode(chest.Center);
            return;
        }
        chest.Broken = true;
        Play(Sfx.Unlock);
    }

    private void Wound(Guard g, int damage)
    {
        bool wasYielding = g.State == GuardState.Yield;
        g.Health -= damage;
        g.Hit = 0.2;
        if (g.Health > 0)
        {
            Play(Sfx.Hit);
            if (g.State != GuardState.Alert) RaiseAlarm(Pos);
            return;
        }
        g.State = GuardState.Dead;
        g.Path.Clear();
        GuardsDown++;
        if (!wasYielding)
        {
            AddScore(g.Spec.Points);
            Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = g.Pos, Life = 0.9, Text = g.Spec.Points.ToString(), Color = 0xFFFFD84A });
        }
        Play(Sfx.GuardDown);
    }

    private void MoveGrenades(double dt)
    {
        foreach (var gr in Thrown.ToList())
        {
            gr.Age += dt;
            if (gr.Age < Grenade.Fuse) continue;
            Thrown.Remove(gr);
            Explode(gr.Pos);
        }
    }

    /// <summary>A blast: guards and the player close by are struck, cracked walls and crates are blown apart.</summary>
    private void Explode(Vec at)
    {
        Effects.Add(new Effect { Kind = EffectKind.Blast, Pos = at, Life = 0.6, Size = Grenade.Radius });
        Play(Sfx.Boom);
        foreach (var g in Room.Guards.Where(g => g.Alive && Vec.Distance(g.Pos, at) <= Grenade.Radius && Room.ClearLine(at, g.Pos)).ToList())
            Wound(g, 3);
        if (Vec.Distance(Pos, at) <= Grenade.Radius && Room.ClearLine(at, Pos)) HurtPlayer(2);
        int r = (int)Math.Ceiling(Grenade.Radius);
        var centre = Cell.At(at);
        for (int y = centre.Y - r; y <= centre.Y + r; y++)
            for (int x = centre.X - r; x <= centre.X + r; x++)
            {
                var c = new Cell(x, y);
                if (!Field.Inside(c) || Vec.Distance(c.Center, at) > Grenade.Radius + 0.3) continue;
                if (Room.Tiles[x, y] is Tile.Cracked or Tile.Crate)
                {
                    Room.Tiles[x, y] = Tile.Rubble;
                    Effects.Add(new Effect { Kind = EffectKind.Dust, Pos = c.Center, Life = 0.7 });
                }
            }
        foreach (var chest in Room.Chests.Where(c => !c.Opened && !c.Broken && Vec.Distance(c.Center, at) <= Grenade.Radius).ToList())
            BreakChest(chest);
        Noise(at, gunshot: true);
    }
}
