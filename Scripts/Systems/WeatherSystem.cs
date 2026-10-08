using Godot;

namespace ConquerOfDarkness;

public enum WeatherCondition
{
    ClearDay,
    Cloudy,
    Rain,
    Fog,
    Storm,
    Night
}

public partial class WeatherSystem : Node
{
    public static WeatherSystem? Instance { get; private set; }

    public WeatherCondition CurrentWeather { get; private set; } = WeatherCondition.ClearDay;

    public bool IsNight { get; private set; }

    public bool IsFoggy { get; private set; }

    public float CurrentVisibility { get; private set; } = 1.0f;

    [Signal]
    public delegate void VisibilityChangedEventHandler(float visibility);

    [Signal]
    public delegate void WeatherChangedEventHandler(int condition);

    public override void _Ready()
    {
        if (Instance is not null && Instance != this)
            throw new System.InvalidOperationException("Only one WeatherSystem may be active.");

        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public void SetWeather(WeatherCondition weather, bool night = false, bool foggy = false)
    {
        if (!System.Enum.IsDefined(weather))
            throw new System.ArgumentOutOfRangeException(nameof(weather));

        bool weatherChanged = CurrentWeather != weather ||
            IsNight != (night || weather == WeatherCondition.Night) ||
            IsFoggy != (foggy || weather == WeatherCondition.Fog);
        CurrentWeather = weather;
        IsNight = night || weather == WeatherCondition.Night;
        IsFoggy = foggy || weather == WeatherCondition.Fog;
        if (weatherChanged)
            EmitSignal(SignalName.WeatherChanged, (int)CurrentWeather);
        float visibility = weather switch
        {
            WeatherCondition.Cloudy => 0.7f,
            WeatherCondition.Rain => 0.5f,
            WeatherCondition.Fog => 0.3f,
            WeatherCondition.Storm => 0.2f,
            WeatherCondition.Night => 0.1f,
            _ => 1.0f
        };

        if (IsNight && IsFoggy)
            visibility = 0.05f;
        else if (IsNight)
            visibility = Mathf.Min(visibility, 0.1f);
        else if (IsFoggy)
            visibility = Mathf.Min(visibility, 0.3f);

        if (Mathf.IsEqualApprox(CurrentVisibility, visibility))
            return;

        CurrentVisibility = visibility;
        EmitSignal(SignalName.VisibilityChanged, CurrentVisibility);
    }
}
