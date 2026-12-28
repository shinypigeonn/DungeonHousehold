using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;

namespace DungeonHousehold.UI
{
    // Shows the player's gold, e.g. "120 G". Use it on the inventory's gold text and on the HUD.
    public class GoldUI : MonoBehaviour
    {
        [SerializeField] private PlayerInventoryComponent player;
        [SerializeField] private TMP_Text goldText;
        [SerializeField] private string format = "{0} G";

        Wallet wallet;

        private void Start() => Bind();

        // Shows the current amount whenever the menu opens
        private void OnEnable()
        {
            if (wallet != null) Show(wallet.Gold);
        }

        private void Bind()
        {
            // Found automatically so the component can sit on a prefab
            if (goldText == null) goldText = GetComponent<TMP_Text>();
            if (player == null) player = FindAnyObjectByType<PlayerInventoryComponent>(FindObjectsInactive.Include);

            if (player == null || goldText == null)
            {
                Debug.LogWarning("GoldUI: assign Player and Gold Text", this);
                return;
            }

            wallet = player.Wallet;
            wallet.Changed += Show;
            Show(wallet.Gold);
        }

        private void OnDestroy()
        {
            if (wallet != null) wallet.Changed -= Show;
        }

        void Show(int gold) => goldText.text = string.Format(format, gold);
    }
}
