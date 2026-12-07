using System;
using System.Collections.Generic;
using NavalWargame.World.Scenarios;

namespace NavalWargame.World.Editor;

/// <summary>Invertible command applied to an <see cref="IslandLayoutDefinition"/>.</summary>
public interface ILayoutCommand
{
    string Description { get; }
    void Execute(IslandLayoutDefinition layout);
    void Undo(IslandLayoutDefinition layout);
}

/// <summary>Places a building and optionally adds its paired auto-flattened <see cref="PadGrade"/>.</summary>
public sealed class AddBuildingCommand : ILayoutCommand
{
    private readonly PlacedBuildingSpec _building;
    private readonly PadGrade _pad;

    public string Description { get; }

    public AddBuildingCommand(PlacedBuildingSpec building, PadGrade optionalPad = null)
    {
        _building = building?.Clone() ?? throw new ArgumentNullException(nameof(building));
        _pad = optionalPad?.Clone();
        if (_pad != null && string.IsNullOrWhiteSpace(_building.PadGradeId))
            _building.PadGradeId = _pad.Id;
        Description = $"Place {IslandAssetCatalog.Resolve(_building.AssetPath).DisplayName}";
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        layout.EnsureIds();
        if (string.IsNullOrWhiteSpace(_building.Id))
            _building.Id = layout.NextBuildingId();

        if (_pad != null)
        {
            if (string.IsNullOrWhiteSpace(_pad.Id))
                _pad.Id = layout.NextPadId();
            _building.PadGradeId = _pad.Id;
            RemovePadById(layout, _pad.Id);
            layout.PadGrades.Add(_pad.Clone());
        }

        RemoveBuildingById(layout, _building.Id);
        layout.Buildings.Add(_building.Clone());
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        RemoveBuildingById(layout, _building.Id);
        if (_pad != null)
            RemovePadById(layout, _pad.Id);
    }

    internal static void RemoveBuildingById(IslandLayoutDefinition layout, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        for (int i = layout.Buildings.Count - 1; i >= 0; i--)
        {
            if (string.Equals(layout.Buildings[i]?.Id, id, StringComparison.OrdinalIgnoreCase))
                layout.Buildings.RemoveAt(i);
        }
    }

    internal static void RemovePadById(IslandLayoutDefinition layout, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        for (int i = layout.PadGrades.Count - 1; i >= 0; i--)
        {
            if (string.Equals(layout.PadGrades[i]?.Id, id, StringComparison.OrdinalIgnoreCase))
                layout.PadGrades.RemoveAt(i);
        }
    }
}

/// <summary>Removes a placed building and optionally removes its owned <see cref="PadGrade"/>.</summary>
public sealed class RemoveBuildingCommand : ILayoutCommand
{
    private readonly string _buildingId;
    private PlacedBuildingSpec _snapshot;
    private int _buildingIndex = -1;
    private PadGrade _padSnapshot;
    private int _padIndex = -1;

    public string Description { get; }

    public RemoveBuildingCommand(string buildingId, string description = "Remove Building")
    {
        _buildingId = buildingId ?? "";
        Description = description;
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null || string.IsNullOrWhiteSpace(_buildingId)) return;
        for (int i = 0; i < layout.Buildings.Count; i++)
        {
            var b = layout.Buildings[i];
            if (b != null && string.Equals(b.Id, _buildingId, StringComparison.OrdinalIgnoreCase))
            {
                _snapshot = b.Clone();
                _buildingIndex = i;
                layout.Buildings.RemoveAt(i);
                break;
            }
        }

        if (_snapshot != null && !string.IsNullOrWhiteSpace(_snapshot.PadGradeId) && !IsPadUsedByOtherBuilding(layout, _snapshot.PadGradeId))
        {
            for (int i = 0; i < layout.PadGrades.Count; i++)
            {
                var p = layout.PadGrades[i];
                if (p != null && string.Equals(p.Id, _snapshot.PadGradeId, StringComparison.OrdinalIgnoreCase))
                {
                    _padSnapshot = p.Clone();
                    _padIndex = i;
                    layout.PadGrades.RemoveAt(i);
                    break;
                }
            }
        }
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null || _snapshot == null) return;
        if (_padSnapshot != null)
        {
            AddBuildingCommand.RemovePadById(layout, _padSnapshot.Id);
            int pIdx = Math.Clamp(_padIndex, 0, layout.PadGrades.Count);
            layout.PadGrades.Insert(pIdx, _padSnapshot.Clone());
        }

        AddBuildingCommand.RemoveBuildingById(layout, _snapshot.Id);
        int bIdx = Math.Clamp(_buildingIndex, 0, layout.Buildings.Count);
        layout.Buildings.Insert(bIdx, _snapshot.Clone());
    }

    private static bool IsPadUsedByOtherBuilding(IslandLayoutDefinition layout, string padId)
    {
        foreach (var b in layout.Buildings)
        {
            if (b != null && string.Equals(b.PadGradeId, padId, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}

/// <summary>Moves/rotates an existing building and updates its associated <see cref="PadGrade"/> if present.</summary>
public sealed class MoveOrRotateBuildingCommand : ILayoutCommand
{
    private readonly string _buildingId;
    private readonly Vec3Spec _oldPos;
    private readonly float _oldYaw;
    private readonly Vec3Spec _newPos;
    private readonly float _newYaw;
    private readonly PadGrade _oldPad;
    private readonly PadGrade _newPad;

    public string Description { get; }

    public MoveOrRotateBuildingCommand(
        string buildingId,
        Vec3Spec oldPos,
        float oldYaw,
        Vec3Spec newPos,
        float newYaw,
        PadGrade oldPad = null,
        PadGrade newPad = null)
    {
        _buildingId = buildingId ?? "";
        _oldPos = oldPos;
        _oldYaw = oldYaw;
        _newPos = newPos;
        _newYaw = newYaw;
        _oldPad = oldPad?.Clone();
        _newPad = newPad?.Clone();
        Description = "Move/Rotate Building";
    }

    public void Execute(IslandLayoutDefinition layout) => Apply(layout, _newPos, _newYaw, _newPad);

    public void Undo(IslandLayoutDefinition layout) => Apply(layout, _oldPos, _oldYaw, _oldPad);

    private void Apply(IslandLayoutDefinition layout, Vec3Spec pos, float yaw, PadGrade pad)
    {
        if (layout == null) return;
        foreach (var b in layout.Buildings)
        {
            if (b != null && string.Equals(b.Id, _buildingId, StringComparison.OrdinalIgnoreCase))
            {
                b.Position = pos;
                b.YawDeg = yaw;
                break;
            }
        }
        if (pad != null && !string.IsNullOrWhiteSpace(pad.Id))
        {
            for (int i = 0; i < layout.PadGrades.Count; i++)
            {
                if (string.Equals(layout.PadGrades[i]?.Id, pad.Id, StringComparison.OrdinalIgnoreCase))
                {
                    layout.PadGrades[i] = pad.Clone();
                    return;
                }
            }
        }
    }
}

/// <summary>Adds a standalone <see cref="PadGrade"/> region.</summary>
public sealed class AddPadGradeCommand : ILayoutCommand
{
    private readonly PadGrade _pad;
    public string Description => "Grade Terrain Pad";

    public AddPadGradeCommand(PadGrade pad)
    {
        _pad = pad?.Clone() ?? throw new ArgumentNullException(nameof(pad));
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        if (string.IsNullOrWhiteSpace(_pad.Id))
            _pad.Id = layout.NextPadId();
        AddBuildingCommand.RemovePadById(layout, _pad.Id);
        layout.PadGrades.Add(_pad.Clone());
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        AddBuildingCommand.RemovePadById(layout, _pad.Id);
    }
}

/// <summary>Removes an existing <see cref="PadGrade"/> region.</summary>
public sealed class RemovePadGradeCommand : ILayoutCommand
{
    private readonly string _padId;
    private PadGrade _snapshot;
    private int _index = -1;

    public string Description => "Remove Terrain Pad";

    public RemovePadGradeCommand(string padId)
    {
        _padId = padId ?? "";
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null || string.IsNullOrWhiteSpace(_padId)) return;
        for (int i = 0; i < layout.PadGrades.Count; i++)
        {
            var p = layout.PadGrades[i];
            if (p != null && string.Equals(p.Id, _padId, StringComparison.OrdinalIgnoreCase))
            {
                _snapshot = p.Clone();
                _index = i;
                layout.PadGrades.RemoveAt(i);
                break;
            }
        }
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null || _snapshot == null) return;
        AddBuildingCommand.RemovePadById(layout, _snapshot.Id);
        int idx = Math.Clamp(_index, 0, layout.PadGrades.Count);
        layout.PadGrades.Insert(idx, _snapshot.Clone());
    }
}

/// <summary>Adds a dragged <see cref="NetworkPolylineSpec"/> and optional generated runway <see cref="PadGrade"/>s.</summary>
public sealed class AddNetworkCommand : ILayoutCommand
{
    private readonly NetworkPolylineSpec _network;
    private readonly List<PadGrade> _pads = new();

    public string Description => $"Build {_network.Kind}";

    public AddNetworkCommand(NetworkPolylineSpec network, IReadOnlyList<PadGrade> optionalPads = null)
    {
        _network = network?.Clone() ?? throw new ArgumentNullException(nameof(network));
        if (optionalPads != null)
        {
            foreach (var p in optionalPads)
                if (p != null) _pads.Add(p.Clone());
        }
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        layout.EnsureIds();
        if (string.IsNullOrWhiteSpace(_network.Id))
            _network.Id = layout.NextNetworkId();

        RemoveNetworkById(layout, _network.Id);
        layout.Networks.Add(_network.Clone());

        foreach (var p in _pads)
        {
            if (string.IsNullOrWhiteSpace(p.Id))
                p.Id = layout.NextPadId();
            AddBuildingCommand.RemovePadById(layout, p.Id);
            layout.PadGrades.Add(p.Clone());
        }
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        RemoveNetworkById(layout, _network.Id);
        foreach (var p in _pads)
            AddBuildingCommand.RemovePadById(layout, p.Id);
    }

    internal static void RemoveNetworkById(IslandLayoutDefinition layout, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        for (int i = layout.Networks.Count - 1; i >= 0; i--)
        {
            if (string.Equals(layout.Networks[i]?.Id, id, StringComparison.OrdinalIgnoreCase))
                layout.Networks.RemoveAt(i);
        }
    }
}

/// <summary>Removes an existing <see cref="NetworkPolylineSpec"/> by ID.</summary>
public sealed class RemoveNetworkCommand : ILayoutCommand
{
    private readonly string _networkId;
    private NetworkPolylineSpec _snapshot;
    private int _index = -1;

    public string Description => "Remove Network";

    public RemoveNetworkCommand(string networkId)
    {
        _networkId = networkId ?? "";
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null || string.IsNullOrWhiteSpace(_networkId)) return;
        for (int i = 0; i < layout.Networks.Count; i++)
        {
            var n = layout.Networks[i];
            if (n != null && string.Equals(n.Id, _networkId, StringComparison.OrdinalIgnoreCase))
            {
                _snapshot = n.Clone();
                _index = i;
                layout.Networks.RemoveAt(i);
                break;
            }
        }
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null || _snapshot == null) return;
        AddNetworkCommand.RemoveNetworkById(layout, _snapshot.Id);
        int idx = Math.Clamp(_index, 0, layout.Networks.Count);
        layout.Networks.Insert(idx, _snapshot.Clone());
    }
}

/// <summary>Groups multiple <see cref="ILayoutCommand"/> operations into a single atomic undo/redo step.</summary>
public sealed class CompositeLayoutCommand : ILayoutCommand
{
    private readonly ILayoutCommand[] _commands;
    public string Description { get; }

    public CompositeLayoutCommand(string description, params ILayoutCommand[] commands)
    {
        Description = description ?? "Edit Layout";
        _commands = commands ?? Array.Empty<ILayoutCommand>();
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        for (int i = 0; i < _commands.Length; i++)
            _commands[i]?.Execute(layout);
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        for (int i = _commands.Length - 1; i >= 0; i--)
            _commands[i]?.Undo(layout);
    }
}

/// <summary>
/// Pure-C# undo/redo history stack (<c>Ctrl+Z</c> / <c>Ctrl+Y</c>) over <see cref="IslandLayoutDefinition"/> edits.
/// </summary>
/// <summary>Adds a <see cref="SurfacePadSpec"/> and optional <see cref="PadGrade"/> onto the layout.</summary>
public sealed class AddSurfacePadCommand : ILayoutCommand
{
    private readonly SurfacePadSpec _pad;
    private readonly PadGrade _grade;
    public string Description => $"Place {_pad.Kind}";

    public AddSurfacePadCommand(SurfacePadSpec pad, PadGrade grade = null)
    {
        _pad = pad?.Clone() ?? throw new ArgumentNullException(nameof(pad));
        _grade = grade?.Clone();
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        if (string.IsNullOrWhiteSpace(_pad.Id)) _pad.Id = layout.NextSurfacePadId();
        if (_grade != null)
        {
            if (string.IsNullOrWhiteSpace(_grade.Id)) _grade.Id = layout.NextPadId();
            _pad.PadGradeId = _grade.Id;
            AddBuildingCommand.RemovePadById(layout, _grade.Id);
            layout.PadGrades.Add(_grade.Clone());
        }
        RemoveSurfacePadById(layout, _pad.Id);
        layout.SurfacePads.Add(_pad.Clone());
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        RemoveSurfacePadById(layout, _pad.Id);
        if (_grade != null) AddBuildingCommand.RemovePadById(layout, _grade.Id);
    }

    internal static void RemoveSurfacePadById(IslandLayoutDefinition layout, string id)
    {
        if (layout == null || string.IsNullOrWhiteSpace(id)) return;
        for (int i = layout.SurfacePads.Count - 1; i >= 0; i--)
            if (string.Equals(layout.SurfacePads[i]?.Id, id, StringComparison.OrdinalIgnoreCase))
                layout.SurfacePads.RemoveAt(i);
    }
}

/// <summary>Removes an existing <see cref="SurfacePadSpec"/> and its paired <see cref="PadGrade"/>.</summary>
public sealed class RemoveSurfacePadCommand : ILayoutCommand
{
    private readonly string _padId;
    private SurfacePadSpec _snapshot;
    private PadGrade _gradeSnapshot;
    private int _padIdx = -1;
    private int _gradeIdx = -1;
    public string Description => $"Remove surface '{_padId}'";

    public RemoveSurfacePadCommand(string padId) => _padId = padId ?? "";

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null || string.IsNullOrWhiteSpace(_padId)) return;
        for (int i = 0; i < layout.SurfacePads.Count; i++)
        {
            if (string.Equals(layout.SurfacePads[i]?.Id, _padId, StringComparison.OrdinalIgnoreCase))
            {
                _snapshot = layout.SurfacePads[i].Clone();
                _padIdx = i;
                layout.SurfacePads.RemoveAt(i);
                break;
            }
        }
        if (_snapshot != null && !string.IsNullOrWhiteSpace(_snapshot.PadGradeId))
        {
            for (int i = 0; i < layout.PadGrades.Count; i++)
            {
                if (string.Equals(layout.PadGrades[i]?.Id, _snapshot.PadGradeId, StringComparison.OrdinalIgnoreCase))
                {
                    _gradeSnapshot = layout.PadGrades[i].Clone();
                    _gradeIdx = i;
                    layout.PadGrades.RemoveAt(i);
                    break;
                }
            }
        }
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null || _snapshot == null) return;
        if (_gradeSnapshot != null)
        {
            AddBuildingCommand.RemovePadById(layout, _gradeSnapshot.Id);
            layout.PadGrades.Insert(Math.Clamp(_gradeIdx, 0, layout.PadGrades.Count), _gradeSnapshot.Clone());
        }
        AddSurfacePadCommand.RemoveSurfacePadById(layout, _snapshot.Id);
        layout.SurfacePads.Insert(Math.Clamp(_padIdx, 0, layout.SurfacePads.Count), _snapshot.Clone());
    }
}

/// <summary>Adds a recorded terrain sculpt or texture-paint stroke.</summary>
public sealed class AddTerrainStrokeCommand : ILayoutCommand
{
    private readonly TerrainBrushStroke _stroke;
    public string Description { get; }

    public AddTerrainStrokeCommand(TerrainBrushStroke stroke)
    {
        _stroke = stroke?.Clone() ?? throw new ArgumentNullException(nameof(stroke));
        Description = $"Terrain {_stroke.Kind}";
    }

    public void Execute(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        if (string.IsNullOrWhiteSpace(_stroke.Id))
            _stroke.Id = layout.NextStrokeId();
        RemoveStrokeById(layout, _stroke.Id);
        layout.TerrainStrokes.Add(_stroke.Clone());
    }

    public void Undo(IslandLayoutDefinition layout)
    {
        if (layout == null) return;
        RemoveStrokeById(layout, _stroke.Id);
    }

    internal static void RemoveStrokeById(IslandLayoutDefinition layout, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        for (int i = layout.TerrainStrokes.Count - 1; i >= 0; i--)
        {
            if (string.Equals(layout.TerrainStrokes[i]?.Id, id, StringComparison.OrdinalIgnoreCase))
                layout.TerrainStrokes.RemoveAt(i);
        }
    }
}

public sealed class LayoutUndoStack
{
    private readonly List<ILayoutCommand> _undo = new();
    private readonly Stack<ILayoutCommand> _redo = new();

    public int MaxDepth { get; }

    public LayoutUndoStack(int maxDepth = 256)
    {
        MaxDepth = Math.Max(maxDepth, 1);
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;
    public string NextUndoDescription => _undo.Count > 0 ? _undo[^1].Description : "";
    public string NextRedoDescription => _redo.Count > 0 ? _redo.Peek().Description : "";

    public event Action Changed;

    public void Execute(ILayoutCommand command, IslandLayoutDefinition layout)
    {
        if (command == null || layout == null) return;
        command.Execute(layout);
        _undo.Add(command);
        if (_undo.Count > MaxDepth)
            _undo.RemoveAt(0);
        _redo.Clear();
        Changed?.Invoke();
    }

    public bool Undo(IslandLayoutDefinition layout)
    {
        if (!CanUndo || layout == null) return false;
        ILayoutCommand cmd = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        cmd.Undo(layout);
        _redo.Push(cmd);
        Changed?.Invoke();
        return true;
    }

    public bool Redo(IslandLayoutDefinition layout)
    {
        if (!CanRedo || layout == null) return false;
        ILayoutCommand cmd = _redo.Pop();
        cmd.Execute(layout);
        _undo.Add(cmd);
        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }
}
