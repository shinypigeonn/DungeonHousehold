using UnityEngine;

[DisallowMultipleComponent]
public class FurnitureFootprint : MonoBehaviour
{
    [SerializeField] private FurnitureData data;

    public FurnitureData Data => data;
}
