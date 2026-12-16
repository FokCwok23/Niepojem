using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CraftingStationStatusUI : MonoBehaviour
{
    [SerializeField]
    private CraftingStationState station;

    [SerializeField]
    private TMP_Text levelText;

    [SerializeField]
    private TMP_Text statusText;

    [SerializeField]
    private TMP_Text bonusText;

    [SerializeField]
    private Button interactionButton;

    private void OnEnable()
    {
        if (station != null)
            station.OnStateChanged += Refresh;

        Refresh();
    }

    private void OnDisable()
    {
        if (station != null)
            station.OnStateChanged -= Refresh;
    }

    public void Bind(CraftingStationState target)
    {
        if (station != null)
            station.OnStateChanged -= Refresh;

        station = target;

        if (station != null && isActiveAndEnabled)
            station.OnStateChanged += Refresh;

        Refresh();
    }

    public void Refresh()
    {
        if (station == null)
        {
            if (interactionButton != null)
                interactionButton.interactable = false;

            if (statusText != null)
                statusText.text = "Station unavailable.";

            if (levelText != null)
                levelText.text = "";

            if (bonusText != null)
                bonusText.text = "";

            return;
        }

        CraftingStationAccessResult result =
            station.GetAccessResult();

        if (levelText != null)
        {
            levelText.text = station.IsBuilt
                ? $"Station Level {(int)station.Level}"
                : "Not built";
        }

        if (statusText != null)
        {
            statusText.text =
                CraftingStationAccess.GetMessage(result);

            statusText.color =
                station.CanUse
                    ? Color.green
                    : Color.yellow;
        }

        if (interactionButton != null)
            interactionButton.interactable =
                station.CanUse;

        if (bonusText != null)
        {
            bonusText.text = station.IsBuilt
                ? GetBonusDescription()
                : "";
        }
    }

    private string GetBonusDescription()
    {
        CraftingStationLevel level =
            station.Level;

        switch (station.StationType)
        {
            case CraftingStationType.UpgradeStation:

                return "Maximum upgrade: +" +
                    CraftingStationBonuses
                        .GetMaxUpgradeLevel(level);

            case CraftingStationType.EssenceExtractor:

                return "Materials per essence: " +
                    CraftingStationBonuses
                        .GetEssenceMaterialCost(level);

            case CraftingStationType.AlchemyTable:

                return "Standard potion yield: " +
                    CraftingStationBonuses
                        .GetAlchemyBaseYield(level);

            case CraftingStationType.Forge:

                float[] chances =
                    CraftingStationBonuses
                        .GetForgeBaseChances(level);

                return chances == null
                    ? ""
                    : $"Base legendary chance: {chances[4]}%";

            case CraftingStationType.ConstructionTable:

                float discount =
                    100f *
                    (1f - CraftingStationBonuses
                        .GetConstructionMultiplier(level));

                return $"Construction discount: {discount:0}%";

            default:
                return "";
        }
    }
}