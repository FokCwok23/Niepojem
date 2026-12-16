using System;
using System.Collections.Generic;

[Serializable]
public class RecipeBookSaveData
{
    public int saveVersion = 1;

    public List<string> discoveredRecipes = new();
}