using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using SaveRecord = SupabaseClient.SaveRecord;

internal sealed class BlockPuzzleSave
{
    private readonly SupabaseClient client;
    private readonly Text label;
    private readonly Queue<(long score, int lines)> pending = new();
    private SaveRecord saved;
    private SaveRecord attempted;
    private bool loaded;
    private bool syncing;

    internal BlockPuzzleSave(SupabaseClient client, Text nickname)
    {
        this.client = client;
        label = UnityEngine.Object.Instantiate(nickname, nickname.transform.parent);
        label.name = "Cloud Save";
        RectTransform rect = label.rectTransform;
        rect.anchoredPosition += Vector2.down * (nickname.rectTransform.rect.height + 6f);
        rect.sizeDelta = new Vector2(rect.rect.width, nickname.rectTransform.rect.height * 2f);
        label.fontStyle = FontStyle.Normal;
        label.alignment = TextAnchor.UpperLeft;
        label.text = "내 기록 불러오는 중…";
    }

    internal void AddGame(long score, int lines)
    {
        pending.Enqueue((score, lines));
    }

    internal IEnumerator Sync()
    {
        // 로그인 조회나 앞 판의 저장이 진행 중이면 해당 작업이 대기 중인 판까지 처리한다.
        if (syncing)
            yield break;

        syncing = true;
        try
        {
            yield return SyncPendingGames();
        }
        finally
        {
            syncing = false;
        }
    }

    private IEnumerator SyncPendingGames()
    {
        string error = null;
        bool retried = false;
        while (!loaded || pending.Count > 0)
        {
            if (!loaded)
            {
                SaveRecord latest = null;
                yield return client.LoadSave((record, reason) => (latest, error) = (record, reason));
                if (error != null)
                {
                    if (pending.Count == 0 || retried)
                    {
                        label.text = $"내 기록 조회 실패\n{error}";
                        yield break;
                    }
                    retried = true;
                    continue;
                }

                // 응답을 받지 못한 저장이 서버에 반영됐다면 같은 판을 다시 더하지 않는다.
                if (attempted != null && latest != null &&
                    DateTimeOffset.TryParse(latest.updated_at, out var serverTime) &&
                    DateTimeOffset.TryParse(attempted.updated_at, out var sentTime) && serverTime == sentTime)
                    pending.Dequeue();

                attempted = null;
                saved = latest;
                loaded = true;
                Show(saved ?? new SaveRecord());
                if (pending.Count == 0)
                    yield break;
            }

            var game = pending.Peek();
            attempted = NextRecord(saved, game.score, game.lines);
            if (attempted == null)
            {
                label.text = "내 기록 저장 실패\n정수 범위를 초과했습니다.";
                yield break;
            }

            Show(attempted);
            SaveRecord result = null;
            yield return client.StoreSave(saved, attempted, (record, reason) => (result, error) = (record, reason));
            if (result == null)
            {
                loaded = false;
                if (retried)
                {
                    label.text += $"\n저장 실패 · {error ?? "동시 수정 발생"}";
                    yield break;
                }

                // 서버의 최신 기록을 확인하고 한 번만 다시 시도한다.
                retried = true;
                continue;
            }

            pending.Dequeue();
            retried = false;
            attempted = null;
            saved = result;
            Show(saved);
        }
    }

    private static SaveRecord NextRecord(SaveRecord previous, long score, int lines)
    {
        previous ??= new SaveRecord();
        if (score > int.MaxValue || previous.play_count == int.MaxValue || lines > int.MaxValue - previous.total_lines)
            return null;

        return new SaveRecord
        {
            best_score = Math.Max(previous.best_score, (int)score),
            play_count = previous.play_count + 1,
            total_lines = previous.total_lines + lines,
            updated_at = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture)
        };
    }

    private void Show(SaveRecord record)
    {
        label.text = $"최고 점수  {record.best_score:N0}\n판 수  {record.play_count:N0}\n지운 줄 수  {record.total_lines:N0}";
    }
}
