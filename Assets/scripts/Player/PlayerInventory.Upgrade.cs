using System;
using System.Collections.Generic;
using UnityEngine;

public partial class PlayerInventory
{
    private bool upgradeOperationInProgress;

    public UpgradeAttemptResult TryUpgradeEquipment(
        UpgradeDatabase upgradeDatabase,
        UpgradeStationLevel stationLevel,
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData expected)
    {
        if (!IsServer || !IsSpawned)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidPlayer
            );
        }

        if (!CanModifyInventory ||
            upgradeOperationInProgress ||
            alchemyOperationInProgress ||
            essenceOperationInProgress)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InventoryLocked
            );
        }

        if (!CraftingStationBonuses.IsValidLevel(
            (CraftingStationLevel)(int)stationLevel))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        if (upgradeDatabase == null ||
            !upgradeDatabase.IsDatabaseValid() ||
            upgradeDatabase.ItemDatabase != database)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidDatabase
            );
        }

        upgradeOperationInProgress = true;

        try
        {
            return ExecuteUpgradeTransaction(
                upgradeDatabase,
                stationLevel,
                equipped,
                slotIndex,
                expected
            );
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            return new UpgradeAttemptResult(
                UpgradeResult.InternalError
            );
        }
        finally
        {
            upgradeOperationInProgress = false;
        }
    }

    private UpgradeAttemptResult ExecuteUpgradeTransaction(
        UpgradeDatabase upgradeDatabase,
        UpgradeStationLevel stationLevel,
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData expected)
    {
        PlayerEquipment equipment =
            GetComponent<PlayerEquipment>();

        if (equipment == null ||
            !equipment.CanModifyEquipment ||
            equipment.Database != database)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InventoryLocked
            );
        }

        ItemInstance targetItem = null;

        EquipmentSlot equipmentSlot = default;

        // ==============================
        // FIND TARGET ITEM
        // ==============================

        if (equipped)
        {
            equipmentSlot = (EquipmentSlot)slotIndex;

            if (!PlayerEquipment.IsValidSlot(
                equipmentSlot))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }

            InventorySlotNetworkData current =
                equipment.GetSyncedSlot(equipmentSlot);

            if (current.UpgradeLevel >=
                ItemInstance.MaxUpgradeLevel)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.MaxUpgradeReached
                );
            }

            if (!equipment.TryPrepareEquipmentUpgrade(
                equipmentSlot,
                expected,
                out targetItem))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }
        }
        else
        {
            if (slotIndex < 0 ||
                slotIndex >= Capacity)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }

            InventorySlot targetSlot =
                inventory.GetSlot(slotIndex);

            if (targetSlot == null ||
                targetSlot.IsEmpty ||
                targetSlot.stack.amount != 1)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }

            if (!InventorySlotNetworkData
                .FromSlot(targetSlot)
                .Equals(expected))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }

            targetItem =
                CloneUpgradeItem(targetSlot.stack.item);

            if (!equipment.HasUniqueUpgradeTarget(
                targetItem,
                slotIndex))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }
        }

        // ==============================
        // VALIDATE TARGET
        // ==============================

        if (targetItem == null ||
            !targetItem.IsValid(database) ||
            !ItemInstance.IsEquipment(
                targetItem.GetData(database)))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidItem
            );
        }

        int previousLevel = targetItem.upgradeLevel;

        if (previousLevel >=
            ItemInstance.MaxUpgradeLevel)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.MaxUpgradeReached
            );
        }

        // ==============================
        // STATION LEVEL LIMIT
        // ==============================

        CraftingStationLevel craftingLevel =
            (CraftingStationLevel)(int)stationLevel;

        int stationMaximum =
            CraftingStationBonuses.GetMaxUpgradeLevel(
                craftingLevel
            );

        if (!CraftingStationBonuses.CanUpgradeItem(
            craftingLevel,
            previousLevel))
        {
            Debug.LogWarning(
                $"[Upgrade] Upgrade rejected. " +
                $"Station Lv. {(int)stationLevel}, " +
                $"maximum +{stationMaximum}, " +
                $"item +{previousLevel}."
            );

            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        // ==============================
        // FIND RECIPE
        // ==============================

        UpgradeRecipeData recipe =
            upgradeDatabase.GetRecipeForItem(
                targetItem
            );

        if (recipe == null ||
            !upgradeDatabase.IsRegisteredRecipe(recipe))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidRecipe
            );
        }

        // ==============================
        // CALCULATE CHANCES
        // ==============================

        UpgradeSettings settings =
            upgradeDatabase.Settings;

        if (settings == null)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidDatabase
            );
        }

        if (!settings.CanUpgradeAtStation(
            previousLevel,
            stationLevel))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        if (!settings.TryGetChances(
            previousLevel,
            stationLevel,
            out float successChance,
            out float failureChance,
            out float downgradeChance))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidDatabase
            );
        }

        // ==============================
        // COPY INVENTORY
        // ==============================

        int capacity = Capacity;

        ItemStack[] original =
            new ItemStack[capacity];

        ItemStack[] working =
            new ItemStack[capacity];

        InventorySlotNetworkData[] snapshots =
            new InventorySlotNetworkData[capacity];

        HashSet<string> ids =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase
            );

        for (int i = 0; i < capacity; i++)
        {
            InventorySlot slot =
                inventory.GetSlot(i);

            if (slot == null)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }

            snapshots[i] =
                InventorySlotNetworkData.FromSlot(slot);

            if (slot.IsEmpty)
                continue;

            if (!slot.stack.IsValid(database) ||
                !ids.Add(slot.stack.item.instanceId))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }

            original[i] =
                CloneUpgradeStack(slot.stack);

            working[i] =
                CloneUpgradeStack(slot.stack);
        }

        // ==============================
        // PLAN MATERIAL CONSUMPTION
        // ==============================

        UpgradeResult planning =
            UpgradeMaterialPlanner.TryPlan(
                recipe,
                settings,
                previousLevel,
                snapshots,
                out int[] consumption,
                out _
            );

        if (planning != UpgradeResult.Success)
        {
            return new UpgradeAttemptResult(planning);
        }

        if (consumption == null ||
            consumption.Length != capacity)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InternalError
            );
        }

        for (int i = 0; i < capacity; i++)
        {
            int amount = consumption[i];

            if (amount < 0)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }

            if (amount == 0)
                continue;

            if (working[i] == null ||
                working[i].amount < amount)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }

            working[i].amount -= amount;

            if (working[i].amount == 0)
                working[i] = null;
        }

        // ==============================
        // FINAL VALIDATION
        // ==============================

        if (!CanModifyInventory ||
            !equipment.CanModifyEquipment ||
            Capacity != capacity)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InventoryLocked
            );
        }

        for (int i = 0; i < capacity; i++)
        {
            InventorySlotNetworkData current =
                InventorySlotNetworkData.FromSlot(
                    inventory.GetSlot(i)
                );

            if (!current.Equals(snapshots[i]))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InventoryLocked
                );
            }

            if (working[i] != null &&
                !working[i].IsValid(database))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }
        }

        if (equipped)
        {
            if (!equipment.TryPrepareEquipmentUpgrade(
                equipmentSlot,
                expected,
                out _))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }
        }
        else
        {
            if (working[slotIndex] == null ||
                working[slotIndex].item.instanceId !=
                targetItem.instanceId)
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InvalidItem
                );
            }
        }

        // ==============================
        // SERVER SIDE RANDOM ROLL
        // ==============================

        float roll = Mathf.Min(
            UnityEngine.Random.value * 100f,
            99.99999f
        );

        int newLevel = previousLevel;

        if (successChance >= 100f ||
            roll < successChance)
        {
            newLevel++;
        }
        else if (downgradeChance > 0f &&
                 (failureChance <= 0f ||
                  roll >= 100f - downgradeChance))
        {
            newLevel--;
        }

        newLevel = Mathf.Clamp(
            newLevel,
            0,
            ItemInstance.MaxUpgradeLevel
        );

        // Additional station limit validation.

        if (newLevel > stationMaximum)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        if (!equipped)
        {
            working[slotIndex].item.upgradeLevel =
                newLevel;

            if (!working[slotIndex].IsValid(database))
            {
                return new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                );
            }
        }

        // ==============================
        // COMMIT TRANSACTION
        // ==============================

        bool equipmentChanged = false;

        try
        {
            if (equipped)
            {
                if (!equipment.SetEquipmentUpgradeLevel(
                    equipmentSlot,
                    targetItem.instanceId,
                    newLevel))
                {
                    return new UpgradeAttemptResult(
                        UpgradeResult.InternalError
                    );
                }

                equipmentChanged = true;
            }

            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    working[i];
            }

            SynchronizeInventory();

            if (equipmentChanged)
            {
                equipment.PublishEquipmentUpgrade(
                    equipmentSlot
                );
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            // Restore original inventory.

            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    original[i];
            }

            if (equipmentChanged)
            {
                equipment.SetEquipmentUpgradeLevel(
                    equipmentSlot,
                    targetItem.instanceId,
                    previousLevel
                );
            }

            try
            {
                SynchronizeInventory();

                if (equipmentChanged)
                {
                    equipment.PublishEquipmentUpgrade(
                        equipmentSlot
                    );
                }
            }
            catch (Exception rollbackException)
            {
                Debug.LogException(rollbackException);
            }

            return new UpgradeAttemptResult(
                UpgradeResult.InternalError
            );
        }

        // ==============================
        // DEBUG RESULT
        // ==============================

        string outcome;

        if (newLevel > previousLevel)
            outcome = "SUCCESS";
        else if (newLevel < previousLevel)
            outcome = "DOWNGRADE";
        else
            outcome = "FAILURE";

        Debug.Log(
            $"[Upgrade] {outcome} | " +
            $"Player {OwnerClientId} | " +
            $"Station Lv. {(int)stationLevel} | " +
            $"Max +{stationMaximum} | " +
            $"{targetItem.itemId} " +
            $"+{previousLevel} -> +{newLevel} | " +
            $"Roll: {roll:F2} | " +
            $"Success: {successChance:F1}% | " +
            $"Failure: {failureChance:F1}% | " +
            $"Downgrade: {downgradeChance:F1}%"
        );

        return new UpgradeAttemptResult(
            UpgradeResult.Success,
            targetItem.instanceId,
            previousLevel,
            newLevel,
            true
        );
    }

    private static ItemInstance CloneUpgradeItem(
        ItemInstance source)
    {
        if (source == null)
            return null;

        return new ItemInstance
        {
            instanceId = source.instanceId,

            itemId = source.itemId,

            rarity = source.rarity,

            upgradeLevel = source.upgradeLevel,

            quality = source.quality
        };
    }

    private static ItemStack CloneUpgradeStack(
        ItemStack source)
    {
        if (source == null ||
            source.item == null)
            return null;

        return new ItemStack(
            CloneUpgradeItem(source.item),
            source.amount
        );
    }
}