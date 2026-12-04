using Godot;

namespace NavalWargame.World;

/// <summary>Runs the battle clock for <see cref="Conditions"/> (autoload `ConditionsClock`), with game time.</summary>
public partial class ConditionsClock : Node
{
    public override void _Ready() => ProcessMode = ProcessModeEnum.Pausable;
    public override void _Process(double delta) => Conditions.Elapsed += delta;
}
