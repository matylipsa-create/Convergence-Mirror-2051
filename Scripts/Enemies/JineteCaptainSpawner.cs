using System;
using Godot;
using ConquerOfDarkness.AI;
using Sinerys.Combat;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class JineteCaptainSpawner : Node
{
    private static readonly string[] BreederScenePaths =
    {
        "res://Scenes/Enemies/BreederBrunette.tscn",
        "res://Scenes/Enemies/BreederBlonde.tscn",
        "res://Scenes/Enemies/BreederRedhead.tscn"
    };

    [Export]
    public NodePath DirectorPath { get; set; } = new("../Director");

    [Export]
    public NodePath SpawnParentPath { get; set; } = new("..");

    [Export]
    public PackedScene? NightmareScene { get; set; }

    [Export]
    public PackedScene? ReaperScene { get; set; }

    [Export]
    public PackedScene? BreederBrunetteScene { get; set; }

    [Export]
    public PackedScene? BreederBlondeScene { get; set; }

    [Export]
    public PackedScene? BreederRedheadScene { get; set; }

    [Export]
    public PackedScene? ReversoScene { get; set; }

    private JineteDirectorAI _director = null!;
    private Node3D _spawnParent = null!;
    private Node3D? _activeCaptain;
    private int _nextBreederVariant;

    public override void _Ready()
    {
        _director = GetNodeOrNull<JineteDirectorAI>(DirectorPath)
            ?? throw new InvalidOperationException(
                $"{nameof(JineteCaptainSpawner)} requires a JineteDirectorAI at '{DirectorPath}'.");
        _spawnParent = GetNodeOrNull<Node3D>(SpawnParentPath)
            ?? throw new InvalidOperationException(
                $"{nameof(JineteCaptainSpawner)} requires a Node3D spawn parent at '{SpawnParentPath}'.");

        ValidateScene(NightmareScene, nameof(NightmareScene));
        ValidateScene(ReaperScene, nameof(ReaperScene));
        ValidateScene(BreederBrunetteScene, nameof(BreederBrunetteScene));
        ValidateScene(BreederBlondeScene, nameof(BreederBlondeScene));
        ValidateScene(BreederRedheadScene, nameof(BreederRedheadScene));
        ValidateScene(ReversoScene, nameof(ReversoScene));

        _director.JineteSpawnRequested += OnJineteSpawnRequested;
        _director.StartDirector(_spawnParent.GlobalPosition);
    }

    public override void _ExitTree()
    {
        if (_director is not null && GodotObject.IsInstanceValid(_director))
            _director.JineteSpawnRequested -= OnJineteSpawnRequested;
        DisconnectActiveCaptain();
    }

    public static string GetScenePath(JineteType jineteType, int breederVariant = 0)
    {
        return jineteType switch
        {
            JineteType.Nightmare => "res://Scenes/Enemies/Nightmare.tscn",
            JineteType.Breeders => BreederScenePaths[
                (int)Mathf.PosMod(breederVariant, BreederScenePaths.Length)],
            JineteType.Reaper => "res://Scenes/Enemies/TheReaper.tscn",
            JineteType.Reverso => "res://Scenes/Entities/Reverso.tscn",
            _ => throw new ArgumentOutOfRangeException(nameof(jineteType))
        };
    }

    private void OnJineteSpawnRequested(JineteType jineteType, Vector3 position)
    {
        DisconnectActiveCaptain();
        PackedScene packedScene = ResolveScene(jineteType);
        Node instance = packedScene.Instantiate();
        if (instance is not Node3D captain)
        {
            instance.Free();
            throw new InvalidOperationException(
                $"The scene for {jineteType} must have a Node3D root.");
        }

        _spawnParent.AddChild(captain);
        captain.GlobalPosition = position;
        _activeCaptain = captain;

        if (captain is JineteCaptainController jineteCaptain)
            jineteCaptain.Defeated += OnCaptainDefeated;
        else if (captain is ReversoAI reverso)
            reverso.Defeated += OnReversoDefeated;
        else
            throw new InvalidOperationException(
                $"The scene for {jineteType} does not expose a supported defeat signal.");

        if (jineteType == JineteType.Breeders)
            _nextBreederVariant = (_nextBreederVariant + 1) % BreederScenePaths.Length;
    }

    private PackedScene ResolveScene(JineteType jineteType)
    {
        return jineteType switch
        {
            JineteType.Nightmare => NightmareScene!,
            JineteType.Breeders => _nextBreederVariant switch
            {
                0 => BreederBrunetteScene!,
                1 => BreederBlondeScene!,
                _ => BreederRedheadScene!
            },
            JineteType.Reaper => ReaperScene!,
            JineteType.Reverso => ReversoScene!,
            _ => throw new ArgumentOutOfRangeException(nameof(jineteType))
        };
    }

    private void OnCaptainDefeated() => NotifyCurrentCaptainDefeated();
    private void OnReversoDefeated() => NotifyCurrentCaptainDefeated();

    private void NotifyCurrentCaptainDefeated()
    {
        DisconnectActiveCaptain();
        _director.NotifyJineteDefeated();
    }

    private void DisconnectActiveCaptain()
    {
        if (_activeCaptain is JineteCaptainController jineteCaptain &&
            GodotObject.IsInstanceValid(jineteCaptain))
        {
            jineteCaptain.Defeated -= OnCaptainDefeated;
            jineteCaptain.QueueFree();
        }
        else if (_activeCaptain is ReversoAI reverso &&
                 GodotObject.IsInstanceValid(reverso))
        {
            reverso.Defeated -= OnReversoDefeated;
            reverso.QueueFree();
        }

        _activeCaptain = null;
    }

    private static void ValidateScene(PackedScene? scene, string propertyName)
    {
        if (scene is null)
            throw new InvalidOperationException($"{propertyName} must be assigned.");
    }
}
