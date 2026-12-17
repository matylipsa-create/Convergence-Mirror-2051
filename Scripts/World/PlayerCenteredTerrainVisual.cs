using System;
using Godot;

namespace Sinerys.Vision.World;

public partial class PlayerCenteredTerrainVisual : Node3D
{
    public const float MaximumVisibilityRadius = 20.0f;

    private const string TerrainShaderCode = """
        shader_type spatial;

        uniform vec4 albedo_color : source_color = vec4(1.0);
        uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
        uniform bool has_albedo_texture = false;
        uniform float roughness : hint_range(0.0, 1.0) = 1.0;
        uniform float metallic : hint_range(0.0, 1.0) = 0.0;
        uniform float maximum_visibility_radius = 20.0;
        uniform vec2 terrain_center = vec2(0.0);
        uniform float uv_scale = 1.0;
        uniform float grid_strength = 0.0;

        varying vec2 terrain_world_xz;

        void vertex() {
            terrain_world_xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
        }

        void fragment() {
            if (distance(terrain_world_xz, terrain_center) > maximum_visibility_radius) {
                discard;
            }

            vec4 surface_color = albedo_color;
            if (has_albedo_texture) {
                surface_color *= texture(albedo_texture, UV * uv_scale);
            }

            if (grid_strength > 0.0) {
                vec2 grid_uv = fract(terrain_world_xz * uv_scale);
                float grid_line = min(min(grid_uv.x, 1.0 - grid_uv.x), min(grid_uv.y, 1.0 - grid_uv.y));
                float grid_mask = 1.0 - smoothstep(0.0, 0.08, grid_line);
                surface_color.rgb = mix(surface_color.rgb, surface_color.rgb * 0.55, grid_mask * clamp(grid_strength, 0.0, 1.0));
            }

            ALBEDO = surface_color.rgb;
            ROUGHNESS = roughness;
            METALLIC = metallic;
        }
        """;

    private Node3D? _player;
    private bool _discoverPlayerFromGroup;
    private FloorBinding[] _floorBindings = Array.Empty<FloorBinding>();

    public static PlayerCenteredTerrainVisual Attach(
        Node parent,
        Node3D? player,
        params MeshInstance3D[] sourceFloors)
        => Attach(parent, player, 0.0f, sourceFloors);

    public static PlayerCenteredTerrainVisual Attach(
        Node parent,
        Node3D? player,
        float gridStrength,
        params MeshInstance3D[] sourceFloors)
    {
        if (parent is null)
            throw new ArgumentNullException(nameof(parent));
        if (sourceFloors is null || sourceFloors.Length == 0)
            throw new ArgumentException("At least one source floor is required.", nameof(sourceFloors));

        var visual = new PlayerCenteredTerrainVisual
        {
            Name = "PlayerCenteredTerrainVisual",
            _player = player ?? parent as Node3D,
            _discoverPlayerFromGroup = player is null && parent is not Node3D
        };
        visual._floorBindings = CreateFloorBindings(sourceFloors, gridStrength);
        visual.SetAsTopLevel(true);
        parent.AddChild(visual);
        visual.UpdateCenter();
        return visual;
    }

    public override void _Ready()
    {
        if (_discoverPlayerFromGroup)
        {
            Node? candidate = GetTree().GetFirstNodeInGroup("Player");
            if (candidate is not Node3D player ||
                !GodotObject.IsInstanceValid(player) ||
                GetParent() is not Node3D parent ||
                !parent.IsAncestorOf(player))
            {
                throw new InvalidOperationException(
                    "Player-centered terrain requires a player in the parent scene or the Player group.");
            }

            _player = player;
            _discoverPlayerFromGroup = false;
        }

        UpdateCenter();
    }

    public override void _Process(double delta) => UpdateCenter();

    public void RefreshMaterials(params MeshInstance3D[] sourceFloors)
    {
        if (sourceFloors is null || sourceFloors.Length != _floorBindings.Length)
            throw new ArgumentException(
                "The refreshed floor set must match the attached floor set.",
                nameof(sourceFloors));

        var sourceMaterials = new StandardMaterial3D[sourceFloors.Length];
        for (int index = 0; index < sourceFloors.Length; index++)
        {
            FloorBinding binding = _floorBindings[index];
            MeshInstance3D sourceFloor = sourceFloors[index];
            if (sourceFloor != binding.SourceFloor)
                throw new ArgumentException(
                    "The refreshed floor set must match the attached floor set.",
                    nameof(sourceFloors));

            sourceMaterials[index] = ResolveFloorMaterial(sourceFloor, binding.SourceMaterial);
        }

        for (int index = 0; index < _floorBindings.Length; index++)
        {
            FloorBinding binding = _floorBindings[index];
            binding.SourceMaterial = sourceMaterials[index];
            ConfigureMaterial(binding.Material, binding.SourceMaterial, binding.GridStrength);
        }
    }

    private static FloorBinding[] CreateFloorBindings(MeshInstance3D[] sourceFloors, float gridStrength)
    {
        var bindings = new FloorBinding[sourceFloors.Length];
        var shader = new Shader { Code = TerrainShaderCode };
        for (int index = 0; index < sourceFloors.Length; index++)
        {
            MeshInstance3D sourceFloor = sourceFloors[index]
                ?? throw new ArgumentException("A source floor cannot be null.", nameof(sourceFloors));
            StandardMaterial3D sourceMaterial = ResolveFloorMaterial(sourceFloor, null);
            var material = new ShaderMaterial { Shader = shader };
            ConfigureMaterial(material, sourceMaterial, gridStrength);
            bindings[index] = new FloorBinding(sourceFloor, sourceMaterial, material, gridStrength);
        }

        foreach (FloorBinding binding in bindings)
            binding.SourceFloor.MaterialOverride = binding.Material;

        return bindings;
    }

    private static StandardMaterial3D ResolveFloorMaterial(
        MeshInstance3D sourceFloor,
        StandardMaterial3D? fallback)
    {
        Mesh sourceMesh = sourceFloor.Mesh
            ?? throw new InvalidOperationException($"Floor '{sourceFloor.Name}' has no mesh.");
        if (sourceMesh.GetSurfaceCount() != 1)
            throw new InvalidOperationException(
                $"Floor '{sourceFloor.Name}' must have exactly one mesh surface.");

        Material? sourceMaterial = sourceFloor.MaterialOverride;
        if (sourceMaterial is ShaderMaterial)
        {
            if (fallback is not null)
                return fallback;

            sourceMaterial = sourceFloor.GetSurfaceOverrideMaterial(0)
                ?? sourceMesh.SurfaceGetMaterial(0);
            if (sourceMaterial is ShaderMaterial)
                sourceMaterial = null;
            if (sourceMaterial is null)
            {
                GD.PushWarning(
                    $"Floor '{sourceFloor.Name}' has no StandardMaterial3D fallback; using neutral terrain material.");
                return new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1.0f };
            }
        }

        sourceMaterial ??= sourceFloor.GetSurfaceOverrideMaterial(0)
            ?? sourceMesh.SurfaceGetMaterial(0);
        if (sourceMaterial is null)
            return new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1.0f };
        if (sourceMaterial is not StandardMaterial3D standardMaterial)
            throw new InvalidOperationException(
                $"Floor '{sourceFloor.Name}' must use a StandardMaterial3D.");

        return standardMaterial;
    }

    private static void ConfigureMaterial(
        ShaderMaterial target,
        StandardMaterial3D source,
        float gridStrength = 0.0f)
    {
        target.SetShaderParameter("albedo_color", source.AlbedoColor);
        target.SetShaderParameter("has_albedo_texture", source.AlbedoTexture is not null);
        if (source.AlbedoTexture is not null)
            target.SetShaderParameter("albedo_texture", source.AlbedoTexture);
        target.SetShaderParameter("roughness", source.Roughness);
        target.SetShaderParameter("metallic", source.Metallic);
        target.SetShaderParameter("maximum_visibility_radius", MaximumVisibilityRadius);
        target.SetShaderParameter("uv_scale", source.Uv1Scale.X);
        target.SetShaderParameter("grid_strength", gridStrength);
    }

    private void UpdateCenter()
    {
        if (_player is null || !GodotObject.IsInstanceValid(_player))
            return;
        if (!IsInsideTree())
        {
            // The node is not in the tree yet; defer the transform read to
            // avoid the "!is_inside_tree()" runtime error.
            return;
        }

        Vector3 playerPosition = _player.GlobalPosition;
        GlobalPosition = new Vector3(playerPosition.X, GlobalPosition.Y, playerPosition.Z);
        var center = new Vector2(playerPosition.X, playerPosition.Z);
        foreach (FloorBinding binding in _floorBindings)
            binding.Material.SetShaderParameter("terrain_center", center);
    }

    private sealed class FloorBinding
    {
        public FloorBinding(
            MeshInstance3D sourceFloor,
            StandardMaterial3D sourceMaterial,
            ShaderMaterial material,
            float gridStrength)
        {
            SourceFloor = sourceFloor;
            SourceMaterial = sourceMaterial;
            Material = material;
            GridStrength = gridStrength;
        }

        public MeshInstance3D SourceFloor { get; }
        public StandardMaterial3D SourceMaterial { get; set; }
        public ShaderMaterial Material { get; }
        public float GridStrength { get; }
    }
}
