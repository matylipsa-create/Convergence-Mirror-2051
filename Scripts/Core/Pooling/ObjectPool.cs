using System;
using System.Collections.Generic;
using Godot;

namespace Sinerys.Vision.Core.Pooling;

public sealed class ObjectPool<T> where T : Node
{
    private readonly Func<T> _factory;
    private readonly Action<T> _onAcquire;
    private readonly Action<T> _onRelease;
    private readonly Stack<T> _available;
    private readonly HashSet<T> _leased;
    private readonly int _maxRetained;

    public ObjectPool(
        Func<T> factory,
        Action<T> onAcquire,
        Action<T> onRelease,
        int initialCapacity = 0,
        int maxRetained = 256)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(onAcquire);
        ArgumentNullException.ThrowIfNull(onRelease);
        if (initialCapacity < 0 || maxRetained < initialCapacity)
            throw new ArgumentOutOfRangeException(nameof(maxRetained), "Pool capacity must cover its initial size.");

        _factory = factory;
        _onAcquire = onAcquire;
        _onRelease = onRelease;
        _maxRetained = maxRetained;
        _available = new Stack<T>(maxRetained);
        _leased = new HashSet<T>(maxRetained);

        for (int i = 0; i < initialCapacity; i++)
        {
            T item = CreateItem();
            _onRelease(item);
            _available.Push(item);
        }
    }

    public int ActiveCount => _leased.Count;

    public int AvailableCount => _available.Count;

    public T Acquire()
    {
        T item = _available.Count > 0 ? _available.Pop() : CreateItem();
        if (!_leased.Add(item))
            throw new InvalidOperationException("Pool attempted to lease an item that is already active.");

        _onAcquire(item);
        return item;
    }

    public bool Release(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_leased.Remove(item))
            return false;

        if (!GodotObject.IsInstanceValid(item))
            return false;

        _onRelease(item);
        if (_available.Count >= _maxRetained)
        {
            item.QueueFree();
            return true;
        }

        _available.Push(item);
        return true;
    }

    public bool Retain(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!GodotObject.IsInstanceValid(item) || _leased.Contains(item))
            return false;
        if (_available.Contains(item))
            throw new InvalidOperationException("Pool cannot retain the same item more than once.");

        _onRelease(item);
        if (_available.Count >= _maxRetained)
        {
            item.QueueFree();
            return false;
        }

        _available.Push(item);
        return true;
    }

    public void ReleaseAll()
    {
        _releaseBuffer ??= new T[4];
        if (_leased.Count > _releaseBuffer.Length)
            _releaseBuffer = new T[_leased.Count];

        _leased.CopyTo(_releaseBuffer);
        int leasedCount = _leased.Count;
        for (int i = 0; i < leasedCount; i++)
        {
            T item = _releaseBuffer[i];
            _releaseBuffer[i] = default!;
            Release(item);
        }
    }

    private T[]? _releaseBuffer;

    public void ClearAvailable()
    {
        while (_available.TryPop(out T? item))
        {
            if (GodotObject.IsInstanceValid(item))
                item.QueueFree();
        }
    }

    private T CreateItem()
    {
        T item = _factory();
        if (item is null || !GodotObject.IsInstanceValid(item))
            throw new InvalidOperationException("Object pool factory returned an invalid node.");

        return item;
    }
}
