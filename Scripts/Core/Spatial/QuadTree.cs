using System;
using System.Collections.Generic;
using Godot;

namespace Sinerys.Vision.Core.Spatial;

public sealed class QuadTree<T>
{
    private readonly Node _root;

    public QuadTree(Rect2 bounds, int maxDepth = 6, int maxEntitiesPerNode = 8)
    {
        if (bounds.Size.X <= 0.0f || bounds.Size.Y <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(bounds), "Bounds must have positive dimensions.");
        if (maxDepth < 0)
            throw new ArgumentOutOfRangeException(nameof(maxDepth), "Maximum depth cannot be negative.");
        if (maxEntitiesPerNode < 1)
            throw new ArgumentOutOfRangeException(nameof(maxEntitiesPerNode), "Node capacity must be positive.");

        _root = new Node(bounds, 0, maxDepth, maxEntitiesPerNode);
    }

    public int Count { get; private set; }

    public bool Insert(Vector2 position, T value)
    {
        if (!_root.Bounds.HasPoint(position))
            return false;

        _root.Insert(new Entry(position, value));
        Count++;
        return true;
    }

    public void QueryRadius(Vector2 center, float radius, List<T> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (!float.IsFinite(radius) || radius < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(radius), "Radius must be finite and non-negative.");

        _root.QueryRadius(center, radius * radius, results);
    }

    public void Clear()
    {
        _root.Clear();
        Count = 0;
    }

    private readonly record struct Entry(Vector2 Position, T Value);

    private sealed class Node
    {
        private readonly int _depth;
        private readonly int _maxDepth;
        private readonly int _capacity;
        private readonly List<Entry> _entries = new();
        private Node[]? _children;

        public Node(Rect2 bounds, int depth, int maxDepth, int capacity)
        {
            Bounds = bounds;
            _depth = depth;
            _maxDepth = maxDepth;
            _capacity = capacity;
        }

        public Rect2 Bounds { get; }

        public void Insert(Entry entry)
        {
            if (_children is not null)
            {
                Node child = GetContainingChild(entry.Position)
                    ?? throw new InvalidOperationException("Spatial entry did not fit into any child node.");
                child.Insert(entry);
                return;
            }

            _entries.Add(entry);
            if (_entries.Count <= _capacity || _depth >= _maxDepth)
                return;

            Split();
        }

        public void QueryRadius(Vector2 center, float radiusSquared, List<T> results)
        {
            Vector2 nearestPoint = new(
                Mathf.Clamp(center.X, Bounds.Position.X, Bounds.End.X),
                Mathf.Clamp(center.Y, Bounds.Position.Y, Bounds.End.Y));
            if (nearestPoint.DistanceSquaredTo(center) > radiusSquared)
                return;

            foreach (Entry entry in _entries)
            {
                if (entry.Position.DistanceSquaredTo(center) <= radiusSquared)
                    results.Add(entry.Value);
            }

            if (_children is null)
                return;

            foreach (Node child in _children)
                child.QueryRadius(center, radiusSquared, results);
        }

        public void Clear()
        {
            _entries.Clear();
            if (_children is null)
                return;

            foreach (Node child in _children)
                child.Clear();
            _children = null;
        }

        private void Split()
        {
            Vector2 halfSize = Bounds.Size * 0.5f;
            Vector2 origin = Bounds.Position;
            _children =
            [
                new Node(new Rect2(origin, halfSize), _depth + 1, _maxDepth, _capacity),
                new Node(new Rect2(origin + new Vector2(halfSize.X, 0.0f), halfSize), _depth + 1, _maxDepth, _capacity),
                new Node(new Rect2(origin + new Vector2(0.0f, halfSize.Y), halfSize), _depth + 1, _maxDepth, _capacity),
                new Node(new Rect2(origin + halfSize, halfSize), _depth + 1, _maxDepth, _capacity)
            ];

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                Node child = GetContainingChild(entry.Position)
                    ?? throw new InvalidOperationException("Spatial entry did not fit into any child node.");

                _entries.RemoveAt(i);
                child.Insert(entry);
            }
        }

        private Node? GetContainingChild(Vector2 position)
        {
            if (_children is null)
                return null;

            foreach (Node child in _children)
            {
                if (child.Bounds.HasPoint(position))
                    return child;
            }

            return null;
        }
    }
}
