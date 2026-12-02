using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;

namespace AVAWolfCastle.Views;

/// <summary>
/// The screen: a fixed 1024×768 picture scaled to fit the window, with the room in the middle, the player's state and
/// a map of the castle along the top, and what is happening along the bottom. Runs the engine from a 60 Hz timer and
/// turns the keys, mouse and gamepad into the player's input.
/// </summary>
public sealed partial class GameCanvas : Control
{
    public const double ScreenWidth = 1024;
    public const double ScreenHeight = 768;
    public const double FieldX = 32;
    public const double FieldY = 64;
    public const double Tile = Field.TilePixels;
    public static readonly Rect FieldRect = new(FieldX, FieldY, Field.Columns * Tile, Field.Rows * Tile);

    private readonly DispatcherTimer? _timer;
    private DateTime _last = DateTime.Now;
    private double _clock;
    private readonly HashSet<Key> _held = [];
    private readonly Dictionary<string, bool> _padPrev = [];
    private Vec? _mouse;
    private double _mouseIdle = 99;
    private bool _fire, _grenade, _search, _uniform;

    public GameEngine Engine { get; }
    public SoundManager Sound { get; }
    public InputHandler Input { get; } = new();

    public GameCanvas(bool silent = false) : this(new GameEngine(Environment.TickCount), new SoundManager(silent), startTimer: true) { }

    /// <summary>For tests: an engine of your own, and no timer (call <see cref="Tick"/>).</summary>
    public GameCanvas(GameEngine engine, SoundManager sound, bool startTimer)
    {
        Engine = engine;
        Sound = sound;
        Engine.Sound += Sound.Play;
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        if (startTimer)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) => Tick();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer?.Start();
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        Sound.Dispose();
        Input.Dispose();
    }

    /// <summary>One frame: read the pad and the keys, hand the engine its input, run it, redraw.</summary>
    public void Tick()
    {
        var now = DateTime.Now;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _clock += dt;
        _mouseIdle += dt;
        Input.Update();
        HandlePad();
        if (Engine.State == GameState.Playing) Engine.SetInput(BuildInput());
        _fire = _grenade = _search = _uniform = false;
        Engine.Update(dt);
        InvalidateVisual();
    }

    /// <summary>Lets the screenshot tests set the clock that blinks and animates things.</summary>
    public void SetClock(double seconds) => _clock = seconds;

    private bool Held(params Key[] keys) => keys.Any(_held.Contains);

    /// <summary>The keys held and the pad's stick move; the mouse aims (while it has moved lately); presses act.</summary>
    private PlayerInput BuildInput()
    {
        double mx = (Held(Key.D, Key.Right) ? 1 : 0) - (Held(Key.A, Key.Left) ? 1 : 0) + Input.MoveX;
        double my = (Held(Key.S, Key.Down) ? 1 : 0) - (Held(Key.W, Key.Up) ? 1 : 0) + Input.MoveY;
        var input = new PlayerInput
        {
            MoveX = Math.Clamp(mx, -1, 1),
            MoveY = Math.Clamp(my, -1, 1),
            Run = Held(Key.LeftShift, Key.RightShift) || Input.PadRun,
            Fire = _fire,
            Grenade = _grenade,
            Search = _search,
            Uniform = _uniform,
        };
        if (_mouse is { } m && _mouseIdle < 4) input.AimAt = m;
        return input;
    }

    // ----- the gamepad -------------------------------------------------------------------------

    private bool Edge(string name, bool now)
    {
        _padPrev.TryGetValue(name, out bool prev);
        _padPrev[name] = now;
        return now && !prev;
    }

    private void HandlePad()
    {
        var g = Engine;
        var i = Input;
        bool up = Edge("up", i.PadUp), down = Edge("down", i.PadDown), left = Edge("left", i.PadLeft), right = Edge("right", i.PadRight);
        bool fire = Edge("fire", i.PadFire), grenade = Edge("grenade", i.PadGrenade), search = Edge("search", i.PadSearch), uniform = Edge("uniform", i.PadUniform);
        bool start = Edge("start", i.PadStart), back = Edge("back", i.PadBack);
        if (i.MoveX != 0 || i.MoveY != 0) _mouseIdle = 99;
        switch (g.State)
        {
            case GameState.Title or GameState.Attract or GameState.HighScores:
                if (fire || start) g.PressStart();
                break;
            case GameState.Paused:
                if (start) g.Resume();
                if (back) (TopLevel.GetTopLevel(this) as Window)?.Close();
                break;
            case GameState.EnterInitials when g.Initials is { } entry:
                if (up) entry.Cycle(1);
                if (down) entry.Cycle(-1);
                if (left) entry.Back();
                if (right) entry.Move(1);
                if (fire || grenade) entry.Advance();
                if (start) entry.Finish();
                break;
            case GameState.Playing:
                if (start) { g.Pause(); break; }
                _fire |= fire;
                _grenade |= grenade;
                _search |= search;
                _uniform |= uniform;
                break;
        }
    }

    // ----- the keyboard --------------------------------------------------------------------------

    protected override void OnKeyUp(KeyEventArgs e) => _held.Remove(e.Key);

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _held.Clear();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var g = Engine;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.S && ctrl)
        {
            SaveScreenshot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"AVAWolfCastle_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png"));
            return;
        }
        if (g.State == GameState.EnterInitials && g.Initials is { } entry)
        {
            InitialsKey(entry, e.Key);
            return;
        }
        if (e.Key == Key.M)
        {
            Sound.IsMuted = !Sound.IsMuted;
            return;
        }
        if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right) _mouseIdle = 99;
        _held.Add(e.Key);
        switch (g.State)
        {
            case GameState.Title:
                if (e.Key is Key.Enter or Key.Space) g.PressStart();
                else if (e.Key == Key.Escape) (TopLevel.GetTopLevel(this) as Window)?.Close();
                return;
            case GameState.Attract or GameState.HighScores:
                if (e.Key is Key.Enter or Key.Space) g.PressStart();
                else if (e.Key == Key.Escape) g.ReturnToTitle();
                return;
            case GameState.Paused:
                if (e.Key == Key.Escape) (TopLevel.GetTopLevel(this) as Window)?.Close();
                else g.Resume();
                return;
            case not GameState.Playing:
                return;
        }
        switch (e.Key)
        {
            case Key.Space or Key.LeftCtrl or Key.RightCtrl: _fire = true; break;
            case Key.G or Key.Q: _grenade = true; break;
            case Key.E or Key.Enter: _search = true; break;
            case Key.U: _uniform = true; break;
            case Key.P or Key.Escape: g.Pause(); break;
        }
    }

    private static void InitialsKey(InitialsEntry entry, Key key)
    {
        switch (key)
        {
            case Key.Up: entry.Cycle(1); break;
            case Key.Down: entry.Cycle(-1); break;
            case Key.Left or Key.Back: entry.Back(); break;
            case Key.Right: entry.Move(1); break;
            case Key.Space: entry.Advance(); break;
            case Key.Enter: entry.Finish(); break;
            case Key.OemPeriod or Key.Decimal: entry.Type('.'); break;
            case >= Key.A and <= Key.Z: entry.Type((char)('A' + (key - Key.A))); break;
            case >= Key.D0 and <= Key.D9: entry.Type((char)('0' + (key - Key.D0))); break;
            case >= Key.NumPad0 and <= Key.NumPad9: entry.Type((char)('0' + (key - Key.NumPad0))); break;
        }
    }

    // ----- the mouse -----------------------------------------------------------------------------

    private Point ToScreen(Point p)
    {
        var (s, ox, oy) = Fit();
        return s <= 0 ? default : new Point((p.X - ox) / s, (p.Y - oy) / s);
    }

    /// <summary>A screen point to a point in the room, in tiles.</summary>
    public static Vec ToField(Point p) => new((p.X - FieldX) / Tile, (p.Y - FieldY) / Tile);

    /// <summary>A point in the room to a point on the screen.</summary>
    public static Point ToScreen(Vec v) => new(FieldX + v.X * Tile, FieldY + v.Y * Tile);

    protected override void OnPointerMoved(PointerEventArgs e) => Aim(ToScreen(e.GetPosition(this)));

    /// <summary>The mouse aims: the player turns to face it.</summary>
    public void Aim(Point p)
    {
        _mouse = ToField(p);
        _mouseIdle = 0;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        var p = ToScreen(e.GetPosition(this));
        var g = Engine;
        switch (g.State)
        {
            case GameState.Title or GameState.Attract or GameState.HighScores:
                g.PressStart();
                return;
            case GameState.Paused:
                g.Resume();
                return;
            case not GameState.Playing:
                return;
        }
        Aim(p);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) _grenade = true;
        else _fire = true;
    }

    /// <summary>For the tests: a left click at a screen point, which aims there and fires.</summary>
    public void Click(Point p)
    {
        Aim(p);
        _fire = true;
        Engine.SetInput(BuildInput());
        _fire = false;
    }

    // ----- screenshots and fitting ---------------------------------------------------------------

    public void SaveScreenshot(string path)
    {
        var size = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size);
        bitmap.Render(this);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private (double Scale, double X, double Y) Fit()
    {
        double s = Math.Min(Bounds.Width / ScreenWidth, Bounds.Height / ScreenHeight);
        return (s, (Bounds.Width - ScreenWidth * s) / 2, (Bounds.Height - ScreenHeight * s) / 2);
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        var (s, ox, oy) = Fit();
        if (s <= 0) return;
        using (dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy)))
        using (dc.PushClip(new Rect(0, 0, ScreenWidth, ScreenHeight)))
            DrawScreen(dc);
    }
}
