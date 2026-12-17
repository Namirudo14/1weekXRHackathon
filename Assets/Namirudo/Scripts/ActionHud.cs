using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// プレイヤーの目の前に出す「拍」と「技」の表示。PlayerHUD(Canvas)の中に置く。
///
/// 表示するもの(どれも空でもOK。入れたものだけ動く):
///   ・拍のマーク(4つ):今の拍が光る
///   ・判定中のマーク:ポーズを判定している間(2.5〜3.5拍目)だけ出る(「今!」の合図)
///   ・技アイコン:今どの技のポーズになっているか。決まったら、はっきり表示する
///   ・大技の輪:大技の構えが、どこまで溜まったか(一周したら撃てる)
/// </summary>
public class ActionHud : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [SerializeField] private BeatClock beatClock;
    [SerializeField] private PlayerActions playerActions;

    [Header("Beat Dots (4)")]
    [Tooltip("拍のマーク。1拍目から順に4つ入れる(Image)")]
    [SerializeField] private Image[] beatDots;

    [SerializeField] private Color dotOffColor = new Color(1f, 1f, 1f, 0.25f);
    [SerializeField] private Color dotOnColor = Color.white;

    [Tooltip("★3拍目(ポーズを判定する拍)の光り方")]
    [SerializeField] private Color dotJudgeColor = new Color(0.3f, 0.9f, 1f, 1f);

    [Tooltip("4拍目(技が出る拍)の光り方")]
    [SerializeField] private Color dotActionColor = new Color(1f, 0.85f, 0.2f, 1f);

    [Header("Judge Window")]
    [Tooltip("判定中(ポーズを取るタイミング)だけ表示するもの(Image や文字など、何でもOK)")]
    [SerializeField] private GameObject judgeIndicator;

    [Header("Action Icon (from もちよも)")]
    [Tooltip("技アイコンを表示する Image")]
    [SerializeField] private Image actionIcon;

    [SerializeField] private Sprite fingerGunIcon;  // Icon_FingerGun
    [SerializeField] private Sprite bigMoveIcon;    // Icon_Beam
    [SerializeField] private Sprite chargeIcon;     // Icon_Charge
    [SerializeField] private Sprite guardIcon;      // Icon_Guard

    [Tooltip("まだ決まっていない(ポーズ中の)ときの濃さ")]
    [SerializeField, Range(0f, 1f)] private float candidateAlpha = 0.45f;

    [Tooltip("決まったときに、アイコンを大きくする倍率")]
    [SerializeField, Min(1f)] private float decidedScale = 1.2f;

    [Header("Big Move Ring")]
    [Tooltip("大技の構えの輪(Image の Image Type を Filled、Fill Method を Radial 360 にしたもの)")]
    [SerializeField] private Image bigMoveRing;

    private Vector3 iconBaseScale = Vector3.one;

    private void Start()
    {
        if (beatClock == null) beatClock = FindAnyObjectByType<BeatClock>();
        if (playerActions == null) playerActions = FindAnyObjectByType<PlayerActions>();
        if (actionIcon != null) iconBaseScale = actionIcon.rectTransform.localScale;
    }

    private void Update()
    {
        float beat = beatClock != null ? beatClock.BeatInBar : 0f;
        UpdateBeatDots(beat);
        UpdateJudgeIndicator(beat);
        UpdateActionIcon();
        UpdateBigMoveRing();
    }

    private void UpdateBeatDots(float beat)
    {
        if (beatDots == null)
        {
            return;
        }
        int current = Mathf.FloorToInt(beat); // 1〜4(止まっているときは0)
        for (int i = 0; i < beatDots.Length; i++)
        {
            if (beatDots[i] == null)
            {
                continue;
            }
            bool on = i + 1 == current;
            bool isActionBeat = i == beatDots.Length - 1;
            bool isJudgeBeat = i == beatDots.Length - 2;
            Color onColor = isActionBeat ? dotActionColor : isJudgeBeat ? dotJudgeColor : dotOnColor;
            beatDots[i].color = on ? onColor : dotOffColor;
        }
    }

    private void UpdateJudgeIndicator(float beat)
    {
        if (judgeIndicator == null || playerActions == null)
        {
            return;
        }
        bool inWindow = beat >= playerActions.JudgeWindowStart && beat <= playerActions.JudgeWindowEnd;
        if (judgeIndicator.activeSelf != inWindow)
        {
            judgeIndicator.SetActive(inWindow);
        }
    }

    private void UpdateActionIcon()
    {
        if (actionIcon == null || playerActions == null)
        {
            return;
        }

        // 決まっていれば決まった技、決まっていなければ今のポーズ
        bool decided = playerActions.IsDecidedThisBar && playerActions.CurrentAction != BattleAction.None;
        BattleAction action = decided ? playerActions.CurrentAction : playerActions.LivePose;
        Sprite sprite = IconFor(action);

        actionIcon.enabled = sprite != null;
        if (sprite == null)
        {
            return;
        }

        actionIcon.sprite = sprite;
        Color c = actionIcon.color;
        c.a = decided ? 1f : candidateAlpha;
        actionIcon.color = c;
        actionIcon.rectTransform.localScale = decided ? iconBaseScale * decidedScale : iconBaseScale;
    }

    private void UpdateBigMoveRing()
    {
        if (bigMoveRing == null || playerActions == null)
        {
            return;
        }
        float progress = playerActions.BigMoveHoldProgress;
        bigMoveRing.enabled = progress > 0f;
        bigMoveRing.fillAmount = progress;
    }

    private Sprite IconFor(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return fingerGunIcon;
            case BattleAction.BigMove: return bigMoveIcon;
            case BattleAction.Charge: return chargeIcon;
            case BattleAction.Guard: return guardIcon;
            default: return null;
        }
    }
}