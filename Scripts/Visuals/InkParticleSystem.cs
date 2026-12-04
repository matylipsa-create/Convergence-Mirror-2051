using System;
using System.Collections.Generic;
using Godot;

namespace Convergence.Visuals;

[GlobalClass]
public partial class InkParticleSystem : Node3D
{
    public const int MaximumActiveVisualEffects = 32;
    public const int VisualEffectPressureThreshold = 24;

    private struct InkParticle
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float RemainingLifetime;
        public Color Color;
    }

    [Export]
    public Color InkColor { get; set; } = new(0.05f, 0.05f, 0.08f);

    [Export(PropertyHint.Range, "1,1024,1")]
    public int MaxParticles { get; set; } = 256;

    [Export(PropertyHint.Range, "0.1,100.0,0.1")]
    public float ParticleSpeed { get; set; } = 5.0f;

    [Export(PropertyHint.Range, "0.05,10.0,0.05")]
    public float ParticleLifetime { get; set; } = 0.8f;

    [Export(PropertyHint.Range, "0.001,0.5,0.001")]
    public float TrailLength { get; set; } = 0.1f;

    public int ActiveVisualEffectCount => _activeEffectCount;

    private readonly List<InkParticle> _particles = new();
    private readonly float[] _activeEffectLifetimes =
        new float[MaximumActiveVisualEffects];
    private ImmediateMesh? _mesh;
    private int _activeEffectCount;

    public override void _Ready()
    {
        if (MaxParticles <= 0 || !float.IsFinite(ParticleSpeed) || ParticleSpeed <= 0.0f ||
            !float.IsFinite(ParticleLifetime) || ParticleLifetime <= 0.0f ||
            !float.IsFinite(TrailLength) || TrailLength <= 0.0f)
        {
            throw new InvalidOperationException("InkParticleSystem settings must be finite and positive.");
        }

        _particles.Capacity = Math.Max(_particles.Capacity, MaxParticles);
        _mesh = new ImmediateMesh();
        var renderer = new MeshInstance3D
        {
            Name = "InkTrails",
            Mesh = _mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = InkColor,
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
        AddChild(renderer);
    }

    public void Emit(
        Vector3 position,
        Vector3 direction,
        int amount,
        Color? color = null,
        bool prioritize = false)
    {
        if (!IsFinite(position) || !IsFinite(direction) || amount < 0 ||
            (color.HasValue && !IsFinite(color.Value)))
            throw new ArgumentOutOfRangeException(nameof(amount), "Particle emission values are invalid.");
        if (amount == 0 ||
            _mesh is null ||
            direction.LengthSquared() <= 0.000001f ||
            _activeEffectCount >= MaximumActiveVisualEffects)
            return;

        Vector3 forward = direction.Normalized();
        Color particleColor = color ?? InkColor;
        if (prioritize)
        {
            int available = MaxParticles - _particles.Count;
            int discardCount = Math.Min(_particles.Count, Math.Max(0, amount - available));
            if (discardCount > 0)
                _particles.RemoveRange(0, discardCount);
        }
        int count = Math.Min(amount, MaxParticles - _particles.Count);
        for (int index = 0; index < count; index++)
        {
            var spread = new Vector3(
                (float)GD.RandRange(-0.65, 0.65),
                (float)GD.RandRange(-0.65, 0.65),
                (float)GD.RandRange(-0.65, 0.65));
            Vector3 velocity = (forward + spread).Normalized() *
                ParticleSpeed * (float)GD.RandRange(0.55, 1.0);
            _particles.Add(new InkParticle
            {
                Position = position,
                Velocity = velocity,
                RemainingLifetime = ParticleLifetime * (float)GD.RandRange(0.7, 1.0),
                Color = particleColor
            });
        }

        if (count > 0)
            _activeEffectLifetimes[_activeEffectCount++] = ParticleLifetime;
    }

    public void TrimParticlesToLimit()
    {
        if (_particles.Count > MaxParticles)
            _particles.RemoveRange(0, _particles.Count - MaxParticles);
    }

    public override void _Process(double delta)
    {
        if (_mesh is null)
            return;

        _mesh.ClearSurfaces();
        if (_particles.Count == 0)
            return;

        float frameDelta = (float)delta;
        for (int index = _activeEffectCount - 1; index >= 0; index--)
        {
            float remaining = _activeEffectLifetimes[index] - frameDelta;
            if (remaining > 0.0f)
            {
                _activeEffectLifetimes[index] = remaining;
                continue;
            }

            int lastIndex = --_activeEffectCount;
            _activeEffectLifetimes[index] = _activeEffectLifetimes[lastIndex];
            _activeEffectLifetimes[lastIndex] = 0.0f;
        }

        for (int index = _particles.Count - 1; index >= 0; index--)
        {
            InkParticle particle = _particles[index];
            particle.RemainingLifetime -= frameDelta;
            if (particle.RemainingLifetime <= 0.0f)
            {
                _particles.RemoveAt(index);
                continue;
            }

            particle.Position += particle.Velocity * frameDelta;
            particle.Velocity += Vector3.Down * (ParticleSpeed * 0.45f * frameDelta);
            _particles[index] = particle;
        }

        if (_particles.Count == 0)
            return;

        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (int index = _particles.Count - 1; index >= 0; index--)
        {
            InkParticle particle = _particles[index];
            _mesh.SurfaceSetColor(particle.Color);
            _mesh.SurfaceAddVertex(particle.Position);
            _mesh.SurfaceAddVertex(particle.Position - particle.Velocity * TrailLength);
        }

        _mesh.SurfaceEnd();
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsFinite(Color value) =>
        float.IsFinite(value.R) && float.IsFinite(value.G) &&
        float.IsFinite(value.B) && float.IsFinite(value.A);
}
