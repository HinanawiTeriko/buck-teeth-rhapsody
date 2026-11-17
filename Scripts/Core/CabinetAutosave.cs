using Godot;
using Nago.Interaction;
using Nago.Inventory;
using Nago.Monsters;
using Nago.Puzzles;
using Nago.Skills;
using Nago.World;

namespace Nago.Core;

/// <summary>在经过柜子时保存一个检查点，读档时用新场景恢复其中的探索进度。</summary>
internal sealed class CabinetAutosave(GameRoot game)
{
    internal string SavePath { get; set; } = "user://cabinet-autosave.cfg";
    private const int Version = 1;
    private WorldAreaBase? _trackedArea;
    private HidingSpot[] _cabinets = [];
    private readonly HashSet<HidingSpot> _savedDuringVisit = [];

    internal void Update()
    {
        var area = game.World.CurrentArea;
        if (_trackedArea != area)
        {
            _trackedArea = area;
            _cabinets = area.GetInteractables().OfType<HidingSpot>().Where(spot => spot.Autosaves).ToArray();
            _savedDuringVisit.Clear();
        }

        foreach (HidingSpot cabinet in _cabinets)
        {
            float radius = cabinet.InteractionRadius;
            if (!cabinet.IsVisibleInTree() || !cabinet.InteractionEnabled
                || cabinet.InteractionPosition.DistanceSquaredTo(game.World.Player.GlobalPosition) > radius * radius)
            {
                _savedDuringVisit.Remove(cabinet);
                continue;
            }

            if (_savedDuringVisit.Contains(cabinet) || !game.State.CanExplore || game.World.Player.IsHidden
                || game.Interactions.IsExecuting || game.PrincipalChase.IsRunning) continue;

            _savedDuringVisit.Add(cabinet);
            Save(area, cabinet);
        }
    }

    private void Save(WorldAreaBase area, HidingSpot cabinet)
    {
        using var data = new ConfigFile();
        data.SetValue("checkpoint", "version", Version);
        data.SetValue("checkpoint", "area", area.AreaId);
        data.SetValue("checkpoint", "cabinet", area.GetPathTo(cabinet).ToString());
        data.SetValue("progress", "flags", game.State.CaptureFlags());
        data.SetValue("progress", "music_room", Piano.CaptureProgress());
        data.SetValue("progress", "dorm", Dorm.CaptureProgress());
        data.SetValue("progress", "patrol_started", !MainMonster.IsAwaitingScriptedPursuit);

        var skill = game.Skills.CaptureCheckpoint();
        data.SetValue("skills", "energy", skill.Energy);
        data.SetValue("skills", "active", skill.IsActive);
        data.SetValue("skills", "active_seconds", skill.ActiveSeconds);

        foreach (var (itemId, quantity) in game.Inventory.Items)
        {
            var definition = game.Inventory.GetDefinition(itemId);
            if (definition == null || string.IsNullOrEmpty(definition.ResourcePath)) continue;
            data.SetValue("inventory", definition.ResourcePath, quantity);
        }

        foreach (InteractableBase item in Interactables())
        {
            string path = game.World.GetPathTo(item).ToString();
            if (item.OneShot && item.IsCompleted) data.SetValue("completed", path, true);
            if (item is PickupInteractable { IsPickedUp: true }) data.SetValue("picked_up", path, true);
            if (item is PrincipalDevice device) data.SetValue("devices", path, device.CaptureSettings());
        }
        foreach (SoyMilkSpawnPoint point in game.SoyMilkSpawner.SelectedPoints)
            data.SetValue("spawned_milk", game.World.GetPathTo(point).ToString(), true);

        string temporaryPath = SavePath + ".tmp";
        Error result = data.Save(temporaryPath);
        if (result != Error.Ok)
        {
            GD.PushWarning($"Could not write the cabinet autosave: {result}");
            return;
        }

        // Replace the previous checkpoint only after writing the new one successfully.
        try
        {
            System.IO.File.Move(ProjectSettings.GlobalizePath(temporaryPath),
                ProjectSettings.GlobalizePath(SavePath), overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not replace the cabinet autosave: {error.Message}");
        }
    }

    internal bool HasSave => Godot.FileAccess.FileExists(SavePath);

    internal string? LoadLatest(SceneTree tree)
    {
        var data = new ConfigFile();
        if (!HasSave)
        {
            data.Dispose();
            return "还没有自动存档。";
        }
        if (data.Load(SavePath) != Error.Ok || !TryResolve(data, out _, out _))
        {
            data.Dispose();
            return "无法读取最近的自动存档。";
        }

        var scene = GD.Load<PackedScene>(game.SceneFilePath);
        GameRoot nextGame = scene.Instantiate<GameRoot>();
        nextGame.PendingAutosave = data;
        Error result = tree.ChangeSceneToNode(nextGame);
        if (result == Error.Ok) return null;

        nextGame.Free();
        data.Dispose();
        GD.PushWarning($"Could not open the cabinet autosave scene: {result}");
        return "无法读取最近的自动存档。";
    }

    internal void Restore(ConfigFile data)
    {
        if (!TryResolve(data, out var area, out var cabinet))
        {
            game.World.EnterInitialArea();
            return;
        }

        if (data.HasSection("inventory"))
            foreach (string path in data.GetSectionKeys("inventory"))
                if (path.StartsWith("res://Resources/Items/", StringComparison.Ordinal)
                    && ResourceLoader.Exists(path, nameof(Resource))
                    && GD.Load<Resource>(path) is ItemDefinition item)
                    game.Inventory.TryAdd(item, data.GetValue("inventory", path, 0).AsInt32());

        foreach (InteractableBase item in Interactables())
        {
            string path = game.World.GetPathTo(item).ToString();
            if (item.OneShot && data.HasSectionKey("completed", path)) item.RestoreCompleted();
            if (item is PickupInteractable pickup && data.HasSectionKey("picked_up", path)) pickup.MarkPickedUp();
            if (item is PrincipalDevice device)
                device.RestoreSettings(data.GetValue("devices", path, Vector2I.Zero).AsVector2I());
        }
        game.SoyMilkSpawner.SetSelectedPoints(game.SoyMilkSpawner.Points.Where(point =>
            data.HasSectionKey("spawned_milk", game.World.GetPathTo(point).ToString())));
        Piano.RestoreProgress(data.GetValue("progress", "music_room", Vector3I.Zero).AsVector3I());

        if (data.GetValue("progress", "patrol_started", false).AsBool()) MainMonster.RestartPatrolAtFirstMarker();
        game.World.EnterAtCabinet(area, cabinet);
        Dorm.RestoreProgress(data.GetValue("progress", "dorm", Vector4I.Zero).AsVector4I());
        game.Skills.RestoreCheckpoint(new SkillController.Checkpoint(
            data.GetValue("skills", "energy", game.Skills.Energy).AsSingle(),
            data.GetValue("skills", "active", false).AsBool(),
            data.GetValue("skills", "active_seconds", 0.0).AsDouble()));

        _trackedArea = area;
        _cabinets = area.GetInteractables().OfType<HidingSpot>().Where(spot => spot.Autosaves).ToArray();
        _savedDuringVisit.Add(cabinet);
    }

    private bool TryResolve(ConfigFile data, out WorldAreaBase area, out HidingSpot cabinet)
    {
        area = null!;
        cabinet = null!;
        string areaId = data.GetValue("checkpoint", "area", "").AsString();
        string path = data.GetValue("checkpoint", "cabinet", "").AsString();
        if (data.GetValue("checkpoint", "version", 0).AsInt32() != Version || string.IsNullOrEmpty(path)
            || !game.World.Areas.TryGetValue(areaId, out var savedArea)
            || savedArea.GetNodeOrNull<HidingSpot>(path) is not { Autosaves: true } savedCabinet
            || !savedArea.IsAncestorOf(savedCabinet)) return false;
        area = savedArea;
        cabinet = savedCabinet;
        return true;
    }

    private IEnumerable<InteractableBase> Interactables() => game.World.Areas.Values.SelectMany(area => area.GetInteractables());
    private MusicRoomPuzzle Piano => game.World.Areas["room_205"].GetNode<MusicRoomPuzzle>("Piano");
    private DormSecret Dorm => game.GetNode<DormSecret>("DormSecret");
    private MonsterController MainMonster => game.World.GetNode<MonsterController>("Monsters/MainMonster");
}
