using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sinerys.Tools.SinerysLint;

internal static class Program
{
	private static readonly Regex NamespaceDeclaration = new(
		@"^\s*namespace\s+[A-Za-z_][A-Za-z0-9_.]*(?:\s*;|\s*\{)",
		RegexOptions.Multiline | RegexOptions.Compiled);

	private static readonly Regex UiImport = new(
		@"^\s*using\s+(?:global::)?(?:Scripts\.UI|Sinerys\.UI|ConquerOfDarkness\.UI)(?:\.[A-Za-z_][A-Za-z0-9_.]*)?\s*;",
		RegexOptions.Multiline | RegexOptions.Compiled);

	private static readonly Regex ForbiddenFileApi = new(
		@"\b(?:System\.IO\.)?File\s*\.\s*(?:Open|WriteAllText)\s*\(",
		RegexOptions.Compiled);

	public static int Main(string[] args)
	{
		string root = FindProjectRoot(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
		string scriptsRoot = Path.Combine(root, "Scripts");
		List<string> sourceFiles = GetSourceFiles(scriptsRoot);
		List<string> violations = new();

		Console.WriteLine($"SinerysLint: {root}");
		int romaStart = violations.Count;
		foreach (string file in sourceFiles)
		{
			string source = File.ReadAllText(file);
			if (!NamespaceDeclaration.IsMatch(source))
			{
				violations.Add($"Roma: {Relative(root, file)} has no namespace declaration.");
			}
		}
		PrintRule("Roma", "Every Scripts/*.cs file declares a namespace", violations.Count - romaStart);

		string gameplayRoot = Path.Combine(scriptsRoot, "Gameplay");
		int davinciStart = violations.Count;
		if (Directory.Exists(gameplayRoot))
		{
			foreach (string file in GetSourceFiles(gameplayRoot))
			{
				string source = File.ReadAllText(file);
				foreach (Match match in UiImport.Matches(source))
				{
					violations.Add($"DaVinci: {Relative(root, file)}:{LineNumber(source, match.Index)} imports UI directly.");
				}
			}

			PrintRule("DaVinci", "Gameplay does not import UI", violations.Count - davinciStart);
		}
		else
		{
			Console.WriteLine("DaVinci: 0 violations (Scripts/Gameplay does not exist; rule is vacuous).");
		}

		int chinaStart = violations.Count;
		foreach (string file in sourceFiles)
		{
			if (string.Equals(Path.GetFileName(file), "SaveManager.cs", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			string source = File.ReadAllText(file);
			foreach (Match match in ForbiddenFileApi.Matches(source))
			{
				violations.Add($"China: {Relative(root, file)}:{LineNumber(source, match.Index)} uses File.Open/File.WriteAllText.");
			}
		}
		PrintRule("China", "Only SaveManager.cs may use File.Open/File.WriteAllText", violations.Count - chinaStart);

		foreach (string violation in violations)
		{
			Console.WriteLine($"VIOLATION: {violation}");
		}

		Console.WriteLine($"Rules: 3; Violations: {violations.Count}.");
		return violations.Count == 0 ? 0 : 1;
	}

	private static string FindProjectRoot(string startPath)
	{
		DirectoryInfo? current = new(Path.GetFullPath(startPath));
		while (current is not null)
		{
			if (File.Exists(Path.Combine(current.FullName, "project.godot")) &&
				Directory.Exists(Path.Combine(current.FullName, "Scripts")))
			{
				return current.FullName;
			}

			current = current.Parent;
		}

		throw new DirectoryNotFoundException($"Could not find the project root above '{startPath}'.");
	}

	private static List<string> GetSourceFiles(string directory)
	{
		if (!Directory.Exists(directory))
		{
			return new List<string>();
		}

		return Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories)
			.Where(file => !Path.GetRelativePath(directory, file).Split(Path.DirectorySeparatorChar)
				.Any(part => part.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
					part.Equals("obj", StringComparison.OrdinalIgnoreCase)))
			.ToList();
	}

	private static int LineNumber(string source, int index)
	{
		int line = 1;
		for (int position = 0; position < index; position++)
		{
			if (source[position] == '\n')
			{
				line++;
			}
		}

		return line;
	}

	private static string Relative(string root, string path)
	{
		return Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
	}

	private static void PrintRule(string name, string description, int count)
	{
		Console.WriteLine($"{name}: {count} violations - {description}.");
	}
}
