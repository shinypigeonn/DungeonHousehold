using UnityEngine;
using System;
using System.Collections.Generic;

public sealed class PlacementGhostView : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private SpriteRenderer cellIndicatorPrefab;
    [SerializeField] private Color validSpriteTint = new Color(0.25f, 0.85f, 0.55f, 0.65f);
    [SerializeField] private Color invalidSpriteTint = new Color(0.95f, 0.25f, 0.25f, 0.65f);
    [SerializeField] private Color validCellColor = new Color(0.02f, 0.59f, 0.41f, 0.32f);
    [SerializeField] private Color blockedCellColor = new Color(0.86f, 0.15f, 0.15f, 0.48f);
    [SerializeField, Range(4f, 40f)] private float smoothSpeed = 18f;
    private readonly List<SpriteRenderer> _indicatorPool = new();
    private bool _hasInitialPosition;

    public void Show(FurnitureData data, Vector3 initialWorldPos)
    {
        if (data == null)
        {
            Hide();
            return;
        }

        gameObject.SetActive(true);
        if (spriteRenderer != null)
        {
            spriteRenderer.sprite = data.sprite;
            spriteRenderer.transform.localPosition = data.spritePivotOffset;
        }
        if (spriteRenderer != null)
            spriteRenderer.sortingOrder = 150;

        if (!_hasInitialPosition)
        {
            transform.position = initialWorldPos;
            _hasInitialPosition = true;
        }
    }

    public void UpdateVisual(
        Vector3 targetWorldPos,
        Vector3Int originCell,
        Vector2Int footprintSize,
        Vector3 cellSize,
        bool isValidPlacement,
        Func<Vector3Int, bool> isCellBlocked)
    {
        float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, targetWorldPos, t);

        if (spriteRenderer != null)
        {
            spriteRenderer.color = isValidPlacement ? validSpriteTint : invalidSpriteTint;
        }

        UpdateFootprintIndicators(originCell, footprintSize, cellSize, isCellBlocked);
    }

    public void SnapImmediately(Vector3 targetWorldPos)
    {
        transform.position = targetWorldPos;
        _hasInitialPosition = true;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
        _hasInitialPosition = false;
        foreach (SpriteRenderer indicator in _indicatorPool)
        {
            if (indicator != null)
                indicator.gameObject.SetActive(false);
        }
    }

    private void UpdateFootprintIndicators(
        Vector3Int originCell,
        Vector2Int footprintSize,
        Vector3 cellSize,
        Func<Vector3Int, bool> isCellBlocked)
    {
        if (cellIndicatorPrefab == null)
            return;

        int requiredCount = Mathf.Max(1, footprintSize.x) * Mathf.Max(1, footprintSize.y);
        while (_indicatorPool.Count < requiredCount)
        {
            SpriteRenderer clone = Instantiate(cellIndicatorPrefab, transform);
            clone.sortingOrder = 140;
            _indicatorPool.Add(clone);
        }

        int index = 0;
        for (int dx = 0; dx < footprintSize.x; dx++)
        {
            for (int dy = 0; dy < footprintSize.y; dy++)
            {
                SpriteRenderer indicator = _indicatorPool[index++];
                var cell = new Vector3Int(originCell.x + dx, originCell.y + dy, 0);
                bool blocked = isCellBlocked != null && isCellBlocked(cell);

                indicator.gameObject.SetActive(true);
                indicator.transform.localPosition = new Vector3(dx * cellSize.x, dy * cellSize.y, 0f);
                indicator.transform.localScale = new Vector3(cellSize.x, cellSize.y, 1f);
                indicator.color = blocked ? blockedCellColor : validCellColor;
            }
        }

        for (int i = index; i < _indicatorPool.Count; i++)
        {
            _indicatorPool[i].gameObject.SetActive(false);
        }
    }
}

