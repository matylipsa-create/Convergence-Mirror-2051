using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class FpsTestRunner : Node3D
{
    [Export]
    public PackedScene? EnemyScene { get; set; }

    [Export(PropertyHint.Range, "0,300,10")]
    public int InitialEnemyCount { get; set; } = 50;

    private readonly List<EnemyController> _enemies = new();
    private Label? _statusLabel;
    private float _elapsedSeconds;
    private int _frames;

    public override void _Ready()
    {
        if (EnemyScene is null)
            throw new InvalidOperationException("FPS test runner requires an enemy scene.");
        if (InitialEnemyCount is < 0 or > 300)
            throw new ArgumentOutOfRangeException(nameof(InitialEnemyCount));

        BuildTestWorld();
        BuildInterface();
        SetEnemyCount(InitialEnemyCount);
    }

    public override void _Process(double delta)
    {
        _elapsedSeconds += (float)delta;
        _frames++;
        if (_elapsedSeconds < 1.0f)
            return;

        int fps = Mathf.RoundToInt(_frames / _elapsedSeconds);
        string status = $"FPS: {fps}  |  Enemigos: {_enemies.Count}";
        GD.Print($"[FPS TEST] {status}");
        if (_statusLabel is not null)
            _statusLabel.Text = status;
        _elapsedSeconds = 0.0f;
        _frames = 0;
    }

    private void BuildTestWorld()
    {
        var floor = new StaticBody3D { Name = "FpsTestFloor" };
        floor.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(200.0f, 1.0f, 200.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        floor.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(200.0f, 200.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.08f, 0.1f, 0.14f),
                Roughness = 1.0f
            }
        });
        AddChild(floor);

        var player = new CharacterBody3D { Name = "FpsTestPlayer" };
        player.AddToGroup("Player");
        player.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.4f, Height = 1.8f },
            Position = new Vector3(0.0f, 0.9f, 0.0f)
        });
        AddChild(player);

        var camera = new Camera3D
        {
            Name = "FpsTestCamera",
            Position = new Vector3(0.0f, 34.0f, 34.0f),
            Current = true
        };
        AddChild(camera);
        camera.LookAt(Vector3.Zero, Vector3.Up);
    }

    private void BuildInterface()
    {
        var layer = new CanvasLayer { Name = "FpsTestInterface" };
        AddChild(layer);

        var panel = new PanelContainer
        {
            Position = new Vector2(20.0f, 20.0f),
            CustomMinimumSize = new Vector2(370.0f, 0.0f)
        };
        layer.AddChild(panel);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        panel.AddChild(layout);

        _statusLabel = new Label { Text = "FPS: esperando medición..." };
        layout.AddChild(_statusLabel);
        layout.AddChild(new Label { Text = "Selecciona la carga del benchmark:" });

        var buttons = new HBoxContainer();
        layout.AddChild(buttons);
        foreach (int count in new[] { 50, 100, 200 })
        {
            int targetCount = count;
            var button = new Button
            {
                Text = $"{count} enemigos",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.Pressed += () => SetEnemyCount(targetCount);
            buttons.AddChild(button);
        }
    }

    private void SetEnemyCount(int count)
    {
        if (count is < 0 or > 300)
            throw new ArgumentOutOfRangeException(nameof(count));

        foreach (EnemyController enemy in _enemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.QueueFree();
        }
        _enemies.Clear();

        PackedScene enemyScene = EnemyScene
            ?? throw new InvalidOperationException("FPS test runner enemy scene is unavailable.");
        for (int index = 0; index < count; index++)
        {
            float angle = Mathf.Tau * index / Math.Max(count, 1);
            float radius = 10.0f + index % 4;
            EnemyController enemy = enemyScene.Instantiate<EnemyController>();
            enemy.Position = new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius);
            AddChild(enemy);
            _enemies.Add(enemy);
        }

        if (_statusLabel is not null)
            _statusLabel.Text = $"FPS: midiendo...  |  Enemigos: {_enemies.Count}";
        GD.Print($"[FPS TEST] Carga configurada: {_enemies.Count} enemigos.");
    }
}
