using System;

[Serializable]
public struct UpgradeAttemptResult
{
    public UpgradeResult result;

    public string instanceId;

    public int previousLevel;

    public int currentLevel;

    public bool materialsConsumed;

    public bool IsSuccessful =>
        materialsConsumed &&
        currentLevel > previousLevel;

    public bool IsDowngraded =>
        materialsConsumed &&
        currentLevel < previousLevel;

    public bool IsUnchanged =>
        materialsConsumed &&
        currentLevel == previousLevel;

    public UpgradeAttemptResult(
        UpgradeResult result)
    {
        this.result = result;

        instanceId = string.Empty;

        previousLevel = 0;

        currentLevel = 0;

        materialsConsumed = false;
    }

    public UpgradeAttemptResult(
        UpgradeResult result,
        string instanceId,
        int previousLevel,
        int currentLevel,
        bool materialsConsumed)
    {
        this.result = result;

        this.instanceId = instanceId;

        this.previousLevel = previousLevel;

        this.currentLevel = currentLevel;

        this.materialsConsumed = materialsConsumed;
    }
}