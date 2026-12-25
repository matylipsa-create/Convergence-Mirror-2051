using Godot;
using ConquerOfDarkness;
using Convergence.Combat;
using Convergence.Modes.Horde;
using Sinerys.Vision.Core;
using Sinerys.Vision.World;

namespace Sinerys.Vision.Combat
{
    public partial class CombatLevelController : Node3D
    {
        private ConquerOfDarkness.PlayerController _player = null!;
        private CombatManager _combatManager = null!;
        private GlobalManager _globalManager = null!;
        private PortalSpawner _portals = null!;
        private Label _hud = null!;
        private Label _waveInfo = null!;
        private CanvasLayer _pauseLayer = null!;
        private Control _pauseRoot = null!;
        private OptionsController? _pauseOptions;
        private HordeLootAndScoringSystem? _lootAndScoring;
        private float _lastDisplayedHealth = float.NaN;
        private int _lastDisplayedScore = int.MinValue;
        private int _lastDisplayedWave = int.MinValue;
        private int _lastDisplayedTotalWaves = int.MinValue;
        private int _lastDisplayedEnemies = int.MinValue;

        public override void _Ready()
        {
            _combatManager = CombatManager.Instance;
            _globalManager = GlobalManager.Instance;
            EncounterProfile profile = _combatManager.CurrentEncounterProfile;
            if (profile.UsesClosedCorridors && profile.UsesStructures)
            {
                var geometry = new Node3D { Name = "CampMapGeometry" };
                AddChild(geometry);
                EncounterArenaBuilder.BuildClosedStructures(
                    geometry,
                    profile,
                    new BoxMesh { Size = Vector3.One },
                    new StandardMaterial3D
                    {
                        AlbedoColor = new Color(0.32f, 0.35f, 0.29f),
                        Roughness = 1.0f
                    },
                    new StandardMaterial3D
                    {
                        AlbedoColor = new Color(0.34f, 0.27f, 0.18f),
                        Roughness = 1.0f
                    });
            }

            if (profile.UsesSharedLootScoring)
            {
                _lootAndScoring = new HordeLootAndScoringSystem
                {
                    Name = "HordeLootAndScoringSystem"
                };
                AddChild(_lootAndScoring);
                _lootAndScoring.InitializeSynapse();
                _combatManager.BindEncounterScoring(_lootAndScoring);
            }

            PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
                ?? throw new System.InvalidOperationException("Combat level requires the Player scene.");
            _player = playerScene.Instantiate<ConquerOfDarkness.PlayerController>();
            AddChild(_player);
            PlayerCenteredTerrainVisual.Attach(
                this,
                _player,
                GetNode<MeshInstance3D>("CombatFloor/Floor"));
            Camera3D playerCamera = _player.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D")
                ?? throw new System.InvalidOperationException("Combat player scene requires a first-person camera.");
            playerCamera.MakeCurrent();
            _player.Died += OnPlayerDied;

            _portals = new PortalSpawner();
            AddChild(_portals);

            _hud = new Label
            {
                Position = new Vector2(20, 20),
                Size = new Vector2(300, 60),
                Text = "HP: 100  |  Score: 0"
            };
            AddChild(_hud);

            _waveInfo = new Label
            {
                Position = new Vector2(20, 80),
                Size = new Vector2(300, 40),
                Text = "Wave: 0/0"
            };
            AddChild(_waveInfo);

            _combatManager.WaveStarted += OnWaveStarted;
            _combatManager.EnemyKilled += OnEnemyKilled;
            _combatManager.CombatComplete += OnCombatComplete;
            _globalManager.StateChanged += OnGlobalStateChanged;
            BuildPauseMenu();
            _pauseRoot.Visible = _globalManager.CurrentState == GameState.Paused;

            GD.Print("[CombatLevelController] Combat level initialized.");
        }

        public override void _ExitTree()
        {
            if (_portals is not null && GodotObject.IsInstanceValid(_portals))
                _portals.CloseAllPortals();
            if (_player is not null && GodotObject.IsInstanceValid(_player))
                _player.Died -= OnPlayerDied;
            if (_combatManager is not null && GodotObject.IsInstanceValid(_combatManager))
            {
                _combatManager.WaveStarted -= OnWaveStarted;
                _combatManager.EnemyKilled -= OnEnemyKilled;
                _combatManager.CombatComplete -= OnCombatComplete;
            }
            if (_globalManager is not null && GodotObject.IsInstanceValid(_globalManager))
                _globalManager.StateChanged -= OnGlobalStateChanged;
            if (_lootAndScoring is not null && GodotObject.IsInstanceValid(_lootAndScoring))
            {
                if (_combatManager is not null && GodotObject.IsInstanceValid(_combatManager))
                    _combatManager.UnbindEncounterScoring(_lootAndScoring);
                _lootAndScoring.ShutdownSynapse();
            }
        }

        public override void _Process(double delta)
        {
            float health = _player.Health;
            int score = _globalManager.PlayerScore;
            if (health != _lastDisplayedHealth || score != _lastDisplayedScore)
            {
                _lastDisplayedHealth = health;
                _lastDisplayedScore = score;
                _hud.Text = $"HP: {health:F0}  |  Score: {score}";
            }

            int wave = _combatManager.CurrentWave;
            int totalWaves = _combatManager.TotalWaves;
            int enemies = _combatManager.EnemiesRemaining;
            if (wave != _lastDisplayedWave ||
                totalWaves != _lastDisplayedTotalWaves ||
                enemies != _lastDisplayedEnemies)
            {
                _lastDisplayedWave = wave;
                _lastDisplayedTotalWaves = totalWaves;
                _lastDisplayedEnemies = enemies;
                _waveInfo.Text = $"Wave: {wave}/{totalWaves}  |  Enemies: {enemies}";
            }
        }

        private void BuildPauseMenu()
        {
            _pauseLayer = new CanvasLayer
            {
                Name = "PauseInterface",
                ProcessMode = Node.ProcessModeEnum.Always
            };
            AddChild(_pauseLayer);

            _pauseRoot = new Control();
            _pauseRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _pauseLayer.AddChild(_pauseRoot);

            var backdrop = new ColorRect
            {
                Color = new Color(0.0f, 0.0f, 0.0f, 0.72f),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _pauseRoot.AddChild(backdrop);

            var center = new CenterContainer();
            center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _pauseRoot.AddChild(center);

            var panel = new PanelContainer
            {
                CustomMinimumSize = new Vector2(420.0f, 0.0f)
            };
            center.AddChild(panel);
            var layout = new VBoxContainer();
            layout.AddThemeConstantOverride("separation", 12);
            panel.AddChild(layout);
            layout.AddChild(new Label
            {
                Text = "PAUSED",
                HorizontalAlignment = HorizontalAlignment.Center
            });

            var resumeButton = new Button { Text = "RESUME" };
            resumeButton.Pressed += ResumeCombat;
            layout.AddChild(resumeButton);

            var optionsButton = new Button { Text = "OPTIONS" };
            optionsButton.Pressed += OpenPauseOptions;
            layout.AddChild(optionsButton);

            _pauseRoot.Hide();
        }

        private void OnPlayerDied() => _combatManager.HandlePlayerDied();

        private void OnGlobalStateChanged(GameState newState, GameState oldState)
        {
            _pauseRoot.Visible = newState == GameState.Paused;
            if (newState is not (GameState.Combat or GameState.Paused))
                _portals.CloseAllPortals();
        }

        private void ResumeCombat() => _globalManager.SetState(GameState.Combat);

        private void OpenPauseOptions()
        {
            if (_pauseOptions is not null && GodotObject.IsInstanceValid(_pauseOptions))
                return;

            _pauseRoot.Hide();
            _pauseOptions = new OptionsController { Name = "PauseOptions" };
            _pauseOptions.Closed += OnPauseOptionsClosed;
            _pauseLayer.AddChild(_pauseOptions);
        }

        private void OnPauseOptionsClosed()
        {
            _pauseOptions = null;
            if (_globalManager.CurrentState == GameState.Paused)
                _pauseRoot.Show();
        }

        private void OnWaveStarted(int wave, int count)
        {
            GD.Print($"[CombatLevelController] Wave {wave} started — {count} enemies incoming!");
        }

        private void OnEnemyKilled(string type)
        {
            GD.Print($"[CombatLevelController] Enemy killed: {type}");
        }

        private void OnCombatComplete(bool success)
        {
            GD.Print($"[CombatLevelController] Combat {(success ? "SUCCESS" : "FAILED")}!");
        }
    }
}
