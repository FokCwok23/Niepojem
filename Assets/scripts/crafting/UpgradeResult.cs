public enum UpgradeResult
{
    Success = 0,
    Failure = 1,
    Downgrade = 2,
    InvalidPlayer = 3,
    InvalidStation = 4,
    InvalidItem = 5,
    InvalidDatabase = 6,
    InvalidRecipe = 7,
    MaxUpgradeReached = 8,
    NotEnoughMaterials = 9,
    InventoryLocked = 10,
    ItemChanged = 11,
    InternalError = 12
}