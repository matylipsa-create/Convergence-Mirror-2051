using System;
using System.Collections.Generic;
using Convergence.UI;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.UI;

[GlobalClass]
public partial class CharacterCreatorController : Control
{
    private static readonly (string Label, string Value)[] AegisColors =
    {
        ("Metal Gray", "metal"),
        ("Gray", "gray"),
        ("Flesh", "flesh"),
        ("Steel Blue", "steel_blue"),
        ("Tech Cyan", "tech_cyan"),
        ("Abyssal Red", "abyssal_red"),
        ("Golden Accent", "golden_accent")
    };

    private static readonly (string Label, string Value)[] PilotStyles =
    {
        ("Vanguard", "vanguard"),
        ("Recon", "recon"),
        ("Medic", "medic"),
        ("Engineer", "engineer")
    };

    [Export]
    public NodePath NameInputPath { get; set; } = new("Card/Contents/NameInput");

    [Export]
    public NodePath AegisColorSelectorPath { get; set; } = new("Card/Contents/AegisColorSelector");

    [Export]
    public NodePath PilotStyleSelectorPath { get; set; } = new("Card/Contents/PilotStyleSelector");

    [Export]
    public NodePath StatusLabelPath { get; set; } = new("Card/Contents/StatusLabel");

    [Export]
    public NodePath ConfirmButtonPath { get; set; } = new("Card/Contents/Buttons/ConfirmButton");

    [Export]
    public NodePath BackButtonPath { get; set; } = new("Card/Contents/Buttons/BackButton");

    private LineEdit _nameInput = null!;
    private OptionButton _aegisColorSelector = null!;
    private OptionButton _pilotStyleSelector = null!;
    private Label _statusLabel = null!;
    private Button _confirmButton = null!;

    public override void _Ready()
    {
        _nameInput = GetNode<LineEdit>(NameInputPath);
        _aegisColorSelector = GetNode<OptionButton>(AegisColorSelectorPath);
        _pilotStyleSelector = GetNode<OptionButton>(PilotStyleSelectorPath);
        _statusLabel = GetNode<Label>(StatusLabelPath);
        _confirmButton = GetNode<Button>(ConfirmButtonPath);
        Button backButton = GetNode<Button>(BackButtonPath);
        SaveManager saveManager = GetNode<SaveManager>("/root/SaveManager");

        PopulateOptions(_aegisColorSelector, AegisColors);
        PopulateOptions(_pilotStyleSelector, PilotStyles);
        _nameInput.Text = saveManager.CurrentData.PlayerName;
        SelectValue(_aegisColorSelector, saveManager.CurrentData.AegisColor);
        SelectValue(_pilotStyleSelector, saveManager.CurrentData.PilotStyle);

        _confirmButton.Pressed += OnConfirmPressed;
        backButton.Pressed += OnBackPressed;
        _nameInput.TextSubmitted += _ => OnConfirmPressed();
        UiNavigation.Configure(this, new[] { backButton, _confirmButton }, _confirmButton);
        _nameInput.GrabFocus();
    }

    private static void PopulateOptions(
        OptionButton selector,
        IReadOnlyList<(string Label, string Value)> options)
    {
        selector.Clear();
        foreach ((string label, string value) in options)
        {
            int index = selector.ItemCount;
            selector.AddItem(label);
            selector.SetItemMetadata(index, value);
        }

        if (selector.ItemCount > 0)
            selector.Select(0);
    }

    private static void SelectValue(OptionButton selector, string value)
    {
        for (int index = 0; index < selector.ItemCount; index++)
        {
            if (string.Equals(
                    selector.GetItemMetadata(index).AsString(),
                    value,
                    StringComparison.OrdinalIgnoreCase))
            {
                selector.Select(index);
                return;
            }
        }
    }

    private async void OnConfirmPressed()
    {
        string playerName = _nameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(playerName) || playerName.Length > 32)
        {
            _statusLabel.Text = "Elegí un nombre de piloto de 1 a 32 caracteres.";
            return;
        }

        if (_aegisColorSelector.Selected < 0 || _pilotStyleSelector.Selected < 0)
        {
            _statusLabel.Text = "Elegí un color AEGIS y un estilo de piloto.";
            return;
        }

        SaveManager saveManager = GetNode<SaveManager>("/root/SaveManager");
        GameSaveData data = saveManager.CurrentData;
        string previousName = data.PlayerName;
        string previousColor = data.AegisColor;
        string previousStyle = data.PilotStyle;
        data.PlayerName = playerName;
        data.AegisColor = _aegisColorSelector
            .GetItemMetadata(_aegisColorSelector.Selected)
            .AsString();
        data.PilotStyle = _pilotStyleSelector
            .GetItemMetadata(_pilotStyleSelector.Selected)
            .AsString();

        _confirmButton.Disabled = true;
        _statusLabel.Text = "Guardando personaje...";
        if (!await saveManager.SaveGameAsync())
        {
            data.PlayerName = previousName;
            data.AegisColor = previousColor;
            data.PilotStyle = previousStyle;
            _statusLabel.Text = "No se pudo guardar. Revisá el almacenamiento e intentá otra vez.";
            _confirmButton.Disabled = false;
            return;
        }

        Error error = GetTree().ChangeSceneToFile("res://Scenes/World/SSAlluvion.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Personaje guardado, pero no se pudo abrir el Hub: {error}.";
            _confirmButton.Disabled = false;
        }
    }

    private void OnBackPressed()
    {
        Error error = GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"No se pudo volver al menú: {error}.";
            GD.PushError($"[CharacterCreator] Could not return to the main menu: {error}.");
        }
    }
}
