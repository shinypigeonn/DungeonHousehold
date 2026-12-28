using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PlacementTestHotkey : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private FurniturePlacementController placementController;
    [SerializeField] private FurnitureData itemToPlace;

    [Header("Hotkeys")]
    [SerializeField] private Key startPlacementKey = Key.R;
    [SerializeField] private Key cancelPlacementKey = Key.Escape;
    [SerializeField] private bool toggleIfAlreadySelected = true;

    private void Update()
    {
        if (placementController == null)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard[cancelPlacementKey].wasPressedThisFrame)
        {
            placementController.ClearSelection();
            return;
        }

        if (!keyboard[startPlacementKey].wasPressedThisFrame)
            return;

        if (itemToPlace == null)
        {
            Debug.LogWarning("PlacementTestHotkey: assign an Item To Place in the Inspector.");
            return;
        }

        if (toggleIfAlreadySelected && placementController.SelectedFurniture == itemToPlace)
        {
            placementController.ClearSelection();
            return;
        }

        placementController.SelectFurniture(itemToPlace);
    }
}
