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

    /// <summary>ヘッドセットの位置が取れるまで少し待ってから、タイトルを出す</summary>
    private IEnumerator ShowTitleAfterTracking()
    {
        SetActive(titleRoot, false);
        yield return new WaitForSeconds(0.5f);
        ShowTitle();
    }

    // ─────────────────────────────────────────────
    // 画面の切り替え

    private void ShowTitle()
    {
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
        SetActive(titleRoot, false);
        SetHideOnTitle(true);
        LockInput();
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
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (forward == Vector3.zero)
        {
            forward = Vector3.forward;
        }
        target.transform.position = head.position + forward * distance + Vector3.up * height;
        target.transform.rotation = Quaternion.LookRotation(forward);
    }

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