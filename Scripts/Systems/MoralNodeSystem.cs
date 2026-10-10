using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MoralNodeSystem : Node
{
    private PlayerController? _operator;
    private ConsumableItem? _emergencyAdrenaline;
    private int _availableAdrenalineDoses;
    private bool _vetoActive;
    private bool _automaticDoseInjected;

    public int AvailableAdrenalineDoses => _availableAdrenalineDoses;
    public bool VetoActive => _vetoActive;

    public void Configure(ConsumableItem emergencyAdrenaline)
    {
        ArgumentNullException.ThrowIfNull(emergencyAdrenaline);
        emergencyAdrenaline.Validate();
        if (!string.Equals(
                emergencyAdrenaline.ItemId,
                "item_dea_adrenaline",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("MoralNodeSystem requires the DEA adrenaline item.", nameof(emergencyAdrenaline));
        }
        _emergencyAdrenaline = emergencyAdrenaline;
    }

    public override void _Ready()
    {
        _operator = GetParent<PlayerController>();
        if (_emergencyAdrenaline is null)
        {
            MitigationItemCatalog catalog = MitigationItemCatalog.Load();
            if (!catalog.TryGetConsumable("item_dea_adrenaline", out _emergencyAdrenaline) ||
                _emergencyAdrenaline is null)
            {
                throw new InvalidOperationException(
                    "MoralNodeSystem requires item_dea_adrenaline in the mitigation catalog.");
            }
        }
    }

    public void GrantAdrenalineDoses(int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        _availableAdrenalineDoses = checked(_availableAdrenalineDoses + quantity);
        EvaluateStability(_operator?.MentalStability ?? 1.0f);
    }

    internal void RecordAdrenalineDoseUsed()
    {
        if (_availableAdrenalineDoses > 0)
            _availableAdrenalineDoses--;
    }

    public void EvaluateStability(float stability)
    {
        if (!float.IsFinite(stability) || stability is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(stability));

        if (stability <= 0.0f)
        {
            ActivateHumanVeto();
            return;
        }

        _automaticDoseInjected = false;
        if (_vetoActive)
            SetSquadVeto(false);
    }

    public static bool IsFriendlyFireBlocked(Node3D? source, Node3D target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (source is null || !source.IsInGroup("Operators") || !target.IsInGroup("Operators"))
            return false;

        foreach (Node node in target.GetTree().GetNodesInGroup("Operators"))
        {
            if (node is PlayerController player && player.FriendlyFireVetoActive)
                return true;
        }

        return false;
    }

    private void ActivateHumanVeto()
    {
        if (!_vetoActive)
        {
            _vetoActive = true;
            SetSquadVeto(true);
            GD.Print("[MoralNodeSystem] Human veto activated; operator friendly fire is blocked.");
        }

        if (!_automaticDoseInjected &&
            _availableAdrenalineDoses > 0 &&
            _emergencyAdrenaline is not null &&
            _operator is { IsDead: false } player &&
            player.TryConsumeGrantedConsumable(_emergencyAdrenaline))
        {
            _availableAdrenalineDoses--;
            _automaticDoseInjected = true;
            GD.Print("[MoralNodeSystem] Injected the last available DEA adrenaline dose.");
        }
    }

    private void SetSquadVeto(bool active)
    {
        _vetoActive = active;
        if (_operator is null || !GodotObject.IsInstanceValid(_operator))
            return;

        Godot.Collections.Array<Node> operators = _operator.GetTree().GetNodesInGroup("Operators");
        bool anotherOperatorNeedsVeto = false;
        if (!active)
        {
            foreach (Node node in operators)
            {
                if (node is PlayerController player && player.MentalStability <= 0.0f)
                {
                    anotherOperatorNeedsVeto = true;
                    break;
                }
            }
        }

        foreach (Node node in operators)
        {
            if (node is PlayerController player)
                player.SetFriendlyFireVeto(active || anotherOperatorNeedsVeto);
        }
    }
}
