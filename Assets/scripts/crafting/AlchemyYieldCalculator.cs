public static class AlchemyYieldCalculator
{
    public static int GetQualityPercent(int quality)
    {
        switch (quality)
        {
            case 0: return 100;
            case 1: return 125;
            case 2: return 150;
            case 3: return 200;
            default: return 0;
        }
    }

    public static int CalculateResult(
        int baseAmount,
        int[] consumedByQuality)
    {
        if (baseAmount <= 0 ||
            consumedByQuality == null ||
            consumedByQuality.Length != 4)
            return 0;

        long totalMaterials = 0;
        long weightedPercent = 0;

        for (int i = 0; i < 4; i++)
        {
            if (consumedByQuality[i] < 0)
                return 0;

            totalMaterials += consumedByQuality[i];

            weightedPercent +=
                (long)consumedByQuality[i] *
                GetQualityPercent(i);
        }

        if (totalMaterials <= 0)
            return 0;

        long result =
            (long)baseAmount * weightedPercent /
            (totalMaterials * 100L);

        if (result > int.MaxValue)
            return 0;

        return (int)result;
    }
}