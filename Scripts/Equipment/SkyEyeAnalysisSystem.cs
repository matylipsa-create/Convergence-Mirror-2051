using System;
using System.Collections.Generic;
using Convergence.Core;
using Convergence.Modes.Horde;
using Godot;

namespace Convergence.Equipment;

public enum SkyEyeRange
{
    Level1 = 15,
    Level2 = 17,
    Level3 = 20
}

public enum AnalysisLayer
{
    BrokenParts,
    Lootable,
    EasterEgg,
    WeakPoints
}

public partial class SkyEyeAnalysisSystem : Node, ISynapseAgent
{
    private const float RechargeResumeThreshold = 0.5f;
    private const float ScanIntervalSeconds = 0.5f;
    private readonly List<AnalysisLayer> _activeLayers = new() { AnalysisLayer.BrokenParts };
    private float _currentEnergy;
    private float _scanRadius = (float)SkyEyeRange.Level1;
    private float _scanElapsed;
    private bool _isScanning;
    private bool _isDepleted;

    public string AgentName => "SkyEye_Analysis_System";
    public AgentBias Bias => AgentBias.Performance;
    public bool IsActive { get; set; } = true;
    public float CurrentEnergy => _currentEnergy;
    public float ScanRadius => _scanRadius;
    public bool IsScanning => _isScanning;
    public bool IsDepleted => _isDepleted;
    public IReadOnlyList<AnalysisLayer> ActiveLayers => _activeLayers;

    public event Action<AnalysisLayer, Node3D>? AnalysisTargetDetected;

    [Export]
    public SkyEyeRange CurrentRange = SkyEyeRange.Level1;

    [Export]
    public float MaxEnergy = 100.0f;

    [Export]
    public float EnergyDrainPerSecond = 10.0f;

    [Export]
    public float EnergyRechargePerSecond = 5.0f;

    public override void _Ready()
    {
        ValidateConfiguration();
        _ = GetScanOrigin();
        UpdateScanRadius();
    }

    public void InitializeSynapse()
    {
        ValidateConfiguration();
        _currentEnergy = MaxEnergy;
        _isScanning = false;
        _isDepleted = false;
        _scanElapsed = 0.0f;
        UpdateScanRadius();
        GD.Print($"[{AgentName}] Dron Sky-Eye inicializado. Energía: {_currentEnergy}/{MaxEnergy}");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!double.IsFinite(delta) || delta < 0.0 || delta > float.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Delta must be finite and non-negative.");
        }

        float elapsed = (float)delta;
        if (_isScanning && !_isDepleted)
        {
            _currentEnergy = Mathf.Max(0.0f, _currentEnergy - EnergyDrainPerSecond * elapsed);
            if (_currentEnergy <= 0.0f)
            {
                _isDepleted = true;
                _isScanning = false;
                _scanElapsed = 0.0f;
                GD.PrintErr($"[{AgentName}] ¡Batería agotada! Dron apagado hasta recargar.");
                return;
            }

            _scanElapsed += elapsed;
            if (_scanElapsed >= ScanIntervalSeconds)
            {
                _scanElapsed %= ScanIntervalSeconds;
                ScanActiveLayers();
            }

            return;
        }

        _currentEnergy = Mathf.Min(MaxEnergy, _currentEnergy + EnergyRechargePerSecond * elapsed);
        if (_isDepleted && _currentEnergy >= MaxEnergy * RechargeResumeThreshold)
        {
            _isDepleted = false;
            GD.Print($"[{AgentName}] Batería recargada al 50%. Dron operativo.");
        }
    }

    public void SetRange(SkyEyeRange newRange)
    {
        if (!Enum.IsDefined(newRange))
        {
            throw new ArgumentOutOfRangeException(nameof(newRange), "Sky-Eye range must be Level1, Level2, or Level3.");
        }

        CurrentRange = newRange;
        UpdateScanRadius();
    }

    public void ToggleScanning(bool enable)
    {
        if (enable && _isDepleted)
        {
            GD.PrintErr($"[{AgentName}] No se puede escanear: batería agotada.");
            return;
        }

        _isScanning = enable;
        _scanElapsed = enable ? ScanIntervalSeconds : 0.0f;
    }

    public void EnableLayer(AnalysisLayer layer)
    {
        ValidateLayer(layer);
        if (!_activeLayers.Contains(layer))
        {
            _activeLayers.Add(layer);
        }
    }

    public void DisableLayer(AnalysisLayer layer)
    {
        ValidateLayer(layer);
        _activeLayers.Remove(layer);
    }

    public void HighlightRareLoot()
    {
        AnalyzeOnDemand(AnalysisLayer.Lootable, "RareLoot");
    }

    public void RevealWeakPoints()
    {
        AnalyzeOnDemand(AnalysisLayer.WeakPoints, "WeakPoints");
    }

    public void RevealEasterEggs()
    {
        AnalyzeOnDemand(AnalysisLayer.EasterEgg, "EasterEgg");
    }

    public void ShutdownSynapse()
    {
        _isScanning = false;
        _scanElapsed = 0.0f;
        AnalysisTargetDetected = null;
    }

    private void ValidateConfiguration()
    {
        if (!Enum.IsDefined(CurrentRange) ||
            !float.IsFinite(MaxEnergy) || MaxEnergy <= 0.0f ||
            !float.IsFinite(EnergyDrainPerSecond) || EnergyDrainPerSecond <= 0.0f ||
            !float.IsFinite(EnergyRechargePerSecond) || EnergyRechargePerSecond <= 0.0f)
        {
            throw new InvalidOperationException("Sky-Eye range and energy settings must be valid positive values.");
        }
    }

    private void UpdateScanRadius()
    {
        _scanRadius = (float)CurrentRange;
    }

    private void ScanActiveLayers()
    {
        bool detectedAnyTarget = false;
        foreach (AnalysisLayer layer in _activeLayers)
        {
            switch (layer)
            {
                case AnalysisLayer.BrokenParts:
                    detectedAnyTarget |= AnalyzeGroup(layer, "BrokenParts");
                    break;
                case AnalysisLayer.Lootable:
                    detectedAnyTarget |= AnalyzeGroup(layer, "Lootable");
                    detectedAnyTarget |= AnalyzeGroup(layer, "RareLoot");
                    break;
                case AnalysisLayer.EasterEgg:
                    detectedAnyTarget |= AnalyzeGroup(layer, "EasterEgg");
                    break;
                case AnalysisLayer.WeakPoints:
                    detectedAnyTarget |= AnalyzeGroup(layer, "WeakPoints");
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported Sky-Eye analysis layer: {layer}.");
            }
        }

        if (detectedAnyTarget)
        {
            NotifyHordeScanSuccess();
        }
    }

    private void AnalyzeOnDemand(AnalysisLayer layer, string group)
    {
        if (!_isScanning || _isDepleted)
        {
            GD.PushWarning($"[{AgentName}] Activa el escaneo para analizar objetivos.");
            return;
        }

        if (!_activeLayers.Contains(layer))
        {
            GD.PushWarning($"[{AgentName}] La capa {layer} no está habilitada.");
            return;
        }

        if (AnalyzeGroup(layer, group))
        {
            NotifyHordeScanSuccess();
        }
    }

    private bool AnalyzeGroup(AnalysisLayer layer, string group)
    {
        Vector3 scanOrigin = GetScanOrigin().GlobalPosition;
        float scanRadiusSquared = _scanRadius * _scanRadius;
        bool detectedAnyTarget = false;
        foreach (Node target in GetTree().GetNodesInGroup(group))
        {
            if (target is not Node3D target3D ||
                !GodotObject.IsInstanceValid(target3D) ||
                target3D.GlobalPosition.DistanceSquaredTo(scanOrigin) > scanRadiusSquared)
            {
                continue;
            }

            AnalysisTargetDetected?.Invoke(layer, target3D);
            detectedAnyTarget = true;
        }

        return detectedAnyTarget;
    }

    private void NotifyHordeScanSuccess()
    {
        if (GetTree().GetFirstNodeInGroup(HordeLootAndScoringSystem.HordeGroupName)
            is HordeLootAndScoringSystem lootAndScoring &&
            GodotObject.IsInstanceValid(lootAndScoring))
        {
            lootAndScoring.OnDroneScanSuccess();
        }
    }

    private Node3D GetScanOrigin()
    {
        Node? ancestor = this;
        while (ancestor is not null)
        {
            if (ancestor is Node3D spatialNode)
            {
                return spatialNode;
            }

            ancestor = ancestor.GetParent();
        }

        throw new InvalidOperationException("Sky-Eye must be a child of a Node3D to scan its surroundings.");
    }

    private static void ValidateLayer(AnalysisLayer layer)
    {
        if (!Enum.IsDefined(layer))
        {
            throw new ArgumentOutOfRangeException(nameof(layer), "Unknown Sky-Eye analysis layer.");
        }
    }
}
