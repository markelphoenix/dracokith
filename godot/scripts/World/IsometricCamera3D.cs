using Godot;

namespace Dracokith.World;

/// <summary>
/// True 2.5D isometric diorama follow camera (~38° pitch, narrow telephoto FOV) that smoothly
/// tracks the active party leader and continuously pushes <c>player_world_pos</c> into every
/// registered <c>wall_dither_cutout.gdshader</c> foreground wall material.
/// </summary>
public partial class IsometricCamera3D : Camera3D
{
    private readonly List<ShaderMaterial> _ditherMaterials = [];
    private float _shakeTrauma;
    private float _shakeTime;
    private Vector3 _smoothedTarget;
    private bool _hasTargetPosition;

    /// <summary>
    /// Target node to follow (typically <see cref="PlayerPartyController3D"/>).
    /// </summary>
    public Node3D? FollowTarget { get; set; }

    /// <summary>
    /// Isometric offset from the target (~38.5° elevation, gentle 3/4 diorama azimuth).
    /// </summary>
    public Vector3 CameraOffset { get; set; } = new(4.2f, 13.0f, 15.6f);

    /// <summary>
    /// Vertical look-at focus offset above the leader's feet.
    /// </summary>
    public float LookHeightOffset { get; set; } = 0.85f;

    /// <summary>
    /// Exponential damping speed for smooth follow tracking.
    /// </summary>
    public float FollowDamping { get; set; } = 7.5f;

    /// <summary>
    /// Number of registered foreground wall dither cutout materials currently tracked.
    /// </summary>
    public int RegisteredDitherWallCount => _ditherMaterials.Count;

    public override void _Ready()
    {
        Projection = ProjectionType.Perspective;
        Fov = 30.0f;
        Near = 0.5f;
        Far = 160.0f;
        Current = true;
    }

    public override void _ExitTree()
    {
        _ditherMaterials.Clear();
        FollowTarget = null;
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Clamp(delta, 0.0, 0.1);
        Vector3 targetPos = GetCurrentTargetPosition();

        if (!_hasTargetPosition)
        {
            _smoothedTarget = targetPos;
            _hasTargetPosition = true;
        }
        else
        {
            float weight = 1.0f - Mathf.Exp(-FollowDamping * dt);
            _smoothedTarget = _smoothedTarget.Lerp(targetPos, weight);
        }

        Vector3 shakeOffset = Vector3.Zero;
        if (_shakeTrauma > 0.001f)
        {
            _shakeTime += dt * 36.0f;
            float amp = _shakeTrauma * _shakeTrauma * 0.35f;
            shakeOffset = new Vector3(
                Mathf.Sin(_shakeTime * 1.7f) * amp,
                Mathf.Cos(_shakeTime * 2.3f) * amp * 0.6f,
                Mathf.Sin(_shakeTime * 1.3f) * amp);
            _shakeTrauma = Math.Max(0.0f, _shakeTrauma - (dt * 2.8f));
        }

        Vector3 desiredPos = _smoothedTarget + CameraOffset + shakeOffset;
        Vector3 lookPoint = _smoothedTarget + new Vector3(0.0f, LookHeightOffset, 0.0f);

        GlobalPosition = desiredPos;
        if (GlobalPosition.DistanceSquaredTo(lookPoint) > 0.0001f)
        {
            LookAt(lookPoint, Vector3.Up);
        }

        UpdateDitherWallShaders(targetPos);
    }

    /// <summary>
    /// Registers a <see cref="ShaderMaterial"/> using <c>wall_dither_cutout.gdshader</c> so its
    /// <c>player_world_pos</c> uniform stays synchronized every frame.
    /// </summary>
    public void RegisterDitherWallMaterial(ShaderMaterial material)
    {
        if (material is null || _ditherMaterials.Contains(material))
        {
            return;
        }

        _ditherMaterials.Add(material);
        material.SetShaderParameter("player_world_pos", GetCurrentTargetPosition());
    }

    /// <summary>
    /// Removes all tracked foreground wall materials.
    /// </summary>
    public void ClearDitherWallMaterials()
    {
        _ditherMaterials.Clear();
    }

    /// <summary>
    /// Immediately snaps the camera and wall shader target to the active player position (used on spawn/warp).
    /// </summary>
    public void SnapToTarget()
    {
        Vector3 targetPos = GetCurrentTargetPosition();
        _smoothedTarget = targetPos;
        _hasTargetPosition = true;

        Vector3 lookPoint = targetPos + new Vector3(0.0f, LookHeightOffset, 0.0f);
        GlobalPosition = targetPos + CameraOffset;
        if (GlobalPosition.DistanceSquaredTo(lookPoint) > 0.0001f)
        {
            LookAt(lookPoint, Vector3.Up);
        }

        UpdateDitherWallShaders(targetPos);
    }

    /// <summary>
    /// Adds a subtle isometric impact shake (e.g., on Field-Strike hits or boulder shatters).
    /// </summary>
    public void AddImpactShake(float trauma = 0.45f)
    {
        _shakeTrauma = Math.Clamp(_shakeTrauma + trauma, 0.0f, 1.0f);
    }

    /// <summary>
    /// Returns camera-aligned unit Forward and Right vectors projected onto the XZ ground plane
    /// so WASD / Arrow / Left-Stick input feels naturally aligned with the isometric camera view.
    /// </summary>
    public (Vector3 Forward, Vector3 Right) GetPlanarMovementBasis()
    {
        Vector3 flatForward = new(-CameraOffset.X, 0.0f, -CameraOffset.Z);
        if (flatForward.LengthSquared() < 0.0001f)
        {
            flatForward = new Vector3(0.0f, 0.0f, -1.0f);
        }
        else
        {
            flatForward = flatForward.Normalized();
        }

        Vector3 flatRight = flatForward.Cross(Vector3.Up).Normalized();
        return (flatForward, flatRight);
    }

    private Vector3 GetCurrentTargetPosition()
    {
        if (FollowTarget is not null && GodotObject.IsInstanceValid(FollowTarget))
        {
            return FollowTarget.GlobalPosition;
        }

        return Vector3.Zero;
    }

    private void UpdateDitherWallShaders(Vector3 playerWorldPos)
    {
        for (int i = _ditherMaterials.Count - 1; i >= 0; i--)
        {
            ShaderMaterial mat = _ditherMaterials[i];
            if (!GodotObject.IsInstanceValid(mat))
            {
                _ditherMaterials.RemoveAt(i);
                continue;
            }

            mat.SetShaderParameter("player_world_pos", playerWorldPos);
        }
    }
}
