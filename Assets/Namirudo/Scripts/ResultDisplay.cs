using UnityEngine;

/// <summary>
/// 勝ち・負けを表示する(α版のテストプレイ用の仮のもの)。
/// 「WIN」「LOSE」の文字のオブジェクトを、最初は隠しておき、勝ち・負けが決まったら表示する。
///
/// つなぎ方(Inspectorで設定する):
///   ・プレイヤーの Health の「On Died」 → ShowLose
///   ・敵の Enemy Death の「On Death Finished」 → ShowWin
/// </summary>
public class ResultDisplay : MonoBehaviour
{
    [Tooltip("勝ったときに表示するオブジェクト(「WIN」の文字など)")]
    [SerializeField] private GameObject winObject;

    [Tooltip("負けたときに表示するオブジェクト(「LOSE」の文字など)")]
    [SerializeField] private GameObject loseObject;

    [Tooltip("Consoleにも「勝ち」「負け」と表示するか")]
    [SerializeField] private bool logToConsole = true;

    /// <summary>勝ち・負けがもう決まったか(先に決まったほうを優先する)</summary>
    public bool IsDecided { get; private set; }

    private void Awake()
    {
        SetActive(winObject, false);
        SetActive(loseObject, false);
    }

    /// <summary>勝ちを表示する</summary>
    public void ShowWin()
    {
        if (IsDecided)
        {
            return;
        }
        IsDecided = true;

        SetActive(winObject, true);
        if (logToConsole)
        {
            Debug.Log("勝ち!");
        }
    }

    /// <summary>負けを表示する</summary>
    public void ShowLose()
    {
        if (IsDecided)
        {
            return;
        }
        IsDecided = true;

        SetActive(loseObject, true);
        if (logToConsole)
        {
            Debug.Log("負け…");
        }
    }

    /// <summary>表示を消して、最初の状態に戻す(リトライ用)</summary>
    public void Hide()
    {
        IsDecided = false;
        SetActive(winObject, false);
        SetActive(loseObject, false);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null)
        {
            target.SetActive(active);
        }
    }
}
