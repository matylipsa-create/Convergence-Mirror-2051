using System;
using Godot;

namespace ConquerOfDarkness;

public partial class WeatherAggressionTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        WeatherSystem weather = GetNode<WeatherSystem>("/root/Weather");
        var enemy = new EnemyController { BaseAggression = 0.8f };

        CheckVisibility(weather, WeatherCondition.ClearDay, 1.0f);
        CheckVisibility(weather, WeatherCondition.Cloudy, 0.7f);
        CheckVisibility(weather, WeatherCondition.Rain, 0.5f);
        CheckVisibility(weather, WeatherCondition.Fog, 0.3f);
        CheckVisibility(weather, WeatherCondition.Storm, 0.2f);
        CheckVisibility(weather, WeatherCondition.Night, 0.1f);
        weather.SetWeather(WeatherCondition.Night, night: true, foggy: true);
        Assert(Mathf.IsEqualApprox(weather.CurrentVisibility, 0.05f), "Night + fog visibility mismatch.");

        weather.SetWeather(WeatherCondition.ClearDay);
        Assert(
            Mathf.IsEqualApprox(enemy.CalculateAggression(), 0.8f),
            "Clear-day aggression mismatch.");
        weather.SetWeather(WeatherCondition.Night);
        Assert(
            enemy.CalculateAggression() > 1.5f,
            "Low visibility did not trigger berserk aggression.");

        weather.SetWeather(WeatherCondition.ClearDay);
        GD.Print($"Weather aggression tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=9.");
        enemy.Free();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void CheckVisibility(
        WeatherSystem weather,
        WeatherCondition condition,
        float expectedVisibility)
    {
        weather.SetWeather(condition);
        Assert(
            Mathf.IsEqualApprox(weather.CurrentVisibility, expectedVisibility),
            $"{condition} visibility expected {expectedVisibility}, received {weather.CurrentVisibility}.");
    }

    private void Assert(bool condition, string message)
    {
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
