using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.World;

public partial class RegionalMutatorRegistry : Node
{
    public struct RegionProfile
    {
        public string RegionName { get; set; }
        public string RealWorldLocation { get; set; }
        public float HorizonDistortionFactor { get; set; }
        public string AmbientTrack { get; set; }
    }

    private readonly Dictionary<string, RegionProfile> _regions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["region_argentina_pampa"] = new RegionProfile
        {
            RegionName = "La Pampa Mutada",
            RealWorldLocation = "Argentina - Pampas",
            HorizonDistortionFactor = 1.4f,
            AmbientTrack = "industrial_metal_pampa"
        },
        ["region_brazil_coast"] = new RegionProfile
        {
            RegionName = "Bahía de Río Fracturada",
            RealWorldLocation = "Brazil - Coastal Zone",
            HorizonDistortionFactor = 1.8f,
            AmbientTrack = "horror_synth_coast"
        },
        ["region_egypt_giza"] = new RegionProfile
        {
            RegionName = "Meseta de Giza Ionizada",
            RealWorldLocation = "Egypt - Giza",
            HorizonDistortionFactor = 2.2f,
            AmbientTrack = "heavy_industrial_giza"
        }
    };

    public IReadOnlyDictionary<string, RegionProfile> Regions => _regions;

    public RegionProfile GetRegionProfile(string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId))
        {
            return _regions["region_argentina_pampa"];
        }

        return _regions.TryGetValue(regionId, out RegionProfile profile)
            ? profile
            : _regions["region_argentina_pampa"];
    }

    public bool TryGetRegionProfile(string regionId, out RegionProfile profile)
    {
        if (string.IsNullOrWhiteSpace(regionId))
        {
            profile = _regions["region_argentina_pampa"];
            return true;
        }

        return _regions.TryGetValue(regionId, out profile);
    }

    public void RegisterRegion(string regionId, RegionProfile profile)
    {
        if (string.IsNullOrWhiteSpace(regionId))
        {
            return;
        }

        _regions[regionId] = profile;
    }
}
