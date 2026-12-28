using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewFurnitureData", menuName = "ScriptableObjects/Furniture Data")]
public class FurnitureData : ScriptableObject
{
    [Header("Identity")]
    public string id;
    public string displayName;
    public int cost = 100;
    public GameObject prefab;
    public Sprite sprite;
    public Vector2 spritePivotOffset = Vector2.zero;
    public int sortingOrderOffset = 0;

    [Header("Grid Footprint")]
    [Min(1)]
    public Vector2Int footprintSize = Vector2Int.one;

    public Vector2Int SafeSize => new Vector2Int(
        Mathf.Max(1, footprintSize.x),
        Mathf.Max(1, footprintSize.y)
    );

    public IEnumerable<Vector3Int> GetFootprintCells(Vector3Int originCell)
    {
        Vector2Int size = SafeSize;
        for (int dx = 0; dx < size.x; dx++)
        {
            for (int dy = 0; dy < size.y; dy++)
            {
                yield return new Vector3Int(originCell.x + dx, originCell.y + dy, 0);
            }
        }
    }
}
