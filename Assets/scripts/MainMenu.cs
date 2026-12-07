
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public class MainMenu : MonoBehaviour
{
    [SerializeField] GameObject menu1;
    [SerializeField] GameObject menu2;
    [SerializeField] TMP_InputField ipInput;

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
        ip = ipInput.text;
        Debug.Log(ip);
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
