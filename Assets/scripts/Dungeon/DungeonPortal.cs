using UnityEngine;
using UnityEngine.SceneManagement;

public class DungeonPortal : MonoBehaviour
{
    private bool isTeleporting = false;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (isTeleporting) return;

        if (collision.CompareTag("Player"))
        {
            isTeleporting = true;

            SceneManager.LoadScene("MapaTest");
        }
    }
}