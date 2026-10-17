using System;
using ConquerOfDarkness.Core;
using Godot;

namespace Sinerys.Vision.Modes.Horde;

public static class HordeModeExtensions
{
    public static bool TryGetSpecialWaveEvent(int wave, out string eventId)
    {
        if (wave <= 0 || wave > HordeModeController.MaximumWave)
        {
            eventId = string.Empty;
            return false;
        }

        eventId = wave switch
        {
            250 => "JineteSpawn",
            1000 => "OmmniosSpawn",
            _ when wave > 0 && wave % 10 == 0 => "MiniBossSpawn",
            _ => string.Empty
        };

        return eventId.Length > 0;
    }

    public static bool TryEmitSpecialWaveEvent(
        this HordeModeController controller,
        int wave)
    {
        ArgumentNullException.ThrowIfNull(controller);

        if (!GodotObject.IsInstanceValid(controller) || !controller.IsInsideTree())
        {
            return false;
        }

        if (wave <= 0 || wave > HordeModeController.MaximumWave)
        {
            throw new ArgumentOutOfRangeException(
                nameof(wave),
                wave,
                $"Wave must be between 1 and {HordeModeController.MaximumWave}.");
        }

        if (!TryGetSpecialWaveEvent(wave, out string eventId))
        {
            return false;
        }

        EventBus? eventBus;
        try
        {
            eventBus = EventBus.Instance;
        }
        catch (InvalidOperationException)
        {
            eventBus = null;
        }

        if (eventBus is null || !GodotObject.IsInstanceValid(eventBus))
        {
            GD.PushError(
                "[HordeModeExtensions] EventBus.Instance is unavailable; " +
                $"could not emit {eventId} for wave {wave}.");
            return false;
        }

        eventBus.EmitHordeBossSpawned(wave, eventId);
        eventBus.EmitGambitExecuted(eventId);
        return true;
    }
}
