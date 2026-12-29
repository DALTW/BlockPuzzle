using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public sealed class SupabaseClient : MonoBehaviour
{
    private const string ConnectionPath = "/auth/v1/settings";
    private const string SignupPath = "/auth/v1/signup";
    private const string LoginPath = "/auth/v1/token?grant_type=password";
    private const string ScoresPath = "/rest/v1/scores";
    private const string SavesPath = "/rest/v1/saves";
    private const string PublishableKeyPrefix = "sb_publishable_";

    [SerializeField, Tooltip("Supabase 대시보드의 HTTPS Project URL")]
    private string serverUrl = "";

    [SerializeField, Tooltip("sb_publishable_로 시작하는 Supabase Publishable Key")]
    private string publishableKey = "";

    [SerializeField, Min(1), Tooltip("서버 응답을 기다리는 최대 시간(초)")]
    private int timeoutSeconds = 10;

    private string userAccessToken;
    private string signedInNickname;
    private string signedInUserId;

    internal bool IsSignedIn => !string.IsNullOrEmpty(userAccessToken);

#if UNITY_EDITOR
    [SerializeField, Min(1), Tooltip("Play 모드에서 F9로 scores 표에 등록할 테스트 점수")]
    private int testScore = 999999;

    private void Update()
    {
        if (Keyboard.current?.f9Key.wasPressedThisFrame != true)
            return;

        // 게임 종료 처리와 별개로 실제 점수 등록 요청만 테스트한다.
        int submittedScore = testScore;
        StartCoroutine(UploadScore(submittedScore, error =>
        {
            if (error == null)
                Debug.Log($"[F9 점수 테스트] {submittedScore}점 등록 성공", this);
            else
                Debug.LogWarning($"[F9 점수 테스트] {submittedScore}점 등록 실패 — {error}", this);
        }));
    }
#endif

    private IEnumerator Start()
    {
        if (!TryGetRequestSettings(ConnectionPath, out Uri connectionUri, out string key, out string error))
        {
            Debug.LogWarning($"[Supabase] 연결 실패 — {error}", this);
            yield break;
        }

        using UnityWebRequest request = CreateRequest(connectionUri, key);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            string reason = request.responseCode > 0 ? $"HTTP {request.responseCode}" : request.error;
            Debug.LogWarning($"[Supabase] 연결 실패 — {reason}", this);
            yield break;
        }

        string contentType = request.GetResponseHeader("Content-Type")?.Split(';')[0].Trim();
        if (!string.Equals(contentType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogWarning("[Supabase] 연결 실패 — Auth 설정 응답 형식이 올바르지 않습니다. Server Url을 확인하세요.", this);
            yield break;
        }

        Debug.Log("[Supabase] 연결 성공", this);
    }

    internal IEnumerator SignUp(string email, string password, string phone, string nickname, Action<bool, string> completed)
    {
        var body = new SignupBody
        {
            email = email,
            password = password,
            data = new ProfileData { phone = phone, nickname = nickname }
        };

        yield return SendAuthRequest(SignupPath, body, (response, error) =>
        {
            if (error != null)
            {
                completed(false, error);
                return;
            }

            // 이메일 확인이 필요하면 사용자 정보만 오고, 확인이 꺼져 있으면 세션도 온다.
            if (string.IsNullOrEmpty(response.id) && string.IsNullOrEmpty(response.user?.id))
            {
                completed(false, "회원가입 응답에 사용자 정보가 없습니다.");
                return;
            }

            completed(string.IsNullOrEmpty(response.access_token), null);
        });
    }

    internal IEnumerator SignIn(string email, string password, Action<string, string> completed)
    {
        var body = new LoginBody { email = email, password = password };
        yield return SendAuthRequest(LoginPath, body, (response, error) =>
        {
            if (error != null)
            {
                completed(null, error);
                return;
            }

            if (string.IsNullOrWhiteSpace(response.access_token) || string.IsNullOrEmpty(response.user?.id))
            {
                completed(null, "로그인 응답에서 사용자 세션을 확인할 수 없습니다.");
                return;
            }

            // 액세스 토큰은 실행 중에만 보관한다.
            userAccessToken = response.access_token;
            signedInUserId = response.user.id;
            string nickname = response.user.user_metadata?.nickname?.Trim();
            signedInNickname = string.IsNullOrEmpty(nickname) ? "플레이어" : nickname;
            completed(signedInNickname, null);
        });
    }

    internal IEnumerator UploadScore(long score, Action<string> completed)
    {
        if (score <= 0 || score > int.MaxValue)
        {
            completed("저장할 수 있는 점수 범위를 벗어났습니다.");
            yield break;
        }

        if (!IsSignedIn)
        {
            completed("로그인이 필요합니다.");
            yield break;
        }

        if (!TryGetRequestSettings(ScoresPath, out Uri uri, out string key, out string settingsError))
        {
            completed(settingsError);
            yield break;
        }

        using UnityWebRequest request = CreateScoreRequest(uri, key, (int)score);
        yield return request.SendWebRequest();

        bool saved = request.result == UnityWebRequest.Result.Success && request.responseCode == 201;
        completed(saved ? null : GetScoreSaveError(request.responseCode));
    }

    internal IEnumerator LoadSave(Action<SaveRecord, string> completed)
    {
        string path = $"{SavesPath}?user_id=eq.{signedInUserId}&select=best_score,play_count,total_lines,updated_at";
        yield return SendSaveRequest(path, null, completed);
    }

    internal IEnumerator StoreSave(SaveRecord previous, SaveRecord next, Action<SaveRecord, string> completed)
    {
        next.nickname = signedInNickname;
        string path = SavesPath;
        // 다른 기기에서 이미 판 수를 늘렸다면 새 기록을 덮어쓰지 않는다.
        if (previous != null)
            path += $"?user_id=eq.{signedInUserId}&play_count=eq.{previous.play_count}";

        yield return SendSaveRequest(path, next, completed);
    }

    private IEnumerator SendSaveRequest(string path, SaveRecord record, Action<SaveRecord, string> completed)
    {
        if (!IsSignedIn || !Guid.TryParse(signedInUserId, out _))
        {
            completed(null, "로그인이 필요합니다.");
            yield break;
        }

        if (!TryGetRequestSettings(path, out Uri uri, out string key, out string error))
        {
            completed(null, error);
            yield break;
        }

        using UnityWebRequest request = CreateSaveRequest(uri, key, record);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            // 최초 저장을 다른 기기가 먼저 마쳤으면 최신 행을 다시 읽는다.
            if (request.responseCode == 409 && request.method == "POST")
                completed(null, null);
            else
                completed(null, request.responseCode switch
                {
                    401 => "로그인 세션을 확인하세요.",
                    403 => "내 기록에 접근할 권한이 없습니다.",
                    404 => "saves 표를 찾을 수 없습니다.",
                    <= 0 => "서버 연결을 확인하세요.",
                    _ => $"내 기록 요청 실패 (HTTP {request.responseCode})"
                });
            yield break;
        }

        SaveResponse response = ReadJson<SaveResponse>("{\"rows\":" + request.downloadHandler.text + "}");
        if (response?.rows == null || response.rows.Length > 1 ||
            (response.rows.Length == 1 && string.IsNullOrEmpty(response.rows[0]?.updated_at)))
        {
            completed(null, "내 기록 응답을 읽을 수 없습니다.");
            yield break;
        }

        completed(response.rows.Length == 0 ? null : response.rows[0], null);
    }

    private UnityWebRequest CreateSaveRequest(Uri uri, string key, SaveRecord record)
    {
        UnityWebRequest request = CreateRequest(uri, key, record == null ? null : JsonUtility.ToJson(record));
        request.SetRequestHeader("Authorization", $"Bearer {userAccessToken}");
        if (record != null)
        {
            if (uri.Query.Length > 0)
                request.method = "PATCH";
            request.SetRequestHeader("Prefer", "return=representation, missing=default");
        }
        return request;
    }

    [Serializable]
    internal sealed class SaveRecord
    {
        public string nickname;
        public int best_score;
        public int play_count;
        public int total_lines;
        public string updated_at;
    }

    [Serializable]
    private sealed class SaveResponse
    {
        public SaveRecord[] rows = null;
    }

    internal bool IsCurrentPlayer(string userId)
    {
        return !string.IsNullOrEmpty(signedInUserId) && string.Equals(signedInUserId, userId, StringComparison.OrdinalIgnoreCase);
    }

    internal IEnumerator LoadLeaderboard(int count, CancellationToken cancellation, Action<LeaderboardEntry[], string> completed)
    {
        var entries = new List<LeaderboardEntry>(count);
        var users = new HashSet<Guid>();

        while (entries.Count < count)
        {
            if (cancellation.IsCancellationRequested)
                yield break;

            if (!TryGetRequestSettings(GetLeaderboardPath(users), out Uri uri, out string key, out string settingsError))
            {
                completed(null, settingsError);
                yield break;
            }

            using UnityWebRequest request = CreateRequest(uri, key);
            using CancellationTokenRegistration abort = cancellation.Register(request.Abort);
            yield return request.SendWebRequest();

            if (cancellation.IsCancellationRequested)
                yield break;

            if (request.result != UnityWebRequest.Result.Success)
            {
                completed(null, GetLeaderboardError(request.responseCode));
                yield break;
            }

            LeaderboardPage page = ReadJson<LeaderboardPage>("{\"entries\":" + request.downloadHandler.text + "}");
            if (page?.entries == null)
            {
                completed(null, "서버의 랭킹 응답을 읽을 수 없습니다.");
                yield break;
            }

            if (page.entries.Length == 0)
                break;

            if (!TryAddLeaderboardEntries(page.entries, users, entries, count))
            {
                completed(null, "서버에서 다음 랭킹 기록을 확인할 수 없습니다.");
                yield break;
            }
        }

        entries.Sort((left, right) =>
        {
            int scoreOrder = right.score.CompareTo(left.score);
            return scoreOrder == 0 ? left.id.CompareTo(right.id) : scoreOrder;
        });
        completed(entries.ToArray(), null);
    }

    private static string GetLeaderboardPath(HashSet<Guid> users)
    {
        string path = ScoresPath + "?select=id,user_id,nickname,score&order=score.desc,id.asc&limit=50";
        // 이미 최고점을 찾은 사용자는 다음 조회에서 제외한다.
        return users.Count == 0 ? path : $"{path}&user_id=not.in.({string.Join(",", users)})";
    }

    private static bool TryAddLeaderboardEntries(LeaderboardEntry[] page, HashSet<Guid> users, List<LeaderboardEntry> entries, int count)
    {
        int previousCount = entries.Count;
        foreach (LeaderboardEntry entry in page)
        {
            if (!Guid.TryParse(entry?.user_id, out Guid userId))
                return false;

            if (users.Add(userId))
                entries.Add(entry);

            if (entries.Count == count)
                break;
        }

        return entries.Count > previousCount;
    }

    private static string GetLeaderboardError(long status)
    {
        return status switch
        {
            <= 0 => "서버의 응답을 받지 못했습니다.",
            401 or 403 => "랭킹을 읽을 권한이 없습니다.",
            404 => "서버에서 scores 표를 찾을 수 없습니다.",
            429 => "서버 요청이 너무 많습니다.",
            >= 500 => "서버에서 랭킹을 읽지 못했습니다.",
            _ => $"랭킹 요청을 완료할 수 없습니다. (HTTP {status})"
        };
    }

    private UnityWebRequest CreateScoreRequest(Uri uri, string key, int score)
    {
        // user_id, id, created_at은 scores 표에 설정한 기본값을 쓴다.
        var body = new ScoreBody { nickname = signedInNickname, score = score };
        UnityWebRequest request = CreateRequest(uri, key, JsonUtility.ToJson(body));
        request.SetRequestHeader("Authorization", $"Bearer {userAccessToken}");
        request.SetRequestHeader("Prefer", "return=minimal, missing=default");
        return request;
    }

    private static string GetScoreSaveError(long status)
    {
        return status switch
        {
            <= 0 => "서버의 응답을 받지 못했습니다.",
            400 or 422 => "점수 데이터가 서버의 표 설정과 맞지 않습니다.",
            401 => "로그인 세션이 만료되었거나 유효하지 않습니다.",
            403 => "점수를 등록할 권한이 없습니다.",
            404 => "서버에서 scores 표를 찾을 수 없습니다.",
            429 => "서버 요청이 너무 많습니다.",
            >= 500 => "서버에서 기록을 처리하지 못했습니다.",
            _ => $"서버 저장 결과를 확인할 수 없습니다. (HTTP {status})"
        };
    }

    private IEnumerator SendAuthRequest(string path, object body, Action<AuthResponse, string> completed)
    {
        if (!TryGetRequestSettings(path, out Uri uri, out string key, out string settingsError))
        {
            completed(null, settingsError);
            yield break;
        }

        using UnityWebRequest request = CreateRequest(uri, key, JsonUtility.ToJson(body));
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            AuthError error = ReadJson<AuthError>(request.downloadHandler.text);
            string code = request.GetResponseHeader("X-Sb-Error-Code") ?? error?.error_code ?? error?.code ?? error?.error;
            completed(null, GetAuthErrorMessage(code, request.responseCode));
            yield break;
        }

        AuthResponse response = ReadJson<AuthResponse>(request.downloadHandler.text);
        completed(response, response == null ? "서버의 인증 응답을 읽을 수 없습니다." : null);
    }

    private bool TryGetRequestSettings(string path, out Uri requestUri, out string key, out string error)
    {
        requestUri = null;
        key = publishableKey?.Trim() ?? "";
        if (!Uri.TryCreate(serverUrl?.Trim(), UriKind.Absolute, out Uri projectUri) ||
            projectUri.Scheme != Uri.UriSchemeHttps || projectUri.UserInfo.Length != 0 ||
            projectUri.Query.Length != 0 || projectUri.Fragment.Length != 0 ||
            !Uri.TryCreate(projectUri.AbsoluteUri.TrimEnd('/') + path, UriKind.Absolute, out requestUri))
        {
            error = "Inspector의 Server Url에 HTTPS 프로젝트 주소를 입력하세요.";
            return false;
        }

        if (!IsPublishableKey(key))
        {
            error = "Inspector의 Publishable Key를 확인하세요.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool IsPublishableKey(string key)
    {
        if (!key.StartsWith(PublishableKeyPrefix, StringComparison.Ordinal) || key.Length == PublishableKeyPrefix.Length)
            return false;

        // 헤더에 넣기 전에 공백과 제어 문자가 섞인 입력을 거른다.
        foreach (char character in key)
        {
            if (character < '!' || character > '~')
                return false;
        }

        return true;
    }

    private UnityWebRequest CreateRequest(Uri uri, string key, string json = null)
    {
        UnityWebRequest request;
        if (json == null)
        {
            request = UnityWebRequest.Get(uri);
        }
        else
        {
            request = new UnityWebRequest(uri, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
        }

        request.timeout = Mathf.Max(1, timeoutSeconds);
        request.redirectLimit = 0;
        request.SetRequestHeader("apikey", key);
        // 연결 확인과 로그인 전 인증 요청에는 사용자 토큰을 보내지 않는다.
        return request;
    }

    private static T ReadJson<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonUtility.FromJson<T>(json);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string GetAuthErrorMessage(string code, long status)
    {
        return code switch
        {
            "invalid_credentials" or "invalid_grant" => "이메일 또는 비밀번호가 올바르지 않습니다.",
            "email_not_confirmed" => "받은 메일의 인증 링크를 연 뒤 로그인해 주세요.",
            "email_exists" or "user_already_exists" => "이미 가입된 이메일입니다. 로그인해 주세요.",
            "email_address_invalid" => "이메일 주소 형식이 올바르지 않습니다.",
            "email_address_not_authorized" => "현재 서버 설정에서 이 주소로 인증 메일을 보낼 수 없습니다.",
            "weak_password" => "비밀번호가 서버의 보안 조건을 충족하지 않습니다.",
            "signup_disabled" or "email_provider_disabled" => "서버에서 이메일 회원가입이 비활성화되어 있습니다.",
            "over_request_rate_limit" or "over_email_send_rate_limit" => "요청이 너무 많습니다. 잠시 후 다시 시도해 주세요.",
            "captcha_failed" => "서버에서 추가 보안 확인을 요구합니다. Supabase 인증 설정을 확인하세요.",
            "user_banned" => "이 계정은 현재 로그인할 수 없습니다.",
            "validation_failed" => "입력값이 올바르지 않습니다. 이메일과 비밀번호를 확인하세요.",
            _ => status switch
            {
                <= 0 => "서버에 연결할 수 없습니다. 인터넷 연결이나 서버 주소를 확인하세요.",
                400 or 422 => "입력값이 올바르지 않습니다. 이메일과 비밀번호를 확인하세요.",
                401 => "서버에서 요청을 인증하지 못했습니다. Supabase 주소와 키를 확인하세요.",
                403 => "서버가 요청을 허용하지 않았습니다. Supabase 인증 설정을 확인하세요.",
                404 => "Supabase 인증 주소를 찾을 수 없습니다.",
                429 => "요청이 너무 많습니다. 잠시 후 다시 시도해 주세요.",
                >= 500 => "서버에서 인증을 처리하지 못했습니다. 잠시 후 다시 시도해 주세요.",
                _ => $"인증 요청을 완료할 수 없습니다. (HTTP {status})"
            }
        };
    }

    [Serializable]
    private sealed class LoginBody
    {
        public string email;
        public string password;
    }

    [Serializable]
    private sealed class SignupBody
    {
        public string email;
        public string password;
        public ProfileData data;
    }

    [Serializable]
    private sealed class ProfileData
    {
        public string phone;
        public string nickname;
    }

    [Serializable]
    private sealed class ScoreBody
    {
        public string nickname;
        public int score;
    }

    [Serializable]
    internal sealed class LeaderboardEntry
    {
        public long id = 0;
        public string user_id = null;
        public string nickname = null;
        public int score = 0;
    }

    [Serializable]
    private sealed class LeaderboardPage
    {
        public LeaderboardEntry[] entries = null;
    }

    [Serializable]
    private sealed class AuthResponse
    {
        public string id = null;
        public string access_token = null;
        public AuthUser user = null;
    }

    [Serializable]
    private sealed class AuthUser
    {
        public string id = null;
        public ProfileData user_metadata = null;
    }

    [Serializable]
    private sealed class AuthError
    {
        public string error_code = null;
        public string code = null;
        public string error = null;
    }
}
