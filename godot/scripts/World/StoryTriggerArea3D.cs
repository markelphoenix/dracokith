using Dracokith.App;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Reusable one-shot 3D spatial story trigger (<see cref="Area3D"/>) that fires an authored
/// <see cref="StoryBeatDefinition"/> when the player party walks into range during
/// <see cref="GameStartMode.StoryCampaign"/> once all prerequisites are satisfied.
/// </summary>
public partial class StoryTriggerArea3D : Area3D
{
    private CollisionShape3D? _shapeNode;
    private bool _bodySignalConnected;

    public string BeatId { get; private set; } = string.Empty;

    public StoryBeatTriggerType TriggerType { get; private set; } = StoryBeatTriggerType.OnInteractLandmark;

    public string TriggerTargetId { get; private set; } = string.Empty;

    public float TriggerRadius { get; private set; } = 2.4f;

    public bool HasFired { get; private set; }

    public void Configure(
        string beatId,
        StoryBeatTriggerType triggerType,
        string triggerTargetId,
        Vector3 position,
        float triggerRadius = 2.4f)
    {
        BeatId = beatId;
        TriggerType = triggerType;
        TriggerTargetId = triggerTargetId;
        TriggerRadius = Math.Max(0.8f, triggerRadius);
        HasFired = false;

        Name = $"StoryTrigger_{beatId}";
        Position = position;
        CollisionLayer = 0u;
        CollisionMask = 1u;
        Monitorable = false;
        Monitoring = false;

        if (_shapeNode is null || !GodotObject.IsInstanceValid(_shapeNode))
        {
            _shapeNode = new CollisionShape3D
            {
                Name = "TriggerCylinder",
                Position = new Vector3(0.0f, 1.5f, 0.0f)
            };
            AddChild(_shapeNode);
        }

        _shapeNode.Shape = new CylinderShape3D
        {
            Radius = TriggerRadius,
            Height = 3.2f
        };

        RefreshFromSession();
    }

    public override void _Ready()
    {
        if (!_bodySignalConnected)
        {
            BodyEntered += OnBodyEntered;
            _bodySignalConnected = true;
        }

        RefreshFromSession();
    }

    public override void _ExitTree()
    {
        if (_bodySignalConnected)
        {
            BodyEntered -= OnBodyEntered;
            _bodySignalConnected = false;
        }
    }

    public void RefreshFromSession()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized || string.IsNullOrWhiteSpace(BeatId))
        {
            Monitoring = false;
            Visible = false;
            return;
        }

        if (session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox ||
            session.State.Progression.IsBeatCompleted(BeatId))
        {
            HasFired = true;
            Monitoring = false;
            Visible = false;
            return;
        }

        HasFired = session.IsStoryBeatInFlight(BeatId);
        bool prereqsMet = ArePrerequisitesMet(session, BeatId);
        Monitoring = !HasFired && prereqsMet;
        Visible = !HasFired && prereqsMet;
    }

    public bool TryFireIfEligible()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized || string.IsNullOrWhiteSpace(BeatId))
        {
            return false;
        }

        if (HasFired ||
            session.IsStoryBeatInFlight(BeatId) ||
            session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox ||
            session.State.Progression.IsBeatCompleted(BeatId) ||
            !ArePrerequisitesMet(session, BeatId))
        {
            return false;
        }

        IReadOnlyList<StoryBeatDefinition> pending = session.EvaluateAndTriggerStoryBeats(TriggerType, TriggerTargetId);
        for (int i = 0; i < pending.Count; i++)
        {
            if (string.Equals(pending[i].Id, BeatId, StringComparison.Ordinal))
            {
                HasFired = true;
                Monitoring = false;
                Visible = false;
                return true;
            }
        }

        return false;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body is PlayerPartyController3D player && player.InputActive)
        {
            TryFireIfEligible();
        }
    }

    private static bool ArePrerequisitesMet(GameSession session, string beatId)
    {
        if (!session.Db.StoryBeats.TryGetValue(beatId, out StoryBeatDefinition? beat))
        {
            return false;
        }

        for (int i = 0; i < beat.PrerequisiteBeatIds.Count; i++)
        {
            if (!session.State.Progression.IsBeatCompleted(beat.PrerequisiteBeatIds[i]))
            {
                return false;
            }
        }

        return true;
    }
}
