using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class BlockPuzzleView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera boardCamera;
    [SerializeField] private Mesh quadMesh;
    [SerializeField] private Material quadMaterial;

    [Header("Board Appearance")]
    [SerializeField, Range(0.1f, 1f)] private float cellSize = 0.92f;
    [SerializeField, Min(0.01f)] private float borderThickness = 0.16f;
    [SerializeField, Min(0f)] private float cameraPadding = 1f;
    [SerializeField] private Color gridColor = new Color32(26, 41, 57, 255);
    [SerializeField] private Color boardColor = new Color32(13, 22, 33, 255);
    [SerializeField] private Color borderColor = new Color32(91, 119, 144, 255);

    [Header("Piece Colors")]
    [SerializeField] private Color iColor = new Color32(70, 219, 235, 255);
    [SerializeField] private Color oColor = new Color32(247, 217, 109, 255);
    [SerializeField] private Color tColor = new Color32(185, 151, 252, 255);
    [SerializeField] private Color sColor = new Color32(103, 225, 169, 255);
    [SerializeField] private Color zColor = new Color32(248, 111, 140, 255);
    [SerializeField] private Color jColor = new Color32(103, 156, 255, 255);
    [SerializeField] private Color lColor = new Color32(253, 161, 91, 255);

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock cellProperties;
    private MeshRenderer[,] cells;
    private Color[] cellColors;
    private GUIStyle gameOverStyle;
    private bool gameOver;

    internal void Initialize(int width, int height)
    {
        cellProperties = new MaterialPropertyBlock();
        cellColors = new[] { gridColor, iColor, oColor, tColor, sColor, zColor, jColor, lColor };
        cells = new MeshRenderer[width, height];

        float centerX = (width - 1) * 0.5f;
        float centerY = (height - 1) * 0.5f;
        CreateQuad("Board Background", new Vector3(centerX, centerY, 0.1f), width, height, boardColor);

        float borderOffset = 0.5f + borderThickness * 0.5f;
        float outerWidth = width + 2f * borderThickness;
        CreateQuad("Top Border", new Vector3(centerX, height - 1 + borderOffset, 0f), outerWidth, borderThickness, borderColor);
        CreateQuad("Bottom Border", new Vector3(centerX, -borderOffset, 0f), outerWidth, borderThickness, borderColor);
        CreateQuad("Left Border", new Vector3(-borderOffset, centerY, 0f), borderThickness, height, borderColor);
        CreateQuad("Right Border", new Vector3(width - 1 + borderOffset, centerY, 0f), borderThickness, height, borderColor);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                cells[x, y] = CreateQuad($"Cell {x + 1}, {y + 1}", new Vector3(x, y, 0f), cellSize, cellSize, gridColor);
        }

        Vector3 center = transform.TransformPoint(new Vector3(centerX, centerY, 0f));
        Vector3 cameraPosition = boardCamera.transform.position;
        boardCamera.transform.position = new Vector3(center.x, center.y, cameraPosition.z);
        FitCamera();
    }

    internal void Draw(int[,] lockedCells, Vector2Int[] fallingCells, Vector2Int origin, int piece, bool isGameOver)
    {
        gameOver = isGameOver;
        for (int y = 0; y < cells.GetLength(1); y++)
        {
            for (int x = 0; x < cells.GetLength(0); x++)
                SetColor(cells[x, y], cellColors[lockedCells[x, y]]);
        }

        if (gameOver)
            return;

        foreach (Vector2Int offset in fallingCells)
        {
            Vector2Int cell = origin + offset;
            SetColor(cells[cell.x, cell.y], cellColors[piece]);
        }
    }

    private void LateUpdate()
    {
        if (cells != null)
            FitCamera();
    }

    private void FitCamera()
    {
        // 창이 좁아져도 판의 가로 폭과 세로 높이가 모두 카메라 안에 들어오게 한다.
        float margin = borderThickness + cameraPadding;
        float halfWidth = cells.GetLength(0) * 0.5f + margin;
        float halfHeight = cells.GetLength(1) * 0.5f + margin;
        boardCamera.orthographicSize = Mathf.Max(halfHeight, halfWidth / boardCamera.aspect);
    }

    private MeshRenderer CreateQuad(string quadName, Vector3 position, float width, float height, Color color)
    {
        GameObject quad = new GameObject(quadName, typeof(MeshFilter), typeof(MeshRenderer));
        quad.transform.SetParent(transform, false);
        quad.transform.localPosition = position;
        quad.transform.localScale = new Vector3(width, height, 1f);
        quad.GetComponent<MeshFilter>().sharedMesh = quadMesh;

        MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = quadMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        SetColor(renderer, color);
        return renderer;
    }

    private void SetColor(MeshRenderer renderer, Color color)
    {
        cellProperties.SetColor(BaseColor, color);
        renderer.SetPropertyBlock(cellProperties);
    }

    private void OnGUI()
    {
        if (!gameOver || Event.current.type != EventType.Repaint)
            return;

        gameOverStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.white }
        };

        float screenShortSide = Mathf.Min(Screen.width, Screen.height);
        gameOverStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(screenShortSide * 0.055f));
        float panelWidth = screenShortSide * 0.75f;
        float panelHeight = screenShortSide * 0.18f;
        Rect panel = new Rect((Screen.width - panelWidth) * 0.5f, (Screen.height - panelHeight) * 0.5f, panelWidth, panelHeight);

        Color originalColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = borderColor;
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = boardColor;
        GUI.DrawTexture(new Rect(panel.x + 2f, panel.y + 2f, panel.width - 4f, panel.height - 4f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(panel, "GAME OVER", gameOverStyle);
        GUI.color = originalColor;
    }
}
