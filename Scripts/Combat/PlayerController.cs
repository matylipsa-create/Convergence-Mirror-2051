using Godot;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Systems;
using Orchestrator = ConquerOfDarkness.Orchestrator;

namespace Sinerys.Vision.Combat
{
    public partial class PlayerController : CharacterBody3D
    {
        [Export] public float MoveSpeed { get; set; } = 6.0f;
        [Export(PropertyHint.Range, "0.1,100.0,0.1")] public float GroundAcceleration { get; set; } = 20.0f;
        [Export(PropertyHint.Range, "0.1,100.0,0.1")] public float GroundDeceleration { get; set; } = 15.0f;
        [Export] public float JumpVelocity { get; set; } = 4.5f;
        [Export] public float MouseSensitivity { get; set; } = 0.002f;
        [Export] public float AttackDamage { get; set; } = 25.0f;
        [Export] public float AttackRange { get; set; } = 50.0f;
        [Export(PropertyHint.Range, "0.0,2.0,0.05")] public float AttackCooldownSeconds { get; set; } = 0.35f;
        [Export(PropertyHint.Range, "0.0,0.5,0.01")] public float CoyoteTimeSeconds { get; set; } = 0.1f;

        private Camera3D _camera = null!;
        private InputBuffer _inputBuffer = null!;
        private Vector3 _velocity = Vector3.Zero;
        private float _gravity = 9.8f;
        private float _yaw = 0f;
        private float _pitch = 0f;
        private float _coyoteTimeRemaining;
        private float _attackCooldownRemaining;
        private float _baseMoveSpeed;
        private float _baseAttackDamage;

        public override void _Ready()
        {
            if (!float.IsFinite(GroundAcceleration) || GroundAcceleration <= 0.0f ||
                !float.IsFinite(GroundDeceleration) || GroundDeceleration <= 0.0f)
            {
                throw new System.InvalidOperationException(
                    "Player ground acceleration and deceleration must be finite and positive.");
            }

            _baseMoveSpeed = MoveSpeed;
            _baseAttackDamage = AttackDamage;
            AddToGroup("Player");
            RefreshPermanentHordeUpgrades();
            Orchestrator eventBus = Orchestrator.Instance
                ?? throw new System.InvalidOperationException("Player requires the Orchestrator event bus.");
            eventBus.PermanentBossRewardPublished += OnPermanentBossRewardPublished;
            _camera = new Camera3D { Current = true };
            AddChild(_camera);
            _inputBuffer = new InputBuffer();
            AddChild(_inputBuffer);
            Input.MouseMode = Input.MouseModeEnum.Captured;

            var collision = new CollisionShape3D();
            var shape = new CapsuleShape3D { Radius = 0.5f, Height = 1.8f };
            collision.Shape = shape;
            AddChild(collision);

            GD.Print("[PlayerController] Ready — FPS controls active.");
        }

        public override void _ExitTree()
        {
            if (Orchestrator.Instance is { } eventBus && GodotObject.IsInstanceValid(eventBus))
                eventBus.PermanentBossRewardPublished -= OnPermanentBossRewardPublished;
        }

        public void RefreshPermanentHordeUpgrades()
        {
            GlobalManager global = GlobalManager.Instance;
            MoveSpeed = _baseMoveSpeed * global.GetPermanentMoveSpeedMultiplier();
            AttackDamage = _baseAttackDamage * global.GetPermanentDamageMultiplier();
        }

        private void OnPermanentBossRewardPublished(string payloadJson)
        {
            PermanentBossRewardPayload reward =
                GamePayloadJson.Deserialize<PermanentBossRewardPayload>(payloadJson);
            reward.Validate();
            if (!string.IsNullOrEmpty(reward.PassiveUpgradeId))
                RefreshPermanentHordeUpgrades();
        }

        public override void _PhysicsProcess(double delta)
        {
            float deltaSeconds = (float)delta;
            bool onFloor = IsOnFloor();
            _attackCooldownRemaining = Mathf.Max(0.0f, _attackCooldownRemaining - deltaSeconds);

            if (onFloor)
            {
                _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
            }
            else
            {
                _velocity.Y -= _gravity * deltaSeconds;
                _coyoteTimeRemaining = Mathf.Max(0.0f, _coyoteTimeRemaining - deltaSeconds);
            }

            if (_inputBuffer.WasPressedRecently("jump") &&
                (onFloor || _coyoteTimeRemaining > 0.0f))
            {
                _velocity.Y = JumpVelocity;
                _coyoteTimeRemaining = 0.0f;
                _inputBuffer.Consume("jump");
            }

            if (_attackCooldownRemaining <= 0.0f &&
                _inputBuffer.ConsumeIfPressedRecently("attack"))
            {
                Attack();
                _attackCooldownRemaining = Mathf.Max(0.0f, AttackCooldownSeconds);
            }

            var inputDir = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
            var direction = (Transform.Basis * new Vector3(inputDir.X, 0, inputDir.Y)).Normalized();

            float acceleration = inputDir == Vector2.Zero ? GroundDeceleration : GroundAcceleration;
            Vector3 targetVelocity = direction * MoveSpeed;
            _velocity.X = Mathf.MoveToward(
                _velocity.X, targetVelocity.X, acceleration * deltaSeconds);
            _velocity.Z = Mathf.MoveToward(
                _velocity.Z, targetVelocity.Z, acceleration * deltaSeconds);

            Velocity = _velocity;
            MoveAndSlide();
            if (IsOnFloor())
                _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
        }

        public override void _Input(InputEvent @event)
        {
            if (@event is InputEventMouseMotion mouse && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                _yaw -= mouse.Relative.X * MouseSensitivity;
                _pitch -= mouse.Relative.Y * MouseSensitivity;
                _pitch = Mathf.Clamp(_pitch, -1.2f, 1.2f);
                Rotation = new Vector3(0, _yaw, 0);
                _camera.Rotation = new Vector3(_pitch, 0, 0);
            }

            if (@event.IsActionPressed("jump"))
                _inputBuffer.RegisterPress("jump");
            if (@event.IsActionPressed("attack"))
                _inputBuffer.RegisterPress("attack");
        }

        private void Attack()
        {
            var space = GetWorld3D().DirectSpaceState;
            var from = _camera.GlobalPosition;
            var to = from - _camera.GlobalTransform.Basis.Z * AttackRange;
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var result = space.IntersectRay(query);

            if (result.Count > 0)
            {
                GD.Print($"[PlayerController] Hit: {result["collider"]}");
                if (result["collider"].AsGodotObject() is ConquerOfDarkness.IDamageReceiver receiver)
                    receiver.ApplyDamage(AttackDamage);
                GlobalManager.Instance.PlayerScore += 10;
            }
        }
    }
}
