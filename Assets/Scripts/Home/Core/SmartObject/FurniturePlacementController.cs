using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

public sealed class FurniturePlacementController : MonoBehaviour
{
    [SerializeField] private Grid grid;
    [SerializeField] private Tilemap blockedTilemap;
    [SerializeField] private Camera worldCamera;
    [SerializeField] private Transform furnitureParent;
    [SerializeField] private PlacementGhostView ghostView;

    [SerializeField] private FurnitureData startingFurniture;
    [SerializeField] private string furnitureSortingLayer = "Furniture";
    [SerializeField] private bool placeOnLeftClick = true;

    [SerializeField] private Vector2 placementOffset = new Vector2(0f, 0f);
    [SerializeField] private bool registerExistingOnStart = true;
    [SerializeField] private bool snapExistingToGrid = false;

    [SerializeField] private bool showPlaceableTilesDebug = true;
    [SerializeField] private Color debugPlaceableTileColor = new Color(0.06f, 0.73f, 0.51f, 0.28f);
    [SerializeField] private Color debugBlockedTileColor = new Color(0.86f, 0.15f, 0.15f, 0.28f);

    private GridOccupancyMap _occupancy;
    private FurnitureData _selectedFurniture;
    private Vector3Int _currentOriginCell;
    private bool _isCurrentValid;

    public FurnitureData SelectedFurniture => _selectedFurniture;
    public bool PlaceOnLeftClick
    {
        get => placeOnLeftClick;
        set => placeOnLeftClick = value;
    }

    public event Action<PlacedFurnitureRecord> OnFurniturePlaced;
    public event Action<PlacedFurnitureRecord> OnFurnitureRemoved;
    public event Action<Vector3Int> OnPlacementBlocked;

    private void Awake()
    {
        if (worldCamera == null)
            worldCamera = Camera.main;

        _occupancy = new GridOccupancyMap();

        if (registerExistingOnStart)
            RegisterExistingFurniture();

        if (startingFurniture != null)
            SelectFurniture(startingFurniture);
    }

    private void Update()
    {
        if (!TryGetMouseWorldPosition(out Vector3 mouseWorld))
            return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            TryRemoveAtCell(WorldToGridCell(mouseWorld));
            return;
        }

        if (_selectedFurniture == null)
            return;

        _currentOriginCell = ComputeOriginCell(mouseWorld);
        _isCurrentValid = CanPlaceFurniture(_currentOriginCell, _selectedFurniture.SafeSize);

        Vector3 targetWorld = GetCellOriginWorld(_currentOriginCell);
        if (ghostView != null)
        {
            ghostView.UpdateVisual(
                targetWorld,
                _currentOriginCell,
                _selectedFurniture.SafeSize,
                grid.cellSize,
                _isCurrentValid,
                IsCellBlocked
            );
        }

        if (placeOnLeftClick && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            TryPlaceSelected();
        }
    }

    public void SelectFurniture(FurnitureData data)
    {
        _selectedFurniture = data;

        if (_selectedFurniture == null)
        {
            if (ghostView != null)
                ghostView.Hide();
            return;
        }

        if (TryGetMouseWorldPosition(out Vector3 mouseWorld))
        {
            _currentOriginCell = ComputeOriginCell(mouseWorld);
            Vector3 startWorld = GetCellOriginWorld(_currentOriginCell);
            if (ghostView != null)
            {
                ghostView.Show(_selectedFurniture, startWorld);
                ghostView.SnapImmediately(startWorld);
            }
        }
        else if (ghostView != null)
        {
            ghostView.Show(_selectedFurniture, Vector3.zero);
        }
    }

    public void ClearSelection() => SelectFurniture(null);

    public bool TryPlaceSelected()
    {
        if (_selectedFurniture == null)
            return false;

        if (!CanPlaceFurniture(_currentOriginCell, _selectedFurniture.SafeSize))
        {
            OnPlacementBlocked?.Invoke(_currentOriginCell);
            return false;
        }

        return PlaceFurniture(_selectedFurniture, _currentOriginCell);
    }

    public bool PlaceFurniture(FurnitureData data, Vector3Int originCell)
    {
        if (data == null || !CanPlaceFurniture(originCell, data.SafeSize))
            return false;

        if (data.prefab == null)
        {
            Debug.LogError($"FurnitureData '{data.displayName}' is missing a prefab reference.");
            return false;
        }

        Vector3 worldPos = GetCellOriginWorld(originCell);
        Transform parent = furnitureParent != null ? furnitureParent : transform;
        GameObject go = Instantiate(data.prefab, worldPos, Quaternion.identity, parent);
        go.name = $"{data.displayName}_{originCell.x}_{originCell.y}";

        ApplySortingToPrefab(go, data, worldPos);

        var record = new PlacedFurnitureRecord(data, originCell, go);
        if (!_occupancy.TryOccupy(record))
        {
            Destroy(go);
            return false;
        }

        OnFurniturePlaced?.Invoke(record);
        return true;
    }

    public void RegisterExistingFurniture()
    {
        if (_occupancy == null)
            return;

        Transform container = furnitureParent != null ? furnitureParent : transform;
        if (container == null)
            return;

        FurnitureFootprint[] existingItems = container.GetComponentsInChildren<FurnitureFootprint>(false);
        foreach (FurnitureFootprint item in existingItems)
        {
            if (item == null)
                continue;

            if (item.Data == null)
            {
                Debug.LogWarning($"FurnitureFootprint on '{item.name}' has no FurnitureData assigned and was skipped during startup scan.");
                continue;
            }

            Vector3Int originCell = WorldToGridCell(item.transform.position + new Vector3(0.01f, 0.01f, 0f));

            var record = new PlacedFurnitureRecord(item.Data, originCell, item.gameObject);
            if (!_occupancy.TryOccupy(record))
            {
                Debug.LogWarning($"Could not register pre-placed furniture '{item.name}' at {originCell} (overlapping or out of bounds).");
                continue;
            }

            if (snapExistingToGrid)
            {
                Vector3 snappedWorld = GetCellOriginWorld(originCell);
                item.transform.position = snappedWorld;
                ApplySortingToPrefab(item.gameObject, item.Data, snappedWorld);
            }
            else
            {
                ApplySortingToPrefab(item.gameObject, item.Data, item.transform.position);
            }
        }
    }

    public bool TryGetFurnitureAtCell(Vector3Int cell, out GameObject furniture)
    {
        cell.z = 0;
        PlacedFurnitureRecord record = _occupancy.GetAtCell(cell);
        if (record != null && record.Instance != null)
        {
            furniture = record.Instance;
            return true;
        }

        furniture = null;
        return false;
    }

    public bool TryRemoveAtCell(Vector3Int cell)
    {
        cell.z = 0;
        PlacedFurnitureRecord record = _occupancy.GetAtCell(cell);
        if (record == null)
            return false;

        _occupancy.Release(record);
        if (record.Instance != null)
            Destroy(record.Instance);

        OnFurnitureRemoved?.Invoke(record);
        return true;
    }

    public bool CanPlaceFurniture(Vector3Int originCell, Vector2Int size)
    {
        if (!_occupancy.CanPlace(originCell, size))
            return false;

        for (int dx = 0; dx < size.x; dx++)
        {
            for (int dy = 0; dy < size.y; dy++)
            {
                var cell = new Vector3Int(originCell.x + dx, originCell.y + dy, 0);
                if (IsCellBlocked(cell))
                    return false;
            }
        }

        return true;
    }

    private void ApplySortingToPrefab(GameObject instance, FurnitureData data, Vector3 worldPos)
    {
        SpriteRenderer[] renderers = instance.GetComponentsInChildren<SpriteRenderer>();
        if (renderers.Length == 0)
            return;

        int baseOrder = 100 - Mathf.RoundToInt(worldPos.y * 16) + data.sortingOrderOffset;
        foreach (SpriteRenderer sr in renderers)
        {
            sr.sortingLayerName = furnitureSortingLayer;
            sr.sortingOrder = baseOrder + sr.sortingOrder;
        }
    }

    private bool IsCellBlocked(Vector3Int cell)
    {
        if (blockedTilemap != null && blockedTilemap.HasTile(cell))
            return true;

        return _occupancy.IsCellOccupied(cell);
    }

    private Vector3Int ComputeOriginCell(Vector3 worldPos)
    {
        Vector3Int pointerCell = WorldToGridCell(worldPos);
        Vector2Int size = _selectedFurniture.SafeSize;
        return new Vector3Int(
            pointerCell.x - (size.x - 1) / 2,
            pointerCell.y - (size.y - 1) / 2,
            0
        );
    }

    private Vector3 GetCellOriginWorld(Vector3Int cell)
    {
        return grid.CellToWorld(cell) + (Vector3)placementOffset;
    }

    private Vector3Int WorldToGridCell(Vector3 worldPos)
    {
        return grid.WorldToCell(worldPos - (Vector3)placementOffset);
    }

    private bool TryGetMouseWorldPosition(out Vector3 worldPos)
    {
        worldPos = Vector3.zero;
        if (worldCamera == null || grid == null)
            return false;

        if (Mouse.current == null)
            return false;

        Vector2 screenPos = Mouse.current.position.ReadValue();
        worldPos = worldCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -worldCamera.transform.position.z));
        worldPos.z = 0f;
        return true;
    }

    public void SetShowPlaceableTilesDebug(bool enabled) => showPlaceableTilesDebug = enabled;

    private void OnDrawGizmos()
    {
        if (!showPlaceableTilesDebug || grid == null)
            return;

        Vector3 cs = grid.cellSize;
        BoundsInt bounds = blockedTilemap != null && blockedTilemap.cellBounds.size.x > 0
            ? blockedTilemap.cellBounds
            : new BoundsInt(0, 0, 0, 12, 9, 1);

        for (int x = bounds.xMin; x < bounds.xMax; x++)
        {
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                bool blockedByWall = blockedTilemap != null && blockedTilemap.HasTile(cell);
                bool occupied = _occupancy != null && _occupancy.IsCellOccupied(cell);
                bool isBlocked = blockedByWall || occupied;

                Vector3 center = GetCellOriginWorld(cell) + new Vector3(cs.x * 0.5f, cs.y * 0.5f, 0f);
                Vector3 fillSize = new Vector3(cs.x * 0.92f, cs.y * 0.92f, 0.01f);

                Gizmos.color = isBlocked ? debugBlockedTileColor : debugPlaceableTileColor;
                Gizmos.DrawCube(center, fillSize);
                Gizmos.DrawWireCube(center, fillSize);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (grid == null)
            return;

        Vector3 cs = grid.cellSize;
        Gizmos.color = new Color(0.15f, 0.39f, 0.92f, 0.35f);

        int minX = 0;
        int minY = 0;
        int w = 12;
        int h = 9;

        for (int x = 0; x <= w; x++)
        {
            Vector3 from = GetCellOriginWorld(new Vector3Int(minX + x, minY, 0));
            Vector3 to = from + new Vector3(0f, h * cs.y, 0f);
            Gizmos.DrawLine(from, to);
        }

        for (int y = 0; y <= h; y++)
        {
            Vector3 from = GetCellOriginWorld(new Vector3Int(minX, minY + y, 0));
            Vector3 to = from + new Vector3(w * cs.x, 0f, 0f);
            Gizmos.DrawLine(from, to);
        }

        if (_selectedFurniture != null)
        {
            Gizmos.color = _isCurrentValid ? new Color(0.02f, 0.59f, 0.41f, 0.65f) : new Color(0.86f, 0.15f, 0.15f, 0.65f);
            Vector3 originWorld = GetCellOriginWorld(_currentOriginCell);
            Vector2Int size = _selectedFurniture.SafeSize;
            Vector3 boxSize = new Vector3(size.x * cs.x, size.y * cs.y, 0.05f);
            Gizmos.DrawWireCube(originWorld + boxSize * 0.5f, boxSize);
        }
    }
}
