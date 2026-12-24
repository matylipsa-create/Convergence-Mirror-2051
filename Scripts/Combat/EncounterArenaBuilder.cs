using System;
using Godot;

namespace Convergence.Combat;

public static class EncounterArenaBuilder
{
    public const float PassageClearWidth = 4.5f;
    public const float DoorClearHeight = 4.2f;
    private const float BuildingSize = 18.0f;
    private const float BuildingHeight = 5.0f;
    private const float WallThickness = 0.6f;

    public static void BuildClosedStructures(
        Node3D parent,
        in EncounterProfile profile,
        BoxMesh sharedBoxMesh,
        StandardMaterial3D rescueMaterial,
        StandardMaterial3D resourceMaterial)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(sharedBoxMesh);
        ArgumentNullException.ThrowIfNull(rescueMaterial);
        ArgumentNullException.ThrowIfNull(resourceMaterial);
        if (!profile.UsesClosedCorridors || !profile.UsesStructures)
            return;

        BuildVipRescueBuilding(parent, sharedBoxMesh, rescueMaterial);
        BuildResourceRiskBuilding(parent, sharedBoxMesh, resourceMaterial);
    }

    private static void BuildVipRescueBuilding(
        Node3D parent,
        BoxMesh sharedBoxMesh,
        StandardMaterial3D material)
    {
        const float centerX = -39.0f;
        const float centerZ = 14.0f;
        float wallCenterOffset = BuildingSize * 0.5f - 0.3f;

        Node3D building = new() { Name = "VIPRescueDefenseBuilding" };
        parent.AddChild(building);

        AddCampBox(
            building,
            "VIPWestWall",
            new Vector3(centerX - wallCenterOffset, BuildingHeight * 0.5f, centerZ),
            new Vector3(WallThickness, BuildingHeight, BuildingSize),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "VIPNorthWall",
            new Vector3(centerX, BuildingHeight * 0.5f, centerZ + wallCenterOffset),
            new Vector3(BuildingSize, BuildingHeight, WallThickness),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "VIPSouthWall",
            new Vector3(centerX, BuildingHeight * 0.5f, centerZ - wallCenterOffset),
            new Vector3(BuildingSize, BuildingHeight, WallThickness),
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "VIPEastEntrance",
            new Vector3(centerX + wallCenterOffset, 0.0f, centerZ),
            alongX: false,
            BuildingSize,
            BuildingHeight,
            WallThickness,
            PassageClearWidth,
            DoorClearHeight,
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "VIPInteriorPassage",
            new Vector3(centerX, 0.0f, centerZ),
            alongX: false,
            BuildingSize - WallThickness,
            3.8f,
            0.35f,
            PassageClearWidth,
            3.5f,
            material,
            sharedBoxMesh);

        AddCorridorWallsAlongX(
            parent,
            "VIPPlazaCorridor",
            -30.0f,
            -22.0f,
            centerZ,
            PassageClearWidth,
            material,
            sharedBoxMesh);
    }

    private static void BuildResourceRiskBuilding(
        Node3D parent,
        BoxMesh sharedBoxMesh,
        StandardMaterial3D material)
    {
        const float centerX = 39.0f;
        const float centerZ = -14.0f;
        float wallCenterOffset = BuildingSize * 0.5f - 0.3f;

        Node3D building = new() { Name = "ResourceRiskBuilding" };
        parent.AddChild(building);

        AddCampBox(
            building,
            "ResourceEastWall",
            new Vector3(centerX + wallCenterOffset, BuildingHeight * 0.5f, centerZ),
            new Vector3(WallThickness, BuildingHeight, BuildingSize),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "ResourceNorthWall",
            new Vector3(centerX, BuildingHeight * 0.5f, centerZ + wallCenterOffset),
            new Vector3(BuildingSize, BuildingHeight, WallThickness),
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceWestEntrance",
            new Vector3(centerX - wallCenterOffset, 0.0f, centerZ),
            alongX: false,
            BuildingSize,
            BuildingHeight,
            WallThickness,
            PassageClearWidth,
            DoorClearHeight,
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceSouthEntrance",
            new Vector3(centerX, 0.0f, centerZ - wallCenterOffset),
            alongX: true,
            BuildingSize,
            BuildingHeight,
            WallThickness,
            PassageClearWidth,
            DoorClearHeight,
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceInteriorPassage",
            new Vector3(centerX, 0.0f, centerZ),
            alongX: true,
            BuildingSize - WallThickness,
            3.8f,
            0.35f,
            PassageClearWidth,
            3.5f,
            material,
            sharedBoxMesh);

        AddCorridorWallsAlongX(
            parent,
            "ResourcePlazaCorridor",
            22.0f,
            30.0f,
            centerZ,
            PassageClearWidth,
            material,
            sharedBoxMesh);
        AddCorridorWallsAlongZ(
            parent,
            "ResourceSideCorridor",
            centerX,
            -38.0f,
            -23.0f,
            PassageClearWidth,
            material,
            sharedBoxMesh);
    }

    private static void AddDoorWall(
        Node3D parent,
        string name,
        Vector3 center,
        bool alongX,
        float length,
        float wallHeight,
        float thickness,
        float openingWidth,
        float openingHeight,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        if (openingWidth <= 0.0f || openingWidth >= length ||
            openingHeight <= 0.0f || openingHeight >= wallHeight)
        {
            throw new ArgumentOutOfRangeException(
                nameof(openingWidth),
                "Door opening must fit inside the wall.");
        }

        float segmentLength = (length - openingWidth) * 0.5f;
        Vector3 along = alongX ? Vector3.Right : Vector3.Forward;
        Vector3 segmentSize = alongX
            ? new Vector3(segmentLength, wallHeight, thickness)
            : new Vector3(thickness, wallHeight, segmentLength);
        Vector3 wallCenter = center + Vector3.Up * (wallHeight * 0.5f);
        Vector3 segmentOffset = along * (openingWidth * 0.5f + segmentLength * 0.5f);

        AddCampBox(parent, $"{name}Left", wallCenter - segmentOffset, segmentSize, material, sharedBoxMesh);
        AddCampBox(parent, $"{name}Right", wallCenter + segmentOffset, segmentSize, material, sharedBoxMesh);

        float lintelHeight = wallHeight - openingHeight;
        Vector3 lintelSize = alongX
            ? new Vector3(openingWidth, lintelHeight, thickness)
            : new Vector3(thickness, lintelHeight, openingWidth);
        Vector3 lintelCenter = center + Vector3.Up * (openingHeight + lintelHeight * 0.5f);
        AddCampBox(parent, $"{name}Lintel", lintelCenter, lintelSize, material, sharedBoxMesh);
    }

    private static void AddCorridorWallsAlongX(
        Node3D parent,
        string name,
        float startX,
        float endX,
        float centerZ,
        float width,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        float length = Mathf.Abs(endX - startX);
        float centerX = (startX + endX) * 0.5f;
        float wallThickness = 0.3f;
        const float wallHeight = 2.4f;
        float sideOffset = width * 0.5f + wallThickness * 0.5f;
        Vector3 size = new(length, wallHeight, wallThickness);
        AddCampBox(
            parent,
            $"{name}North",
            new Vector3(centerX, wallHeight * 0.5f, centerZ + sideOffset),
            size,
            material,
            sharedBoxMesh);
        AddCampBox(
            parent,
            $"{name}South",
            new Vector3(centerX, wallHeight * 0.5f, centerZ - sideOffset),
            size,
            material,
            sharedBoxMesh);
    }

    private static void AddCorridorWallsAlongZ(
        Node3D parent,
        string name,
        float centerX,
        float startZ,
        float endZ,
        float width,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        float length = Mathf.Abs(endZ - startZ);
        float centerZ = (startZ + endZ) * 0.5f;
        float wallThickness = 0.3f;
        const float wallHeight = 2.4f;
        float sideOffset = width * 0.5f + wallThickness * 0.5f;
        Vector3 size = new(wallThickness, wallHeight, length);
        AddCampBox(
            parent,
            $"{name}East",
            new Vector3(centerX + sideOffset, wallHeight * 0.5f, centerZ),
            size,
            material,
            sharedBoxMesh);
        AddCampBox(
            parent,
            $"{name}West",
            new Vector3(centerX - sideOffset, wallHeight * 0.5f, centerZ),
            size,
            material,
            sharedBoxMesh);
    }

    private static void AddCampBox(
        Node3D parent,
        string name,
        Vector3 position,
        Vector3 size,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        var body = new StaticBody3D { Name = name, Position = position };
        body.AddChild(new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Shape = new BoxShape3D { Size = size }
        });
        body.AddChild(new MeshInstance3D
        {
            Name = "Visual",
            Mesh = sharedBoxMesh,
            Scale = size,
            MaterialOverride = material
        });
        parent.AddChild(body);
    }
}
