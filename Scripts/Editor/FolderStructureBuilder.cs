#if TOOLS
using Godot;
using System;
using System.IO;

namespace Sinerys.Editor;

[Tool]
public partial class FolderStructureBuilder : EditorScript
{
    private static readonly string[] DirectoriesToCreate =
    {
        // Assets / Art
        "Assets/Art/Tiles/Argentina_Pampa",
        "Assets/Art/Tiles/Brazil_Coast",
        "Assets/Art/Tiles/Egypt_Giza",
        "Assets/Art/Tiles/JurassicJungle",
        "Assets/Art/Tiles/SilentHillInferno",
        "Assets/Art/Tiles/ParallelSkyMirror",
        "Assets/Art/Tiles/_Shared",
        "Assets/Art/Characters/NPCs/Civilians",
        "Assets/Art/Characters/NPCs/Recruitable",
        "Assets/Art/Characters/Enemies/Predators",
        "Assets/Art/Characters/Enemies/Colossal",
        "Assets/Art/Environments/HorizonEffect",
        "Assets/Art/UI/Icons",
        "Assets/Art/UI/Portraits",

        // Assets / Audio
        "Assets/Audio/IndustrialMetal",
        "Assets/Audio/Drones",
        "Assets/Audio/CodecSFX",
        "Assets/Audio/Music/Ambient",
        "Assets/Audio/Music/Combat",

        // Scenes
        "Scenes/Camp",
        "Scenes/Campaign",
        "Scenes/Horde",
        "Scenes/Arena",
        "Scenes/UI",
        "Scenes/UI/HUD",
        "Scenes/UI/Menus",
        "Scenes/Bootstrap",

        // Resources
        "Resources/Manifests",
        "Resources/Biomes",
        "Resources/FactionData",
        "Resources/TileSets",
        "Resources/SpawnTables",
        "Resources/Localization",

        // Scripts
        "Scripts/Core",
        "Scripts/Systems",
        "Scripts/World",
        "Scripts/Narrative",
        "Scripts/Social",
        "Scripts/Combat",
        "Scripts/Visuals",
        "Scripts/Editor",
        "Scripts/Network",
        "Scripts/Utils",

        // Shaders
        "Shaders"
    };

    public override void _Run()
    {
        string root = ProjectSettings.GlobalizePath("res://");
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            GD.PushError("[Sinerys] Project root not found.");
            return;
        }

        int created = 0;
        int existed = 0;
        int failed = 0;

        foreach (string directory in DirectoriesToCreate)
        {
            try
            {
                string fullPath = Path.Combine(root, directory);
                if (Directory.Exists(fullPath))
                {
                    existed++;
                    continue;
                }

                Directory.CreateDirectory(fullPath);
                if (!Directory.Exists(fullPath))
                {
                    throw new IOException($"Directory was not created: {directory}");
                }

                created++;
            }
            catch (Exception exception)
            {
                failed++;
                GD.PushWarning($"[Sinerys] Failed to create {directory}: {exception.Message}");
            }
        }

        if (Engine.IsEditorHint())
        {
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }

        GD.Print($"[Sinerys] Report: {created} created, {existed} already existed, {failed} failed.");
    }
}
#endif
