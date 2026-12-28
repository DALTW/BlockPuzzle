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
    private Vector2 layoutHalfSize;

    internal void Initialize(int width, int height, BlockPuzzleHud hud)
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

        float outerEdge = 0.5f + borderThickness;
        Rect boardBounds = Rect.MinMaxRect(-outerEdge, -outerEdge, width - 1 + outerEdge, height - 1 + outerEdge);
        Rect sidebarBounds = hud.PlaceSidebar(boardBounds);
        Rect layoutBounds = Rect.MinMaxRect(boardBounds.xMin, Mathf.Min(boardBounds.yMin, sidebarBounds.yMin), sidebarBounds.xMax, boardBounds.yMax);
        layoutHalfSize = layoutBounds.size * 0.5f;

        Vector3 center = transform.TransformPoint(layoutBounds.center);
        Vector3 cameraPosition = boardCamera.transform.position;
        boardCamera.transform.position = new Vector3(center.x, center.y, cameraPosition.z);
        FitCamera();
    }

    internal void Draw(int[,] lockedCells, Vector2Int[] fallingCells, Vector2Int origin, int piece, bool isGameOver)
    {
        for (int y = 0; y < cells.GetLength(1); y++)
        {
            for (int x = 0; x < cells.GetLength(0); x++)
                SetColor(cells[x, y], cellColors[lockedCells[x, y]]);
        }

        if (isGameOver)
            return;

        foreach (Vector2Int offset in fallingCells)
        {
            Vector2Int cell = origin + offset;
            SetColor(cells[cell.x, cell.y], cellColors[piece]);
        }
    }

    internal Color GetPieceColor(int piece)
    {
        return cellColors[piece];
    }

    private void LateUpdate()
    {
        if (cells != null)
            FitCamera();
    }

    private void FitCamera()
    {
        // 창 비율이 바뀌어도 판과 오른쪽 UI가 모두 보이게 한다.
        float halfWidth = layoutHalfSize.x + cameraPadding;
        float halfHeight = layoutHalfSize.y + cameraPadding;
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
}
