using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class BlockPuzzleLogin : MonoBehaviour
{
    [SerializeField] private SupabaseClient client;
    [SerializeField] private BlockPuzzleGame game;
    [SerializeField] private GameObject loginScreen;
    [SerializeField] private GameObject nicknamePanel;
    [SerializeField] private Text playerNickname;
    [SerializeField] private InputField emailInput;
    [SerializeField] private InputField passwordInput;
    [SerializeField] private InputField phoneInput;
    [SerializeField] private InputField nicknameInput;
    [SerializeField] private Button signupButton;
    [SerializeField] private Button loginButton;
    [SerializeField] private Text statusText;
    [SerializeField] private Color infoColor = new Color32(168, 193, 214, 255);
    [SerializeField] private Color errorColor = new Color32(255, 158, 164, 255);

    private bool busy;
    private BlockPuzzleSave cloudSave;

    private void Awake()
    {
        // 퍼즐의 Start와 Update를 로그인 성공 때까지 실행하지 않는다.
        game.enabled = false;
        loginScreen.SetActive(true);
        nicknamePanel.SetActive(false);
        signupButton.onClick.AddListener(SignUp);
        loginButton.onClick.AddListener(SignIn);
    }

    private void SignUp()
    {
        if (busy || !TryReadCredentials(out string email, out string password))
            return;

        string phone = phoneInput.text.Trim();
        string nickname = nicknameInput.text.Trim();
        if (phone.Length == 0 || nickname.Length == 0)
        {
            ShowStatus("회원가입에는 전화번호와 닉네임을 입력해 주세요.", isError: true);
            return;
        }

        SetBusy(true);
        ShowStatus("회원가입을 요청하는 중입니다.");
        StartCoroutine(client.SignUp(email, password, phone, nickname, OnSignupCompleted));
    }

    private void SignIn()
    {
        if (busy || !TryReadCredentials(out string email, out string password))
            return;

        SetBusy(true);
        ShowStatus("로그인 중입니다.");
        StartCoroutine(client.SignIn(email, password, OnLoginCompleted));
    }

    private bool TryReadCredentials(out string email, out string password)
    {
        email = emailInput.text.Trim();
        password = passwordInput.text;
        int at = email.IndexOf('@');
        if (at <= 0 || at == email.Length - 1)
        {
            ShowStatus("이메일 주소를 올바르게 입력해 주세요.", isError: true);
            return false;
        }

        if (password.Length == 0)
        {
            ShowStatus("비밀번호를 입력해 주세요.", isError: true);
            return false;
        }

        return true;
    }

    private void OnSignupCompleted(bool requiresConfirmation, string error)
    {
        SetBusy(false);
        if (error != null)
        {
            ShowStatus($"회원가입 실패 — {error}", isError: true);
            return;
        }

        ShowStatus(requiresConfirmation
            ? "받은 메일의 인증 링크를 연 뒤 로그인해 주세요."
            : "회원가입이 완료되었습니다. 로그인 버튼을 눌러 주세요.");
    }

    private void OnLoginCompleted(string nickname, string error)
    {
        SetBusy(false);
        if (error != null || !client.IsSignedIn)
        {
            ShowStatus($"로그인 실패 — {error ?? "사용자 세션을 확인할 수 없습니다."}", isError: true);
            return;
        }

        EventSystem.current?.SetSelectedGameObject(null);
        passwordInput.text = "";
        playerNickname.text = nickname;
        nicknamePanel.SetActive(true);
        loginScreen.SetActive(false);
        cloudSave = new BlockPuzzleSave(client, playerNickname);
        game.GameEnded += SaveGame;
        StartCoroutine(cloudSave.Sync());
        game.enabled = true;
    }

    private void SaveGame(long score, int lines)
    {
        cloudSave.AddGame(score, lines);
        StartCoroutine(cloudSave.Sync());
    }

    private void OnDestroy()
    {
        if (game != null)
            game.GameEnded -= SaveGame;
    }

    private void SetBusy(bool isBusy)
    {
        busy = isBusy;
        emailInput.interactable = !isBusy;
        passwordInput.interactable = !isBusy;
        phoneInput.interactable = !isBusy;
        nicknameInput.interactable = !isBusy;
        signupButton.interactable = !isBusy;
        loginButton.interactable = !isBusy;
    }

    private void ShowStatus(string message, bool isError = false)
    {
        statusText.text = message;
        statusText.color = isError ? errorColor : infoColor;
    }
}
