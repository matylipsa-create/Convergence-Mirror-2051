using System;
using System.Collections.Generic;
using Godot;

namespace Convergence.Visuals;

[GlobalClass]
public partial class InkParticleSystem : Node3D
{
    private struct InkParticle
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float RemainingLifetime;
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

    private readonly List<InkParticle> _particles = new();
    private ImmediateMesh? _mesh;

    public override void _Ready()
    {
        if (MaxParticles <= 0 || !float.IsFinite(ParticleSpeed) || ParticleSpeed <= 0.0f ||
            !float.IsFinite(ParticleLifetime) || ParticleLifetime <= 0.0f ||
            !float.IsFinite(TrailLength) || TrailLength <= 0.0f)
        {
            throw new InvalidOperationException("InkParticleSystem settings must be finite and positive.");
        }

        _mesh = new ImmediateMesh();
        var renderer = new MeshInstance3D
        {
            Name = "InkTrails",
            Mesh = _mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = InkColor,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
        AddChild(renderer);
    }

    public void Emit(Vector3 position, Vector3 direction, int amount)
    {
        if (!IsFinite(position) || !IsFinite(direction) || amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Particle emission values are invalid.");
        if (amount == 0 || _mesh is null || direction.LengthSquared() <= 0.000001f)
            return;

        Vector3 forward = direction.Normalized();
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
                RemainingLifetime = ParticleLifetime * (float)GD.RandRange(0.7, 1.0)
            });
        }
    }

    public override void _Process(double delta)
    {
        if (_mesh is null)
            return;

        _mesh.ClearSurfaces();
        if (_particles.Count == 0)
            return;

        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        _mesh.SurfaceSetColor(InkColor);
        float frameDelta = (float)delta;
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
            _mesh.SurfaceAddVertex(particle.Position);
            _mesh.SurfaceAddVertex(particle.Position - particle.Velocity * TrailLength);
            _particles[index] = particle;
        }

        _mesh.SurfaceEnd();
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
