using System;
using System.Diagnostics;

namespace Sinerys.Vision.Core.Resilience;

public enum CircuitState
{
    Closed,
    Open,
    HalfOpen
}

public sealed class CircuitBreaker
{
    private readonly object _gate = new();
    private long _openedAtTimestamp;
    private int _failureCount;
    private bool _probeInFlight;
    private int _failureThreshold = 5;
    private float _resetTimeoutSeconds = 30.0f;

    public CircuitBreaker(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Circuit breaker name cannot be empty.", nameof(name));

        Name = name;
    }

    public string Name { get; }

    public CircuitState State { get; private set; } = CircuitState.Closed;

    public int FailureThreshold
    {
        get => _failureThreshold;
        set => _failureThreshold = Math.Max(1, value);
    }

    public float ResetTimeoutSeconds
    {
        get => _resetTimeoutSeconds;
        set
        {
            if (!float.IsFinite(value) || value <= 0.0f)
                throw new ArgumentOutOfRangeException(nameof(value), "Reset timeout must be finite and positive.");

            _resetTimeoutSeconds = value;
        }
    }

    public bool CanExecute()
    {
        lock (_gate)
        {
            if (State == CircuitState.Closed)
                return true;

            if (State == CircuitState.Open)
            {
                long elapsedTicks = Stopwatch.GetTimestamp() - _openedAtTimestamp;
                double elapsedSeconds = elapsedTicks / (double)Stopwatch.Frequency;
                if (elapsedSeconds < ResetTimeoutSeconds)
                    return false;

                State = CircuitState.HalfOpen;
            }

            if (_probeInFlight)
                return false;

            _probeInFlight = true;
            return true;
        }
    }

    public void RecordSuccess()
    {
        lock (_gate)
        {
            _failureCount = 0;
            _probeInFlight = false;
            State = CircuitState.Closed;
        }
    }

    public void RecordFailure()
    {
        lock (_gate)
        {
            _probeInFlight = false;
            _failureCount++;
            if (State == CircuitState.HalfOpen || _failureCount >= FailureThreshold)
            {
                State = CircuitState.Open;
                _openedAtTimestamp = Stopwatch.GetTimestamp();
            }
        }
    }

    public bool TryExecute(Action operation, out Exception? failure)
    {
        ArgumentNullException.ThrowIfNull(operation);
        failure = null;

        if (!CanExecute())
            return false;

        try
        {
            operation();
            RecordSuccess();
            return true;
        }
        catch (Exception exception)
        {
            RecordFailure();
            failure = exception;
            return false;
        }
    }
}
