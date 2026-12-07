public static class GameSession
{
    public static GameMode SelectedMode
    {
        get;
        private set;
    } = GameMode.None;

    public static CharacterData SelectedCharacter
    {
        get;
        private set;
    }

    public static void SelectMode(GameMode mode)
    {
        SelectedMode = mode;
        SelectedCharacter = null;
    }

    public static void SelectCharacter(
        CharacterData character)
    {
        SelectedCharacter = character;
    }

    public static void ClearCharacter()
    {
        SelectedCharacter = null;
    }

    public static void ResetSession()
    {
        SelectedMode = GameMode.None;
        SelectedCharacter = null;
    }
}