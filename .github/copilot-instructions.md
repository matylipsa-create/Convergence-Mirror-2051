# Project context

- This repository is a Godot .NET project. The project file targets .NET 8 and uses Godot .NET SDK 4.7.2.
- Core gameplay C# scripts are under `04_GODOT_CORE/`.
- Use the user's `#file` references to inspect relevant scripts before proposing edits. Do not infer the Godot scene tree from C# source alone.
- Keep changes focused on the requested behavior and preserve unrelated existing work.
- Do not modify `addons/` or `project.godot` unless the user explicitly requests changes to those paths.
- Validate C# changes with `dotnet build ConquerOfDarkness.csproj --configuration Debug --warnaserror` and report the raw result.
