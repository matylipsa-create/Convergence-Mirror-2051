using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Narrative;

namespace Convergence.UI;

[GlobalClass]
public partial class CodecController : CanvasLayer
{
    [Export(PropertyHint.Range, "0.005,0.2,0.005")]
    public float CharactersPerSecond { get; set; } = 36.0f;

    private readonly List<string> _textElements = new();
    private PanelContainer? _panel;
    private Label? _speakerLabel;
    private RichTextLabel? _dialogueLabel;
    private ColorRect? _scanlineOverlay;
    private RadioCodecManager? _codec;
    private int _visibleCharacters;
    private float _typewriterTimer;
    private float _scanlineTime;

    public override void _Ready()
    {
        if (!float.IsFinite(CharactersPerSecond) || CharactersPerSecond <= 0.0f)
            throw new InvalidOperationException("Codec typewriter speed must be finite and positive.");

        BuildTerminal();
        BindToRadioCodec();
    }

    public override void _Process(double delta)
    {
        _scanlineTime += (float)delta;
        if (_scanlineOverlay is not null)
        {
            float alpha = 0.12f + (Mathf.Sin(_scanlineTime * 2.0f) + 1.0f) * 0.04f;
            _scanlineOverlay.Color = new Color(0.18f, 0.85f, 0.9f, alpha);
        }

        if (_visibleCharacters >= _textElements.Count || _dialogueLabel is null)
            return;

        _typewriterTimer += (float)delta;
        float characterInterval = 1.0f / CharactersPerSecond;
        while (_typewriterTimer >= characterInterval && _visibleCharacters < _textElements.Count)
        {
            _typewriterTimer -= characterInterval;
            _visibleCharacters++;
            _dialogueLabel.Text = string.Concat(_textElements.GetRange(0, _visibleCharacters));
        }
    }

    public void ShowMessage(string speaker, string text)
    {
        if (string.IsNullOrWhiteSpace(speaker) || string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Codec transmissions require a speaker and message.");
        if (_speakerLabel is null || _dialogueLabel is null || _panel is null)
            throw new InvalidOperationException("CodecController is not ready.");

        _speakerLabel.Text = $"> {speaker.Trim().ToUpperInvariant()} // CONNECTION ESTABLISHED";
        _textElements.Clear();
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text.Trim());
        while (elements.MoveNext())
        {
            if (elements.Current is string element)
                _textElements.Add(element);
            else
                throw new InvalidOperationException("Codec text element enumeration returned an invalid value.");
        }

        _visibleCharacters = 0;
        _typewriterTimer = 0.0f;
        _dialogueLabel.Text = string.Empty;
        _panel.Visible = true;
        _panel.Modulate = Colors.White;
    }

    public void Dismiss()
    {
        if (_panel is not null)
            _panel.Visible = false;
    }

    public override void _ExitTree()
    {
        if (_codec is not null && GodotObject.IsInstanceValid(_codec))
            _codec.TransmissionStarted -= OnTransmissionStarted;
    }

    private void BindToRadioCodec()
    {
        Orchestrator orchestrator = Orchestrator.Instance
            ?? throw new InvalidOperationException("Codec UI requires the Orchestrator autoload.");
        _codec = orchestrator.RadioCodec
            ?? throw new InvalidOperationException("Orchestrator has no RadioCodecManager.");
        _codec.TransmissionStarted += OnTransmissionStarted;
    }

    private void OnTransmissionStarted(string sender, string message) => ShowMessage(sender, message);

    private void BuildTerminal()
    {
        _panel = new PanelContainer
        {
            Name = "CodecWindow",
            AnchorLeft = 0.06f,
            AnchorTop = 0.68f,
            AnchorRight = 0.48f,
            AnchorBottom = 0.94f,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(_panel);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(content);
        _speakerLabel = new Label { Text = "> COMMAND // CONNECTION ESTABLISHED" };
        _speakerLabel.AddThemeColorOverride("font_color", new Color(0.38f, 0.98f, 0.79f));
        _speakerLabel.AddThemeFontSizeOverride("font_size", 14);
        content.AddChild(_speakerLabel);
        _dialogueLabel = new RichTextLabel
        {
            FitContent = true,
            ScrollActive = false,
            BbcodeEnabled = false,
            CustomMinimumSize = new Vector2(0, 68)
        };
        _dialogueLabel.AddThemeColorOverride("default_color", new Color(0.78f, 0.9f, 0.92f));
        _dialogueLabel.AddThemeFontSizeOverride("normal_font_size", 15);
        content.AddChild(_dialogueLabel);
        _scanlineOverlay = new ColorRect
        {
            Color = new Color(0.18f, 0.85f, 0.9f, 0.12f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _scanlineOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _panel.AddChild(_scanlineOverlay);
        _scanlineOverlay.ZIndex = 1;
    }
}
