
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public class MainMenu : MonoBehaviour
{
    [SerializeField] GameObject menu1;
    [SerializeField] GameObject menu2;
    [SerializeField] TMP_InputField codeInput;
    private int code;

    public void PlayGame()
    {
        SceneManager.LoadScene("MapaHUB");
    }

    public void MultiPlayer()
    {
        menu1.SetActive(false);
        menu2.SetActive(true);
    }

    public void Host()
    {

    }

    public void Join()
    {
        if (codeInput.text.Length == 5)
        {
            code = int.Parse(codeInput.text);
            Debug.Log(code);
        }
        else {
            Debug.Log("Kod musi być 5-cio cyfrowy");
        }
    }
    
    public void Back(){
        menu1.SetActive(true);
        menu2.SetActive(false);
    }

    public void QuitGame()
    {
        Application.Quit();
        Debug.Log("Game closed");
    }
}
