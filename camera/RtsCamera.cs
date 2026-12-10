using Godot;
using NavalWargame.Ships;

namespace NavalWargame.CameraRig;

/// <summary>
/// Strategy camera: orbit a focus point on the sea surface. Pitch flattens as you zoom in so close
/// views look across the water and far views look down, from deck level to strategic altitude.
/// Controls: WASD / arrows pan, mouse wheel zoom, Q/E or middle-drag rotate, Shift+middle-drag pitch, Shift = faster pan.
/// </summary>
public partial class RtsCamera : Node3D
{
    [Export] public float MinDistance = 40f;
    [Export] public float MaxDistance = 60000f;
    [Export] public float PanSpeed = 0.9f;   // screen-relative, scales with distance
    [Export] public float ZoomStep = 1.15f;

    public Vector3 Focus = Vector3.Zero;
    /// <summary>When set to a submerged submarine, zooming in close smoothly dips Focus.Y to the sub's depth.</summary>
    public Submarine UnderwaterFocusSub;
    public float Yaw;
    public float Distance = 600f;
    public float PitchOverride = float.NaN;
    public readonly Camera3D Camera = new();

    private float _targetDistance = 600f;
    private bool _dragging;
    private bool _manualPitch;

    public override void _Ready()
    {
        Camera.Fov = 45f;
        Camera.Near = 0.5f;
        Camera.Far = 200000f;
        Camera.CullMask = 0xFFFFFu & ~(1u << (WakeSystem.WakeLayer - 1)) & ~(1u << (WakeSystem.FineWakeLayer - 1));
        AddChild(Camera);
        _targetDistance = Distance;
        Apply();
    }

    /// <summary>Keeps the focus height set by SetView (close-up captures of things above the water).</summary>
    public bool HoldFocusY;

    public void SetView(Vector3 focus, float yawDeg, float distance, float pitchDeg = float.NaN)
    {
        Focus = focus;
        Yaw = Mathf.DegToRad(yawDeg);
        Distance = distance;
        _targetDistance = distance;
        PitchOverride = pitchDeg;
        _manualPitch = !float.IsNaN(pitchDeg);
        Apply();
    }

    public float PitchFor(float d)
    {
        float t = Mathf.Clamp(Mathf.InverseLerp(Mathf.Log(MinDistance), Mathf.Log(20000f), Mathf.Log(d)), 0f, 1f);
        return Mathf.Lerp(-12f, -72f, Mathf.Pow(t, 0.8f));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp)
            {
                _targetDistance = Mathf.Max(MinDistance, _targetDistance / ZoomStep);
                if (!_manualPitch) PitchOverride = float.NaN;
            }
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown)
            {
                _targetDistance = Mathf.Min(MaxDistance, _targetDistance * ZoomStep);
                if (!_manualPitch) PitchOverride = float.NaN;
            }
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                if (mb.Pressed && mb.DoubleClick)
                {
                    _manualPitch = false;
                    PitchOverride = float.NaN;
                }
                _dragging = mb.Pressed;
            }
        }
        else if (@event is InputEventMouseMotion mm && _dragging)
        {
            Yaw -= mm.Relative.X * 0.005f;
            if (mm.ShiftPressed || Input.IsKeyPressed(Key.Shift))
            {
                if (float.IsNaN(PitchOverride)) PitchOverride = PitchFor(Distance);
                float maxPitch = Focus.Y < -5f ? 40f : -2f; // allow looking upward when underwater!
                PitchOverride = Mathf.Clamp(PitchOverride - mm.Relative.Y * 0.25f, -88f, maxPitch);
                _manualPitch = true;
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var move = Vector2.Zero;
        bool keys = !NavalWargame.Dev.Tuning.TuningScreen.HasKeys;   // the Tuning screen (F1) has the keyboard
        if (keys && (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))) move.Y -= 1;
        if (keys && (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))) move.Y += 1;
        if (keys && (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left))) move.X -= 1;
        if (keys && (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right))) move.X += 1;
        if (keys && Input.IsKeyPressed(Key.Q)) Yaw += dt * 1.2f;
        if (keys && Input.IsKeyPressed(Key.E)) Yaw -= dt * 1.2f;
        float fast = Input.IsKeyPressed(Key.Shift) ? 3f : 1f;
        if (move != Vector2.Zero)
        {
            Vector2 v = move.Normalized().Rotated(-Yaw) * Distance * PanSpeed * fast * dt;
            Focus += new Vector3(v.X, 0f, v.Y);
        }
        Distance = Mathf.Lerp(Distance, _targetDistance, 1f - Mathf.Exp(-dt * 10f));
        float desiredFocusY = 0f;
        if (UnderwaterFocusSub != null && IsInstanceValid(UnderwaterFocusSub) && !UnderwaterFocusSub.Sunk && UnderwaterFocusSub.CurrentDepthMeters > 4f)
        {
            float hDist = new Vector2(Focus.X - UnderwaterFocusSub.GlobalPosition.X, Focus.Z - UnderwaterFocusSub.GlobalPosition.Z).Length();
            if (Distance < 380f && hDist < 420f)
            {
                float blend = Mathf.Clamp(1f - (Distance - 90f) / 290f, 0f, 1f);
                desiredFocusY = -UnderwaterFocusSub.CurrentDepthMeters * blend;
            }
        }
        if (!HoldFocusY) Focus.Y = Mathf.Lerp(Focus.Y, desiredFocusY, 1f - Mathf.Exp(-dt * 5f));
        Apply();
    }

    private void Apply()
    {
        float pitch = Mathf.DegToRad(float.IsNaN(PitchOverride) ? PitchFor(Distance) : PitchOverride);
        Vector3 dir = new Vector3(0, 0, 1).Rotated(Vector3.Right, pitch).Rotated(Vector3.Up, Yaw);
        Camera.GlobalPosition = Focus + dir * Distance;
        // Scale near clip with camera distance so 24-bit depth precision stays high at RTS altitudes
        Camera.Near = Mathf.Clamp(Distance * 0.004f, 0.5f, 12.0f);
        Camera.LookAt(Focus, Vector3.Up);
    }
}
