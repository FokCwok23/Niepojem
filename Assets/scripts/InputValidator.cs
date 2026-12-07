using UnityEngine;
using TMPro;

public class InputValidator : MonoBehaviour
{
    public TMP_InputField codeInput; // W Inspektorze przeciągnij tu swoje pole tekstowe

    void Start()
    {
        // Maksymalna długość (255.255.255.255 to 15 znaków)
        codeInput.characterLimit = 15;
        
        // Podpinamy naszą funkcję sprawdzającą każdy wpisany znak
        codeInput.onValidateInput += ValidateIPChar;
    }

    private char ValidateIPChar(string text, int charIndex, char addedChar)
    {
        // 1. Zezwól na cyfry, ale sprawdź zakres 0-255 oraz długość sekcji
        if (char.IsDigit(addedChar))
        {
            // Symulujemy tekst po dodaniu nowej cyfry
            string futureText = text.Insert(charIndex, addedChar.ToString());
            string[] parts = futureText.Split('.');

            foreach (string part in parts)
            {
                if (part.Length == 0) continue;

                // Maksymalnie 3 cyfry między kropkami
                if (part.Length > 3)
                {
                    return '\0';
                }

                // Blokada zer wiodących (np. "01", "00" - samo "0" jest dozwolone)
                if (part.Length > 1 && part.StartsWith("0"))
                {
                    return '\0';
                }

                // Sprawdzenie realnego zakresu IP (0 - 255)
                if (int.TryParse(part, out int number))
                {
                    if (number > 255)
                    {
                        return '\0';
                    }
                }
            }

            return addedChar;
        }

        // 2. Zezwól na kropkę z ograniczeniami
        if (addedChar == '.')
        {
            // Nie pozwól na kropkę na początku ani na dwie kropki pod rząd po lewej stronie
            if (charIndex == 0 || (charIndex > 0 && text[charIndex - 1] == '.'))
            {
                return '\0';
            }

            // Nie pozwól na kropkę tuż przed inną kropką po prawej stronie
            if (charIndex < text.Length && text[charIndex] == '.')
            {
                return '\0';
            }

            // Maksymalnie 3 kropki w całym tekście
            int dotCount = 0;
            foreach (char c in text)
            {
                if (c == '.') dotCount++;
            }

            if (dotCount < 3)
            {
                return addedChar;
            }
        }

        // Każdy inny znak (litery, spacje, znaki specjalne) zostaje zablokowany
        return '\0';
    }
}