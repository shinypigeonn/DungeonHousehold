using UnityEngine;

namespace DungeonHousehold.Loop
{
    /// <summary>
    /// Finds the component in the scene that implements an interface. Systems use it to find each other by the agreed interface
    /// instead of by concrete class, so a part can be swapped for another implementation without touching its users.
    /// Call it from Awake / Start only (it scans the scene).
    /// </summary>
    public static class SceneServices
    {
        public static T Find<T>() where T : class
        {
            MonoBehaviour[] all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is T found) return found;
            }
            return null;
        }
    }
}
