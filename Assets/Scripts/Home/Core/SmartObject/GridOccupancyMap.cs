using System.Collections.Generic;
using UnityEngine;

public sealed class PlacedFurnitureRecord
{
    public FurnitureData Data { get; }
    public Vector3Int OriginCell { get; }
    public GameObject Instance { get; }

    public PlacedFurnitureRecord(FurnitureData data, Vector3Int originCell, GameObject instance)
    {
        Data = data;
        OriginCell = originCell;
        Instance = instance;
    }
}

public sealed class GridOccupancyMap
{
    private readonly Dictionary<Vector3Int, PlacedFurnitureRecord> _cells = new Dictionary<Vector3Int, PlacedFurnitureRecord>();
    public int OccupiedCellCount => _cells.Count;

    public bool IsCellOccupied(Vector3Int cell) => _cells.ContainsKey(cell);

    public bool CanPlace(Vector3Int originCell, Vector2Int footprintSize)
    {
        int width = Mathf.Max(1, footprintSize.x);
        int height = Mathf.Max(1, footprintSize.y);

        for (int dx = 0; dx < width; dx++)
        {
            for (int dy = 0; dy < height; dy++)
            {
                var cell = new Vector3Int(originCell.x + dx, originCell.y + dy, 0);
                if (_cells.ContainsKey(cell))
                    return false;
            }
        }

        return true;
    }

    public bool TryOccupy(PlacedFurnitureRecord record)
    {
        if (record == null || record.Data == null)
        {
            Debug.LogWarning($"GridOccupancyMap.TryOccupy skipped '{(record?.Instance != null ? record.Instance.name : "null")}' because its FurnitureData is null.");
            return false;
        }

        Vector2Int size = record.Data.SafeSize;
        if (!CanPlace(record.OriginCell, size))
            return false;

        foreach (Vector3Int cell in record.Data.GetFootprintCells(record.OriginCell))
        {
            _cells[cell] = record;
        }

        return true;
    }

    public PlacedFurnitureRecord GetAtCell(Vector3Int cell)
    {
        _cells.TryGetValue(cell, out PlacedFurnitureRecord record);
        return record;
    }

    public bool Release(PlacedFurnitureRecord record)
    {
        if (record == null || record.Data == null)
            return false;

        bool removedAny = false;
        foreach (Vector3Int cell in record.Data.GetFootprintCells(record.OriginCell))
        {
            if (_cells.TryGetValue(cell, out PlacedFurnitureRecord existing) && existing == record)
            {
                _cells.Remove(cell);
                removedAny = true;
            }
        }

        return removedAny;
    }

    public void Clear() => _cells.Clear();
}
