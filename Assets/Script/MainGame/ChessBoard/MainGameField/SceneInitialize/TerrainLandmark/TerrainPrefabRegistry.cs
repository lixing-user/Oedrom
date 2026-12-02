using System.Collections.Generic;
using UnityEngine;

public interface ITerrainPrefabRegistry
{
    void Register(Vector2Int position, TerrainPrefabView view);
    void Unregister(Vector2Int position);
    TerrainPrefabView GetViewAt(Vector2Int position);
}

public class TerrainPrefabRegistry : ITerrainPrefabRegistry
{
    private readonly Dictionary<Vector2Int, TerrainPrefabView> _views = new Dictionary<Vector2Int, TerrainPrefabView>();

    public void Register(Vector2Int position, TerrainPrefabView view)
    {
        _views[position] = view;
    }

    public void Unregister(Vector2Int position)
    {
        if (_views.ContainsKey(position))
        {
            _views.Remove(position);
        }
    }

    public TerrainPrefabView GetViewAt(Vector2Int position)
    {
        return _views.TryGetValue(position, out var view) ? view : null;
    }
}