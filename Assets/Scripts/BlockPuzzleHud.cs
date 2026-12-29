using System.Globalization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class BlockPuzzleHud : MonoBehaviour
{
    [Header("Sidebar")]
    [SerializeField] private RectTransform sidebar;
    [SerializeField] private Text scoreValue;
    [SerializeField] private Text lineValue;
    [SerializeField] private Image[] previewCells;
    [SerializeField, Min(0.1f)] private float sidebarWidth = 6.4f;
    [SerializeField, Min(0f)] private float sidebarGap = 0.9f;
    [SerializeField, Min(0f)] private float previewCellGap = 3f;

    [Header("Result")]
    [SerializeField] private GameObject resultScreen;
    [SerializeField] private Text finalScore;
    [SerializeField] private Button restartButton;
    [SerializeField] private Text scoreSaveStatus;
    [SerializeField] private SupabaseClient supabase;
    [SerializeField] private BlockPuzzleLeaderboard leaderboard;

    private int scoreSaveVersion;

    internal void Initialize(UnityAction restart)
    {
        restartButton.onClick.AddListener(restart);
    }

    internal Rect PlaceSidebar(Rect boardBounds)
    {
        float scale = sidebarWidth / sidebar.rect.width;
        float height = sidebar.rect.height * scale;
        Vector2 topLeft = new Vector2(boardBounds.xMax + sidebarGap, boardBounds.yMax);
        sidebar.localPosition = topLeft;
        sidebar.localScale = Vector3.one * scale;
        return new Rect(topLeft.x, topLeft.y - height, sidebarWidth, height);
    }

    internal void Draw(long score, int clearedLines, Vector2Int[] nextShape, Color nextColor, bool gameOver)
    {
        string scoreText = score.ToString("N0", CultureInfo.InvariantCulture);
        scoreValue.text = scoreText;
        lineValue.text = clearedLines.ToString("N0", CultureInfo.InvariantCulture);

        resultScreen.SetActive(gameOver);
        if (gameOver)
        {
            finalScore.text = scoreText;
            return;
        }

        DrawPreview(nextShape, nextColor);
    }

    internal void SaveFinalScore(long score)
    {
        int version = ++scoreSaveVersion;
        if (score == 0)
        {
            scoreSaveStatus.text = "0점은 저장하지 않습니다.";
            leaderboard.Refresh();
            return;
        }

        scoreSaveStatus.text = "기록 저장 중…";
        StartCoroutine(supabase.UploadScore(score, error => ShowScoreSaveResult(version, error)));
    }

    private void ShowScoreSaveResult(int version, string error)
    {
        // 재시작했거나 새 결과 화면을 보고 있으면 이전 판의 응답을 표시하지 않는다.
        if (version != scoreSaveVersion || !resultScreen.activeSelf)
            return;

        scoreSaveStatus.text = error == null ? "기록 저장 완료" : $"기록 저장 실패 — {error}";
        // 저장 응답 뒤에 조회해 이번 판 기록도 랭킹에 반영한다.
        leaderboard.Refresh();
    }

    private void DrawPreview(Vector2Int[] shape, Color color)
    {
        Vector2Int min = shape[0];
        Vector2Int max = shape[0];
        foreach (Vector2Int cell in shape)
        {
            min = Vector2Int.Min(min, cell);
            max = Vector2Int.Max(max, cell);
        }

        // 실제 블록 좌표를 미리보기 가운데로 옮겨 같은 모양과 색을 표시한다.
        Vector2 center = (Vector2)(min + max) * 0.5f;
        float spacing = previewCells[0].rectTransform.rect.width + previewCellGap;
        for (int i = 0; i < shape.Length; i++)
        {
            previewCells[i].rectTransform.anchoredPosition = ((Vector2)shape[i] - center) * spacing;
            previewCells[i].color = color;
        }
    }
}
