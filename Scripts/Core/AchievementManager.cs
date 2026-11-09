using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Core;

[GlobalClass]
public partial class AchievementManager : CanvasLayer
{
    private const string AchievementPrefix = "achievement:";
    private const string ParryCountKey = "achievement_progress:parries";
    private static AchievementManager? _instance;
    private SaveManager? _saveManager;
    private PanelContainer? _toast;
    private Label? _toastLabel;
    private Tween? _toastTween;

    public static AchievementManager Instance =>
        _instance is { } instance && GodotObject.IsInstanceValid(instance)
            ? instance
            : throw new InvalidOperationException("AchievementManager autoload is unavailable.");

    [Signal]
    public delegate void AchievementUnlockedEventHandler(string id, string title, string description);

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this && GodotObject.IsInstanceValid(_instance))
            throw new InvalidOperationException("Only one AchievementManager may be active.");
        _instance = this;
    }

    public override void _Ready()
    {
        _saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("AchievementManager requires SaveManager.");
        BuildToast();
    }

    public override void _ExitTree()
    {
        if (_instance == this)
            _instance = null;
    }

    public async Task<bool> UnlockAchievementAsync(string id, string title, string description)
    {
        ValidateAchievement(id, title, description);
        string key = AchievementPrefix + id;
        if (GetInventory().TryGetValue(key, out int alreadyUnlocked) && alreadyUnlocked == 1)
            return false;

        bool saved = await LootRewardManager.Instance.SetInventoryValueAsync(key, 1);
        if (!saved)
        {
            GD.PushError($"[AchievementManager] Could not persist achievement '{id}'.");
            return false;
        }

        ShowToast(title, description);
        EmitSignal(SignalName.AchievementUnlocked, id, title, description);
        GD.Print($"[AchievementManager] Achievement unlocked: {title} — {description}");
        return true;
    }

    public async Task<bool> RecordParryAsync()
    {
        Dictionary<string, int> inventory = GetInventory();
        inventory.TryGetValue(ParryCountKey, out int previous);
        int next = checked(previous + 1);
        bool saved = await LootRewardManager.Instance.SetInventoryValueAsync(ParryCountKey, next);
        if (!saved)
            return false;
        if (next >= 50)
        {
            bool unlocked = await UnlockAchievementAsync(
                "parry_master",
                "PARRY MASTER",
                "Executed 50 successful parries.");
            if (!unlocked && !GetInventory().ContainsKey(AchievementPrefix + "parry_master"))
                GD.PushError("[AchievementManager] Parry Master achievement remains pending.");
        }

        return true;
    }

    private void BuildToast()
    {
        _toast = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.04f,
            AnchorBottom = 0.17f,
            OffsetLeft = -220.0f,
            OffsetRight = 220.0f,
            Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(_toast);
        var layout = new VBoxContainer();
        _toast.AddChild(layout);
        var heading = new Label { Text = "ACHIEVEMENT UNLOCKED" };
        heading.AddThemeColorOverride("font_color", new Color(0.35f, 0.97f, 0.79f));
        heading.AddThemeFontSizeOverride("font_size", 14);
        layout.AddChild(heading);
        _toastLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        layout.AddChild(_toastLabel);
        _toast.Visible = false;
    }

    private void ShowToast(string title, string description)
    {
        if (_toast is null || _toastLabel is null)
            throw new InvalidOperationException("Achievement toast UI is not initialized.");

        _toastTween?.Kill();
        _toastLabel.Text = $"{title.ToUpperInvariant()}\n{description}";
        _toast.Visible = true;
        _toast.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        _toastTween = CreateTween();
        _toastTween.TweenProperty(_toast, "modulate:a", 1.0f, 0.25f);
        _toastTween.TweenInterval(3.0f);
        _toastTween.TweenProperty(_toast, "modulate:a", 0.0f, 0.45f);
        _toastTween.TweenCallback(Callable.From(() => _toast.Visible = false));
    }

    private Dictionary<string, int> GetInventory() =>
        (_saveManager ?? throw new InvalidOperationException("AchievementManager is not ready."))
        .CurrentData.PowerUpsInventory;

    private static void ValidateAchievement(string id, string title, string description)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title) ||
            string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException("Achievement ID, title, and description are required.");
        }
    }
}
