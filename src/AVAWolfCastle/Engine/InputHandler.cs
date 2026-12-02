namespace AVAWolfCastle.Engine;

/// <summary>
/// The gamepad, read through SDL2 (the keyboard and mouse are handled event by event in the view): the left stick
/// moves, the direction pressed last aims (or the right stick, where the pad reports one), and the buttons act.
/// </summary>
public sealed class InputHandler : IDisposable
{
    private readonly ControllerManager _controller = new();

    public void Update() => _controller.Update();

    public bool IsControllerConnected => _controller.IsConnected;

    public float MoveX => _controller.DPadLeft ? -1 : _controller.DPadRight ? 1 : Dead(_controller.LeftStickX);
    public float MoveY => _controller.DPadUp ? -1 : _controller.DPadDown ? 1 : Dead(_controller.LeftStickY);
    public bool PadUp => MoveY < -0.5f;
    public bool PadDown => MoveY > 0.5f;
    public bool PadLeft => MoveX < -0.5f;
    public bool PadRight => MoveX > 0.5f;
    /// <summary>Right trigger or A: fire.</summary>
    public bool PadFire => _controller.RightTrigger > 0.5f || _controller.ButtonA;
    /// <summary>Left trigger or B: throw a grenade.</summary>
    public bool PadGrenade => _controller.LeftTrigger > 0.5f || _controller.ButtonB;
    /// <summary>X: search.</summary>
    public bool PadSearch => _controller.ButtonX;
    /// <summary>Y: put the uniform on or off.</summary>
    public bool PadUniform => _controller.ButtonY;
    /// <summary>Either bumper: run.</summary>
    public bool PadRun => _controller.LeftBumper || _controller.RightBumper;
    public bool PadStart => _controller.ButtonStart;
    public bool PadBack => _controller.ButtonBack;

    private static float Dead(float v) => Math.Abs(v) < 0.2f ? 0 : v;

    public void Dispose() => _controller.Dispose();
}
