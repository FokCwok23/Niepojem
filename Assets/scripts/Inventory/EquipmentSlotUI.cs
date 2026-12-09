using UnityEngine;
using TMPro;

[RequireComponent(typeof(InventorySlotUI))]
public class EquipmentSlotUI : MonoBehaviour
{
    [Header("Equipment")]
    [SerializeField] private EquipmentSlot equipmentSlot;
    [SerializeField] private TMP_Text slotLabel;

    private InventorySlotUI slotUI;

    public EquipmentSlot SlotType => equipmentSlot;

    private void Awake()
    {
        slotUI = GetComponent<InventorySlotUI>();
    }

    public void Refresh(
        InventorySlotNetworkData data,
        ItemDatabase database)
    {
        slotUI.Refresh(data, database);

        if (slotLabel != null)
            slotLabel.gameObject.SetActive(data.IsEmpty);
    }

    public void Clear()
    {
        slotUI.Clear();

        if (slotLabel != null)
            slotLabel.gameObject.SetActive(true);
    }
}