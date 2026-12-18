using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 画面の流れ。GameManager に1つだけ置く。
///
///   タイトル(ロゴを撃つ)→ バトル(BattleSequence)
///     → 勝ち:「タイトルへ」を撃つ → タイトル
///     → 負け:「やり直す」を撃つ → 同じ敵から/「諦める」を撃つ → タイトル
///
/// 画面が変わってから Input Lock Seconds 秒は、ボタン(MenuTarget)が反応しない。
/// タイトルに戻るときは、シーンを読み込み直す(全部が最初の状態に戻るので安全)。
/// </summary>
public class GameFlow : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [SerializeField] private BattleSequence battleSequence;

    [Header("Screens")]
    [Tooltip("タイトル画面の入れ物(ロゴなど)。最初だけ表示する")]
    [SerializeField] private GameObject titleRoot;

    [Tooltip("勝ったあとに出すボタンの入れ物(「タイトルへ」)")]
    [SerializeField] private GameObject winMenuRoot;

    [Tooltip("負けたあとに出すボタンの入れ物(「やり直す」「諦める」)")]
    [SerializeField] private GameObject loseMenuRoot;

    [Header("Title Parts (optional)")]
    [Tooltip("★タイトルで出しておく案内([SHOOT THE TITLE])。撃ったら隠す")]
    [SerializeField] private GameObject shootHint;

    [Tooltip("★撃ったあとに出す表示([ACCEPT])")]
    [SerializeField] private GameObject acceptMark;

    [Tooltip("★[ACCEPT] を見せてから、バトルを始めるまでの時間(秒)")]
    [SerializeField, Min(0f)] private float acceptDuration = 1f;

    [Tooltip("タイトル画面の間は隠すもの(PlayerHUD など)")]
    [SerializeField] private GameObject[] hideOnTitle;

    [Header("Place In Front Of Player")]
    [Tooltip("★タイトルやボタンを、プレイヤーの目の前に自動で置くか(身長や立ち位置が違っても見えるように)")]
    [SerializeField] private bool placeInFrontOfPlayer = true;

    [Tooltip("プレイヤーの目(CenterEyeAnchor)。空なら Main Camera を使う")]
    [SerializeField] private Transform head;

    [Tooltip("目の前、何メートル先に置くか")]
    [SerializeField, Min(0.3f)] private float distance = 1.5f;

    [Tooltip("タイトルの高さ(目の高さから、上がプラス・下がマイナス。メートル)")]
    [SerializeField] private float titleHeight = 0f;

    [Tooltip("ボタン(やり直す・諦める・タイトルへ)の高さ(目の高さから。メートル)")]
    [SerializeField] private float menuHeight = -0.3f;

    [Tooltip("★表示している間、ゆっくり目の前についてくるか(ヘッドセットで見失わないように)")]
    [SerializeField] private bool followHead = true;

    [Tooltip("★ついてくる速さ(大きいほど速い)")]
    [SerializeField, Min(0.1f)] private float followSpeed = 2f;

    [Header("Timing (seconds)")]
    [Tooltip("画面が変わってから、ボタンが反応しない時間")]
    [SerializeField, Min(0f)] private float inputLockSeconds = 2f;

    [Tooltip("勝ち・負けが出てから、ボタンを出すまでの時間")]
    [SerializeField, Min(0f)] private float menuDelay = 1.5f;

    private void Start()
    {
        if (battleSequence == null)
        {
            battleSequence = FindAnyObjectByType<BattleSequence>();
        }
        if (battleSequence != null)
        {
            battleSequence.onAllCleared.AddListener(OnWin);
            battleSequence.onPlayerLost.AddListener(OnLose);
            // 敵が出てきたら(やり直したときなど)、ボタンは隠す
            battleSequence.onEnemyAppeared.AddListener(_ =>
            {
                SetActive(winMenuRoot, false);
                SetActive(loseMenuRoot, false);
            });
        }
        else
        {
            Debug.LogWarning($"{name}:Battle Sequence が見つかりません");
        }

        if (head == null && Camera.main != null)
        {
            head = Camera.main.transform;
        }

        StartCoroutine(ShowTitleAfterTracking());
    }

    /// <summary>ヘッドセットの位置が取れるまで待ってから、タイトルを出す</summary>
    private IEnumerator ShowTitleAfterTracking()
    {
        SetActive(titleRoot, false);
        yield return new WaitForSeconds(0.5f);

        // ★ヘッドセットの位置が取れる(目の高さが床より上になる)まで、最大3秒待つ
        float waited = 0f;
        while (head != null && head.position.y < 0.3f && waited < 3f && Application.platform == RuntimePlatform.Android)
        {
            waited += Time.deltaTime;
            yield return null;
        }
        ShowTitle();
    }

    private void Update()
    {
        if (!followHead || !placeInFrontOfPlayer || head == null)
        {
            return;
        }
        Follow(titleRoot, titleHeight);
        Follow(winMenuRoot, menuHeight);
        Follow(loseMenuRoot, menuHeight);
    }

    /// <summary>★表示している間、目の前の位置にゆっくり近づける</summary>
    private void Follow(GameObject target, float height)
    {
        if (target == null || !target.activeSelf)
        {
            return;
        }
        GetFrontPose(height, out Vector3 position, out Quaternion rotation);
        float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        target.transform.position = Vector3.Lerp(target.transform.position, position, t);
        target.transform.rotation = Quaternion.Slerp(target.transform.rotation, rotation, t);
    }

    private void GetFrontPose(float height, out Vector3 position, out Quaternion rotation)
    {
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (forward == Vector3.zero)
        {
            forward = Vector3.forward;
        }
        position = head.position + forward * distance + Vector3.up * height;
        rotation = Quaternion.LookRotation(forward);
    }

    // ─────────────────────────────────────────────
    // 画面の切り替え

    private void ShowTitle()
    {
        starting = false;
        SetActive(shootHint, true);
        SetActive(acceptMark, false);
        PlaceInFront(titleRoot, titleHeight);
        SetActive(titleRoot, true);
        SetActive(winMenuRoot, false);
        SetActive(loseMenuRoot, false);
        SetHideOnTitle(false);
        LockInput();
    }

    /// <summary>タイトルのロゴを撃ったとき:バトルを始める</summary>
    public void StartGame()
    {
        if (starting)
        {
            return;
        }
        starting = true;
        StartCoroutine(StartGameRoutine());
    }

    /// <summary>★[ACCEPT] を少し見せてから、バトルを始める</summary>
    private IEnumerator StartGameRoutine()
    {
        LockInput();
        SetActive(shootHint, false);
        SetActive(acceptMark, true);
        if (acceptMark != null && acceptDuration > 0f)
        {
            yield return new WaitForSeconds(acceptDuration);
        }

        SetActive(acceptMark, false);
        SetActive(titleRoot, false);
        SetHideOnTitle(true);
        if (battleSequence != null)
        {
            battleSequence.BeginBattle();
        }
    }

    /// <summary>「やり直す」を撃ったとき</summary>
    public void Retry()
    {
        SetActive(loseMenuRoot, false);
        LockInput();
        if (battleSequence != null)
        {
            battleSequence.Retry();
        }
    }

    /// <summary>「諦める」「タイトルへ」を撃ったとき:シーンを読み込み直してタイトルへ</summary>
    public void BackToTitle()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void OnWin()
    {
        StartCoroutine(ShowMenuLater(winMenuRoot));
    }

    private void OnLose()
    {
        StartCoroutine(ShowMenuLater(loseMenuRoot));
    }

    private IEnumerator ShowMenuLater(GameObject menu)
    {
        yield return new WaitForSeconds(menuDelay);
        PlaceInFront(menu, menuHeight);
        SetActive(menu, true);
        LockInput();
    }

    // ─────────────────────────────────────────────

    /// <summary>★プレイヤーの目の前(正面、決めた距離と高さ)に置いて、プレイヤーの方を向ける</summary>
    private void PlaceInFront(GameObject target, float height)
    {
        if (!placeInFrontOfPlayer || target == null || head == null)
        {
            return;
        }
        GetFrontPose(height, out Vector3 position, out Quaternion rotation);
        target.transform.position = position;
        target.transform.rotation = rotation;
    }

    private bool starting;

    private void LockInput()
    {
        MenuTarget.LockUntil = Time.time + inputLockSeconds;
    }

    private void SetHideOnTitle(bool visible)
    {
        if (hideOnTitle == null)
        {
            return;
        }
        foreach (GameObject target in hideOnTitle)
        {
            SetActive(target, visible);
        }
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null)
        {
            target.SetActive(active);
        }
    }
}