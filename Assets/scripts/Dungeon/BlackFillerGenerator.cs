using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public class BlackFillerGenerator : MonoBehaviour
{
    [Header("Visual Settings")]
    [SerializeField] private Sprite blackSprite;
    [SerializeField] private Material blackMaterial;

    [Header("Rendering")]
    [SerializeField] private string sortingLayer = "blackfiller";
    [SerializeField] private int sortingOrder = 0;

    [Header("Filler Settings")]
    [SerializeField, Min(0f)]
    private float overlap = 0.02f;

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;

    private Mesh generatedMesh;
    private Material runtimeMaterial;

    private Vector2 textureUV;

    private void Awake()
    {
        Initialize();
    }

    private bool Initialize()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();

        if (blackSprite == null)
        {
            Debug.LogError(
                "[BlackFiller] Missing Black Sprite!"
            );

            return false;
        }

        meshRenderer.sortingLayerName = sortingLayer;
        meshRenderer.sortingOrder = sortingOrder;

        meshRenderer.shadowCastingMode =
            ShadowCastingMode.Off;

        meshRenderer.receiveShadows = false;

        meshRenderer.lightProbeUsage =
            LightProbeUsage.Off;

        meshRenderer.reflectionProbeUsage =
            ReflectionProbeUsage.Off;

        if (runtimeMaterial == null)
        {
            if (blackMaterial != null)
            {
                runtimeMaterial =
                    new Material(blackMaterial);
            }
            else
            {
                Shader shader =
                    Shader.Find("Sprites/Default");

                if (shader == null)
                {
                    Debug.LogError(
                        "[BlackFiller] Missing shader!"
                    );

                    return false;
                }

                runtimeMaterial = new Material(shader);
            }
        }

        Texture2D texture = blackSprite.texture;

        runtimeMaterial.SetTexture(
            "_MainTex",
            texture
        );

        if (runtimeMaterial.HasProperty("_Color"))
        {
            runtimeMaterial.SetColor(
                "_Color",
                Color.white
            );
        }

        if (runtimeMaterial.HasProperty("_BaseColor"))
        {
            runtimeMaterial.SetColor(
                "_BaseColor",
                Color.white
            );
        }

        // Pobieramy srodek sprite'a z tekstury.
        // Wszystkie prostokaty beda uzywac
        // dokladnie tego samego koloru.

        Vector2[] spriteUVs = blackSprite.uv;

        textureUV = Vector2.zero;

        foreach (Vector2 uv in spriteUVs)
        {
            textureUV += uv;
        }

        textureUV /= spriteUVs.Length;

        meshRenderer.sharedMaterial =
            runtimeMaterial;

        return true;
    }

    public void Clear()
    {
        if (meshFilter != null)
        {
            meshFilter.sharedMesh = null;
        }

        if (generatedMesh != null)
        {
            Destroy(generatedMesh);
            generatedMesh = null;
        }
    }

    public void Generate(
        int[,] roomGrid,
        int gridSizeX,
        int gridSizeY,
        Vector2Int startingRoomIndex,
        float roomWidth,
        float roomHeight,
        float corridorWidth,
        float corridorHeight,
        int borderSize)
    {
        Clear();

        if (roomGrid == null)
            return;

        if (!Initialize())
            return;

        float startTime =
            Time.realtimeSinceStartup;

        int border = Mathf.Max(0, borderSize);

        int maxRectangles =
            (gridSizeX + border * 2) *
            (gridSizeY + border * 2);

        List<Vector3> vertices =
            new List<Vector3>(maxRectangles * 4);

        List<int> triangles =
            new List<int>(maxRectangles * 6);

        List<Vector2> uvs =
            new List<Vector2>(maxRectangles * 4);

        List<Color32> colors =
            new List<Color32>(maxRectangles * 4);

        float stepX =
            (roomWidth + corridorWidth) / 2f;

        float stepY =
            (roomHeight + corridorHeight) / 2f;

        int rectangleCount = 0;

        for (int x = -border;
             x < gridSizeX + border;
             x++)
        {
            for (int y = -border;
                 y < gridSizeY + border;
                 y++)
            {
                bool insideGrid =
                    x >= 0 &&
                    x < gridSizeX &&
                    y >= 0 &&
                    y < gridSizeY;

                // Pomijamy zajete pokoje
                // oraz korytarze.

                if (insideGrid &&
                    roomGrid[x, y] != 0)
                {
                    continue;
                }

                bool roomColumn =
                    (x - startingRoomIndex.x)
                    % 2 == 0;

                bool roomRow =
                    (y - startingRoomIndex.y)
                    % 2 == 0;

                float width =
                    roomColumn
                        ? roomWidth
                        : corridorWidth;

                float height =
                    roomRow
                        ? roomHeight
                        : corridorHeight;

                Vector3 center = new Vector3(
                    stepX * (x - gridSizeX / 2),
                    stepY * (y - gridSizeY / 2),
                    0f
                );

                AddRectangle(
                    center,
                    width + overlap,
                    height + overlap,
                    vertices,
                    triangles,
                    uvs,
                    colors
                );

                rectangleCount++;
            }
        }

        generatedMesh = new Mesh();

        generatedMesh.name = "BlackFillerMesh";

        generatedMesh.indexFormat =
            vertices.Count > 65535
                ? IndexFormat.UInt32
                : IndexFormat.UInt16;

        generatedMesh.SetVertices(vertices);
        generatedMesh.SetTriangles(triangles, 0);
        generatedMesh.SetUVs(0, uvs);
        generatedMesh.SetColors(colors);

        generatedMesh.RecalculateBounds();

        meshFilter.sharedMesh = generatedMesh;

        float generationTime =
            (Time.realtimeSinceStartup - startTime)
            * 1000f;

        Debug.Log(
            "[BlackFiller] Mesh generated!" +
            "\nRectangles: " + rectangleCount +
            "\nVertices: " + vertices.Count +
            "\nTriangles: " + triangles.Count / 3 +
            "\nGeneration time: " +
            generationTime.ToString("F2") + " ms"
        );
    }

    private void AddRectangle(
        Vector3 center,
        float width,
        float height,
        List<Vector3> vertices,
        List<int> triangles,
        List<Vector2> uvs,
        List<Color32> colors)
    {
        float halfWidth = width / 2f;
        float halfHeight = height / 2f;

        int startIndex = vertices.Count;

        // Bottom Left

        vertices.Add(
            transform.InverseTransformPoint(
                center + new Vector3(
                    -halfWidth,
                    -halfHeight,
                    0f
                )
            )
        );

        // Top Left

        vertices.Add(
            transform.InverseTransformPoint(
                center + new Vector3(
                    -halfWidth,
                    halfHeight,
                    0f
                )
            )
        );

        // Top Right

        vertices.Add(
            transform.InverseTransformPoint(
                center + new Vector3(
                    halfWidth,
                    halfHeight,
                    0f
                )
            )
        );

        // Bottom Right

        vertices.Add(
            transform.InverseTransformPoint(
                center + new Vector3(
                    halfWidth,
                    -halfHeight,
                    0f
                )
            )
        );

        // Pierwszy trojkat

        triangles.Add(startIndex);
        triangles.Add(startIndex + 1);
        triangles.Add(startIndex + 2);

        // Drugi trojkat

        triangles.Add(startIndex);
        triangles.Add(startIndex + 2);
        triangles.Add(startIndex + 3);

        // Kazdy wierzcholek pobiera kolor
        // ze srodka czarnego sprite'a.

        uvs.Add(textureUV);
        uvs.Add(textureUV);
        uvs.Add(textureUV);
        uvs.Add(textureUV);

        // Bialy kolor nie zmienia tekstury.

        Color32 color = new Color32(
            255, 255, 255, 255
        );

        colors.Add(color);
        colors.Add(color);
        colors.Add(color);
        colors.Add(color);
    }

    private void OnDestroy()
    {
        Clear();

        if (runtimeMaterial != null)
        {
            Destroy(runtimeMaterial);
        }
    }
}