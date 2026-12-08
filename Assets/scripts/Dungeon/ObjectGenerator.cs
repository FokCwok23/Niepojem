using System.Collections;
using UnityEngine;
using Unity.Netcode; // Obsługa sieci w Unity Netcode for GameObjects

/// <summary>
/// Losowo spawnuje wskazany prefab sieciowy w miejscu działania tego generatora
/// po uruchomieniu sieci oraz zakończeniu generowania mapy. Działa wyłącznie po stronie serwera.
/// </summary>
public class ObjectGenerator : MonoBehaviour
{
    [Header("Ustawienia spawnowania")]
    [Tooltip("Lista prefabów obiektów (muszą posiadać komponent NetworkObject), z których losowany jest obiekt do spawn-u.")]
    [SerializeField] private GameObject[] objects;

    [Tooltip("Szansa na zespawnowanie obiektu w procentach (0% - brak, 100% - zawsze).")]
    [SerializeField, Range(0f, 100f)]
    private float spawnChance = 75f;

    [SerializeField] private LayerMask groundLayer;
    [SerializeField] private Vector3 checkSize = new Vector3(1f, 1f, 1f);

    /// <summary>
    /// Korutyna uruchamiana na starcie obiektu. Czeka na gotowość sieci i mapy,
    /// wykonuje losowanie oraz spawnuje wybrany prefab na serwerze.
    /// </summary>
    private IEnumerator Start()
    {
        // Czekaj, aż NetworkManager będzie dostępny i aktywnie nasłuchuje (serwer/host/klient)
        while (NetworkManager.Singleton == null ||
               !NetworkManager.Singleton.IsListening)
        {
            // Poczekaj do następnej klatki
            yield return null;
        }

        // Tylko serwer (lub host) ma prawo spawnować obiekty sieciowe - klienci kończą korutynę
        if (!NetworkManager.Singleton.IsServer)
            yield break;

        Debug.Log("[ObjectGenerator] Generator uruchomiony: "
                  + gameObject.name);
                  

        // Czekaj, aż RoomManager ukończy generowanie pokoju/mapy
        while (RoomManager.Instance == null ||
               !RoomManager.Instance.GenerationComplete)
        {
            yield return null;
        }

        yield return new WaitForFixedUpdate();

        Debug.Log("[ObjectGenerator] Mapa gotowa!");

        bool isBlockedByGround = Physics.CheckBox(
            transform.position,
            checkSize / 2f,
            transform.rotation,
            groundLayer
        );

        if (!isBlockedByGround){
            yield break;
        }

        // Walidacja: sprawdź, czy tablica prefabów nie jest pusta
        if (objects == null || objects.Length == 0)
        {
            Debug.LogError("[ObjectGenerator] Pusta lista Objects!", this);
            yield break;
        }

        // Losowanie szansy na spawn: Random.value zwraca wartość z zakresu [0.0, 1.0],
        // więc po pomnożeniu przez 100f mamy przedział [0.0, 100.0].
        // Jeśli wylosowana liczba jest większa lub równa spawnChance, przerywamy spawnowanie.
        if (Random.value * 100f >= spawnChance)
        {
            Debug.Log("[ObjectGenerator] Nie wylosowano obiektu.");
            yield break;
        }

        // Losuj losowy indeks z tablicy objects (górna granica w Random.Range(int, int) jest wyłączna)
        GameObject prefab = objects[Random.Range(0, objects.Length)];

        // Walidacja: upewnij się, że wylosowany slot w tablicy nie jest pusty (null)
        if (prefab == null)
        {
            Debug.LogError("[ObjectGenerator] Brak prefabu!", this);
            yield break;
        }

        // Walidacja: obiekt spawnowany przez Netcode musi posiadać komponent NetworkObject
        if (!prefab.TryGetComponent<NetworkObject>(out _))
        {
            Debug.LogError("[ObjectGenerator] Brak NetworkObject: "
                           + prefab.name);
            yield break;
        }

        // Tworzy lokalną instancję prefabu na pozycji i z rotacją tego generatora
        GameObject obj = Instantiate(
            prefab,
            transform.position,
            transform.rotation
        );

        // Przenosi nowo utworzony obiekt do tej samej sceny, w której znajduje się generator
        // (przydatne np. przy wieloscenowym ładowaniu pokoi/map)
        UnityEngine.SceneManagement.SceneManager
            .MoveGameObjectToScene(obj, gameObject.scene);

        // Pobiera komponent NetworkObject ze zespawnowanej instancji
        NetworkObject netObj = obj.GetComponent<NetworkObject>();

        // Rejestruje obiekt w sieci i synchronizuje jego pojawienie się u podłączonych klientów.
        // Parametr 'true' oznacza, że obiekt zostanie zniszczony wraz ze swoim właścicielem/sceną (destroyWithScene).
        netObj.Spawn(true);

        Debug.Log("[ObjectGenerator] Spawn: " + obj.name
                  + " | IsSpawned: " + netObj.IsSpawned);
    }
}