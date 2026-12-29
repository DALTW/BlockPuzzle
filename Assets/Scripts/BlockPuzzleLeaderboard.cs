using System;
using System.Collections;
using System.Globalization;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class BlockPuzzleLeaderboard : MonoBehaviour
{
    [SerializeField] private SupabaseClient supabase;
    [SerializeField] private Button refreshButton;
    [SerializeField] private Text status;
    [SerializeField] private Text lastUpdated;
    [SerializeField] private RankingRow[] rows;
    [SerializeField] private Color entryColor = new Color32(238, 246, 255, 255);
    [SerializeField] private Color ownEntryColor = new Color32(247, 217, 109, 255);
    [SerializeField, Min(0.1f)] private float refreshInterval = 5f;
    [SerializeField, Min(0.1f)] private float blinkDuration = 0.9f;
    [SerializeField, Min(0.1f)] private float blinkInterval = 0.18f;

    private const float DimmedAlpha = 0.35f;
    private CancellationTokenSource loading;
    private double nextRefreshAt;
    private SupabaseClient.LeaderboardEntry[] previousEntries;

    private void Awake()
    {
        refreshButton.onClick.AddListener(Refresh);
    }

    private void OnEnable()
    {
        previousEntries = null;
        nextRefreshAt = Time.unscaledTimeAsDouble + refreshInterval;
        lastUpdated.text = "마지막 갱신 시각  —";
        foreach (RankingRow row in rows)
        {
            row.root.SetActive(false);
            row.canvasGroup.alpha = 1f;
            row.blinkEndsAt = 0d;
        }

        ShowLoading();
    }

    private void OnDisable()
    {
        nextRefreshAt = double.PositiveInfinity;
        if (loading != null)
        {
            loading.Cancel();
            loading.Dispose();
            loading = null;
        }
    }

    private void Update()
    {
        double now = Time.unscaledTimeAsDouble;
        if (loading == null && now >= nextRefreshAt)
            Refresh();

        UpdateRowBlinks(now);
    }

    internal void Refresh()
    {
        if (!isActiveAndEnabled)
            return;

        double now = Time.unscaledTimeAsDouble;
        if (loading != null)
        {
            // 점수 저장이 조회 중에 끝나면 현재 요청이 끝난 뒤 새 기록을 확인한다.
            nextRefreshAt = now;
            return;
        }

        nextRefreshAt = now + refreshInterval;
        ShowLoading();
        loading = new CancellationTokenSource();
        StartCoroutine(LoadRanking(loading.Token));
    }

    private IEnumerator LoadRanking(CancellationToken cancellation)
    {
        // 불러오는 중 표시를 먼저 반영한 뒤 요청을 시작한다.
        yield return null;
        if (cancellation.IsCancellationRequested)
            yield break;

        yield return supabase.LoadLeaderboard(rows.Length, cancellation, ShowRanking);
        if (cancellation.IsCancellationRequested)
            yield break;

        loading.Dispose();
        loading = null;
    }

    private void ShowLoading()
    {
        refreshButton.interactable = false;
        status.text = "랭킹 불러오는 중…";
    }

    private void ShowRanking(SupabaseClient.LeaderboardEntry[] entries, string error)
    {
        refreshButton.interactable = true;
        if (error != null)
        {
            status.text = $"랭킹 불러오기 실패 — {error}";
            return;
        }

        status.text = entries.Length == 0 ? "아직 등록된 점수가 없습니다." : "";
        string time = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        lastUpdated.text = $"마지막 갱신 시각  {time}";

        double now = Time.unscaledTimeAsDouble;
        for (int i = 0; i < rows.Length; i++)
        {
            RankingRow row = rows[i];
            row.canvasGroup.alpha = 1f;
            row.blinkEndsAt = 0d;
            if (i >= entries.Length)
            {
                row.root.SetActive(false);
                continue;
            }

            SupabaseClient.LeaderboardEntry entry = entries[i];
            Color color = supabase.IsCurrentPlayer(entry.user_id) ? ownEntryColor : entryColor;
            row.rank.text = (i + 1).ToString(CultureInfo.InvariantCulture);
            row.nickname.text = string.IsNullOrWhiteSpace(entry.nickname) ? "플레이어" : entry.nickname;
            row.score.text = entry.score.ToString("N0", CultureInfo.InvariantCulture);
            row.rank.color = row.nickname.color = row.score.color = color;
            row.root.SetActive(true);

            // 같은 순위에 다른 사용자가 들어왔을 때만 해당 줄을 깜빡인다.
            if (previousEntries != null && (i >= previousEntries.Length ||
                !string.Equals(previousEntries[i].user_id, entry.user_id, StringComparison.OrdinalIgnoreCase)))
            {
                row.canvasGroup.alpha = DimmedAlpha;
                row.blinkEndsAt = now + blinkDuration;
            }
        }

        previousEntries = entries;
    }

    private void UpdateRowBlinks(double now)
    {
        foreach (RankingRow row in rows)
        {
            if (row.blinkEndsAt == 0d)
                continue;

            double remaining = row.blinkEndsAt - now;
            if (remaining <= 0d)
            {
                row.blinkEndsAt = 0d;
                row.canvasGroup.alpha = 1f;
                continue;
            }

            int step = (int)((blinkDuration - remaining) / blinkInterval);
            row.canvasGroup.alpha = step % 2 == 0 ? DimmedAlpha : 1f;
        }
    }

    [Serializable]
    private sealed class RankingRow
    {
        public GameObject root = null;
        public Text rank = null;
        public Text nickname = null;
        public Text score = null;
        public CanvasGroup canvasGroup = null;
        [NonSerialized] public double blinkEndsAt;
    }
}
