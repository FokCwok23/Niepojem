using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(HUBStructure))]
public class HUBStructureVisualController : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private HUBStructure structure;

    [Header("Scene Visuals")]
    [SerializeField]
    private GameObject ruinsVisual;

    [SerializeField]
    private GameObject level0Visual;

    [SerializeField]
    private GameObject level1Visual;

    [SerializeField]
    private GameObject level2Visual;

    [SerializeField]
    private GameObject level3Visual;

    [Header("ScriptableObject Visuals")]
    [SerializeField]
    private bool useDataVisuals;

    [SerializeField]
    private Transform visualRoot;

    [SerializeField]
    private SpriteRenderer spriteRenderer;

    [Header("NPC")]
    [SerializeField]
    private GameObject npcVisual;

    private GameObject spawnedVisual;

    private HUBStructureLevel displayedLevel;

    private bool hasDisplayedLevel;

    private void Awake()
    {
        if (structure == null)
        {
            structure = GetComponent<HUBStructure>();
        }
    }

    private void OnEnable()
    {
        if (structure == null)
        {
            structure = GetComponent<HUBStructure>();
        }

        if (structure != null)
        {
            structure.OnStructureChanged += RefreshVisuals;
        }

        hasDisplayedLevel = false;

        RefreshVisuals();
    }

    private void OnDisable()
    {
        if (structure != null)
        {
            structure.OnStructureChanged -= RefreshVisuals;
        }
    }

    private void OnDestroy()
    {
        ClearSpawnedVisual();
    }

    public void RefreshVisuals()
    {
        if (structure == null ||
            structure.State == null)
            return;

        HUBStructureLevel currentLevel =
            structure.VisualLevel;

        if (!hasDisplayedLevel ||
            displayedLevel != currentLevel)
        {
            displayedLevel = currentLevel;

            hasDisplayedLevel = true;

            if (useDataVisuals)
            {
                DisableSceneVisuals();

                ApplyDataVisual(currentLevel);
            }
            else
            {
                ClearSpawnedVisual();

                if (spriteRenderer != null)
                {
                    spriteRenderer.enabled = false;
                }

                ApplySceneVisual(currentLevel);
            }
        }

        RefreshNPC();
    }

    private void ApplySceneVisual(
        HUBStructureLevel currentLevel)
    {
        SetVisualActive(
            ruinsVisual,
            currentLevel == HUBStructureLevel.Ruins
        );

        SetVisualActive(
            level0Visual,
            currentLevel == HUBStructureLevel.Level0
        );

        SetVisualActive(
            level1Visual,
            currentLevel == HUBStructureLevel.Level1
        );

        SetVisualActive(
            level2Visual,
            currentLevel == HUBStructureLevel.Level2
        );

        SetVisualActive(
            level3Visual,
            currentLevel == HUBStructureLevel.Level3
        );
    }

    private void DisableSceneVisuals()
    {
        SetVisualActive(ruinsVisual, false);
        SetVisualActive(level0Visual, false);
        SetVisualActive(level1Visual, false);
        SetVisualActive(level2Visual, false);
        SetVisualActive(level3Visual, false);
    }

    private void ApplyDataVisual(
        HUBStructureLevel currentLevel)
    {
        ClearSpawnedVisual();

        if (spriteRenderer != null)
        {
            spriteRenderer.sprite = null;
            spriteRenderer.enabled = false;
        }

        if (structure.Data == null)
            return;

        HUBStructureVisualData visual =
            structure.Data.GetVisual(currentLevel);

        if (visual == null || !visual.IsValid())
            return;

        if (visual.visualPrefab != null)
        {
            if (visualRoot == null ||
                visualRoot == transform ||
                !visualRoot.IsChildOf(transform))
            {
                Debug.LogError(
                    $"[{name}] Assign a child Visual Root."
                );

                return;
            }

            spawnedVisual = Instantiate(
                visual.visualPrefab,
                visualRoot
            );

            spawnedVisual.transform.localPosition =
                visual.localPosition;

            spawnedVisual.transform.localRotation =
                Quaternion.Euler(visual.localRotation);

            spawnedVisual.transform.localScale =
                visual.localScale;

            return;
        }

        if (visual.sprite != null &&
            spriteRenderer != null)
        {
            if (spriteRenderer.transform == transform ||
                !spriteRenderer.transform.IsChildOf(transform))
            {
                Debug.LogError(
                    $"[{name}] SpriteRenderer must be " +
                    "on a child object."
                );

                return;
            }

            spriteRenderer.sprite = visual.sprite;

            spriteRenderer.transform.localPosition =
                visual.localPosition;

            spriteRenderer.transform.localRotation =
                Quaternion.Euler(visual.localRotation);

            spriteRenderer.transform.localScale =
                visual.localScale;

            spriteRenderer.enabled = true;
        }
    }

    private void ClearSpawnedVisual()
    {
        if (spawnedVisual == null)
            return;

        spawnedVisual.SetActive(false);

        Destroy(spawnedVisual);

        spawnedVisual = null;
    }

    private void RefreshNPC()
    {
        bool showNPC =
            structure.IsBuilt &&
            structure.NPCUnlocked;

        SetVisualActive(npcVisual, showNPC);
    }

    private void SetVisualActive(
        GameObject target,
        bool active)
    {
        if (target == null)
            return;

        if (target == gameObject ||
            !target.transform.IsChildOf(transform))
        {
            Debug.LogError(
                $"[{name}] Visual must be a child object.",
                this
            );

            return;
        }

        if (target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}