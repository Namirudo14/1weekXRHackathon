using System.Collections;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// プレイヤーの技(指銃・ガード・溜め・大技)を判定して実行する。
///
/// 流れ(1小節ごと):
///   ① 判定の時間(初期値 2.5〜3.5拍)の間に、決めた秒数以上ポーズを続けたら、その技を「成功」にする
///   ② 判定の時間が終わったら、成功した技の中から1つを選ぶ(優先順位:ガード > 溜め > 大技 > 指銃)
///   ③ 4拍目に、BattleResolver(結果を決める仕組み)が敵の技と比べて結果を決め、ApplyResult を呼ぶ
///
/// ポーズの形(Interaction SDKの部品で判定する):
///   ・指銃:親指を伸ばし、中指・薬指・小指を握る(人差し指は見ない)+その手を敵に向ける
///   ・ガード:両手ともパー+両方の手のひらが前を向いている
///   ・溜め:両手ともパー+手のひらが前を向いていない+両手が近い
///   ・大技:右手を敵に向ける(形は自由)+ハンドパワーが溜まっている
///
/// テスト用のキー(ヘッドセットなし):
///   スペース=右手の指銃、Q=左手の指銃、G=ガード、C=溜め、B=大技
/// </summary>
public class PlayerActions : MonoBehaviour
{
    // ─────────────────────────────────────────────
    [Header("References (auto if empty)")]
    [Tooltip("拍を知らせるメトロノーム")]
    [SerializeField] private BeatClock beatClock;

    [Tooltip("頭の位置(Camera Rig の CenterEyeAnchor)。空ならメインカメラ")]
    [SerializeField] private Transform head;

    [Tooltip("左手の位置(Camera Rig の LeftHandAnchor)")]
    [SerializeField] private Transform leftHand;

    [Tooltip("右手の位置(Camera Rig の RightHandAnchor)")]
    [SerializeField] private Transform rightHand;

    // ─────────────────────────────────────────────
    [Header("Pose Recognition (drag Interaction SDK objects)")]
    [Tooltip("左手の指銃の形(Shape Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object leftFingerGunShape;

    [Tooltip("右手の指銃の形(Shape Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object rightFingerGunShape;

    [Tooltip("左手のパーの形(Shape Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object leftOpenHandShape;

    [Tooltip("右手のパーの形(Shape Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object rightOpenHandShape;

    [Tooltip("左手の手のひらが前を向いているか(Transform Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object leftPalmForward;

    [Tooltip("右手の手のひらが前を向いているか(Transform Recognizer Active State)")]
    [SerializeField, Interface(typeof(IActiveState))] private Object rightPalmForward;

    // ─────────────────────────────────────────────
    [Header("Judge Timing (beats)")]
    [Tooltip("ポーズを受け付け始める位置(拍)。2.5なら2拍目と3拍目のちょうど間から")]
    [SerializeField, Range(1f, 4.99f)] private float judgeWindowStart = 2.5f;

    [Tooltip("ポーズの受け付けを終える位置(拍)。ここで技が決まる")]
    [SerializeField, Range(1f, 4.99f)] private float judgeWindowEnd = 3.5f;

    [Tooltip("何拍目に技を出すか")]
    [SerializeField, Range(1, 8)] private int actionBeat = 4;

    // ─────────────────────────────────────────────
    [Header("Hold Time to Recognize (seconds)")]
    [Tooltip("指銃のポーズを何秒続けたら成功にするか")]
    [SerializeField, Min(0f)] private float fingerGunHoldTime = 0.15f;

    [Tooltip("ガードのポーズを何秒続けたら成功にするか")]
    [SerializeField, Min(0f)] private float guardHoldTime = 0.2f;

    [Tooltip("溜めのポーズを何秒続けたら成功にするか")]
    [SerializeField, Min(0f)] private float chargeHoldTime = 0.3f;

    [Tooltip("大技のポーズを何秒続けたら成功にするか")]
    [SerializeField, Min(0f)] private float bigMoveHoldTime = 0.6f;

    [Tooltip("★ポーズが一瞬途切れても、この秒数以内に戻れば「続いている」とみなす(手の認識のちらつき対策)")]
    [SerializeField, Min(0f)] private float poseGraceTime = 0.12f;

    // ─────────────────────────────────────────────
    [Header("Aim")]
    [Tooltip("肩から手への向きと、肩から敵への向きのずれが、何度以内なら「敵に向けている」とするか")]
    [SerializeField, Range(1f, 60f)] private float aimAngle = 20f;

    [Tooltip("肩の位置(頭からのずれ、メートル)。X は右肩の場合。左肩は自動で左右反転する")]
    [SerializeField] private Vector3 shoulderOffset = new Vector3(0.15f, -0.25f, 0f);

    [Tooltip("腕をどれだけ伸ばしたら構えたとみなすか(肩から手までの距離、メートル)")]
    [SerializeField, Min(0f)] private float minArmReach = 0.25f;

    [Tooltip("敵のどこを狙うか(敵の足元からのずれ)。体の真ん中なら (0, 1, 0) など")]
    [SerializeField] private Vector3 targetOffset = new Vector3(0f, 1f, 0f);

    [Tooltip("弾の狙いをどれだけ敵に寄せるか(当たり判定つきの弾のとき)。0=手の向きどおり、1=必ず敵へ")]
    [SerializeField, Range(0f, 1f)] private float aimAssist = 0.5f;

    // ─────────────────────────────────────────────
    [Header("Charge")]
    [Tooltip("溜めのとき、両手の距離が何メートル以上なら認める")]
    [SerializeField, Min(0f)] private float chargeHandDistanceMin = 0.05f;

    [Tooltip("溜めのとき、両手の距離が何メートル以下なら認める")]
    [SerializeField, Min(0f)] private float chargeHandDistanceMax = 0.4f;

    // ─────────────────────────────────────────────
    [Header("Hand Power")]
    [Tooltip("大技に必要なハンドパワーの数")]
    [SerializeField, Min(1)] private int handPowerForBigMove = 3;

    [Tooltip("ハンドパワーの最大数")]
    [SerializeField, Min(1)] private int maxHandPower = 3;

    [Tooltip("ハンドパワーが溜まっているとき、右手の指銃も大技にするか。外すと、指銃の形のときは指銃を優先する(Big Move Excludes Finger Gun を外したときだけ関係する)")]
    [SerializeField] private bool bigMoveOverridesRightFingerGun = false;

    // ─────────────────────────────────────────────
    // ★大技のポーズ:下の条件を満たせば、あとはプレイヤーの好きなポーズでOK
    [Header("Big Move Pose (free pose + conditions)")]
    [Tooltip("★条件1:右手を前に出して、敵に向けていること(ビームの照準に使う)")]
    [SerializeField] private bool bigMoveRequiresAim = true;

    [Tooltip("★条件2(空でもよい):右手の形の条件。例:「人差し指が伸びている」だけを決めた Shape を入れる。空なら形は自由")]
    [SerializeField, Interface(typeof(IActiveState))] private Object rightBigMoveShape;

    [Tooltip("★条件3:指銃の形ではないこと(指銃と混ざらないようにする)")]
    [SerializeField] private bool bigMoveExcludesFingerGun = true;

    [Tooltip("★両手の大技(かめはめ波など)を使えるようにするか。ハンドパワーが満タンのとき、両手を近づけて手のひらを前に向けると、ガードではなく大技になる")]
    [SerializeField] private bool allowTwoHandBigMove = true;

    [Tooltip("★両手の大技とみなす、両手の距離(メートル)。これより離れていればガード")]
    [SerializeField, Min(0f)] private float twoHandBigMoveMaxDistance = 0.2f;

    // ─────────────────────────────────────────────
    [Header("Damage (1 = half heart)")]
    [SerializeField, Min(0)] private int fingerGunDamage = DamageValues.FingerGun;
    [SerializeField, Min(0)] private int bigMoveDamage = DamageValues.BigMove;

    // ─────────────────────────────────────────────
    [Header("Visual Effects")]
    [Tooltip("指銃の弾のPrefab")]
    [SerializeField] private GameObject bulletPrefab;

    [Tooltip("大技の弾(ビームなど)のPrefab")]
    [SerializeField] private GameObject bigMovePrefab;

    [Tooltip("敵に当たったときのエフェクトのPrefab")]
    [SerializeField] private GameObject impactPrefab;

    [Tooltip("★撃った瞬間に手元に出るエフェクト(Shot_Player)")]
    [SerializeField] private GameObject muzzleEffectPrefab;

    [Tooltip("★ガードされたときや相殺されたときの、見た目だけの弾の速さ(メートル/秒)")]
    [SerializeField, Min(0.1f)] private float visualShotSpeed = 12f;

    [Tooltip("★ガードのエフェクト(バリア)のPrefab。自分の目の前に出る")]
    [SerializeField] private GameObject guardEffectPrefab;

    [Tooltip("★ガードのエフェクトを出す位置(目からの距離。メートル)")]
    [SerializeField, Min(0f)] private float guardEffectDistance = 0.5f;

    [Tooltip("★溜めのエフェクト(オーラ)のPrefab。両手の間に出る")]
    [SerializeField] private GameObject chargeEffectPrefab;

    [Tooltip("弾が敵に届くまでの時間(秒)")]
    [SerializeField, Min(0.01f)] private float bulletTravelTime = 0.15f;

    [Tooltip("エフェクトを自動で消すまでの時間(秒)")]
    [SerializeField, Min(0f)] private float effectLifetime = 2f;

    // ─────────────────────────────────────────────
    [Header("Sounds (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip fingerGunSound;
    [SerializeField] private AudioClip bigMoveSound;
    [SerializeField] private AudioClip guardSound;
    [SerializeField] private AudioClip chargeSound;

    [Tooltip("★ハンドパワーが満タンになったときの音(charge_max)")]
    [SerializeField] private AudioClip chargeMaxSound;

    [Tooltip("★判定の時間に、技のポーズが認識できたときの音(rhythm_success)")]
    [SerializeField] private AudioClip judgeSuccessSound;

    [Tooltip("★判定の時間に、どの技のポーズも認識できなかったときの音(rhythm_failed)")]
    [SerializeField] private AudioClip judgeFailedSound;

    [Tooltip("★失敗の音を鳴らすか(うるさく感じたらオフ)")]
    [SerializeField] private bool playJudgeFailedSound = true;

    // ─────────────────────────────────────────────
    [Header("Debug Display (optional)")]
    [Tooltip("左手の指銃の形を認識したら表示するもの(小さな球など)")]
    [SerializeField] private GameObject leftFingerGunMarker;

    [Tooltip("右手の指銃の形を認識したら表示するもの(小さな球など)")]
    [SerializeField] private GameObject rightFingerGunMarker;

    [Tooltip("今の判定の状態を表示する文字(TextMeshPro)")]
    [SerializeField] private TMP_Text debugText;

    // ─────────────────────────────────────────────
    [Header("Test Keys (without headset)")]
    [SerializeField] private bool useKeyboard = true;
#if ENABLE_INPUT_SYSTEM
    [SerializeField] private Key rightFingerGunKey = Key.Space;
    [SerializeField] private Key leftFingerGunKey = Key.Q;
    [SerializeField] private Key guardKey = Key.G;
    [SerializeField] private Key chargeKey = Key.C;
    [SerializeField] private Key bigMoveKey = Key.B;
#endif

    // ─────────────────────────────────────────────
    [Header("Events")]
    [Tooltip("技が決まったとき(判定の時間の終わり)")]
    public UnityEvent<BattleAction> onActionDecided;

    [Tooltip("技を出したとき(4拍目)")]
    public UnityEvent<BattleAction> onActionPerformed;

    [Tooltip("ハンドパワーが変わったとき(引数:今の数, 最大数)。溜めゲージの表示に使う")]
    public UnityEvent<int, int> onHandPowerChanged;

    // ===== 外から見られる状態 =====

    /// <summary>この小節で出す技(判定の時間が終わるまでは None)</summary>
    public BattleAction CurrentAction { get; private set; }

    /// <summary>この小節でガードしているか(敵の攻撃を防ぐ)</summary>
    public bool IsGuarding => CurrentAction == BattleAction.Guard;

    /// <summary>今のハンドパワー</summary>
    public int HandPower { get; private set; }

    // ===== 内部の状態 =====

    // 今この瞬間のポーズ(続けた秒数を数える元)
    private bool rawLeftFingerGun, rawRightFingerGun, rawGuard, rawCharge, rawBigMove;
    private bool rawLeftFingerGunShape, rawRightFingerGunShape;

    // 続けている秒数
    private float leftFingerGunHeld, rightFingerGunHeld, guardHeld, chargeHeld, bigMoveHeld;

    // ★ポーズが途切れてからの時間(ちらつき対策)
    private float leftFingerGunMissing, rightFingerGunMissing, guardMissing, chargeMissing, bigMoveMissing;

    // この小節で成功したか
    private bool leftFingerGunOk, rightFingerGunOk, guardOk, chargeOk, bigMoveOk;
    private bool decidedThisBar;

    // キーボード
    private bool keyLeftFingerGun, keyRightFingerGun, keyGuard, keyCharge, keyBigMove;

    // 狙う敵
    private Health target;
    private float nextTargetSearchTime;

    // ===================================================================

    private void OnEnable()
    {
        if (beatClock == null)
        {
            beatClock = FindAnyObjectByType<BeatClock>();
        }
        if (beatClock != null)
        {
            beatClock.Beat += OnBeat;
        }
        else
        {
            Debug.LogWarning($"{name}:BeatClock が見つかりません。シーンに BeatClock を置いてください");
        }
    }

    private void OnDisable()
    {
        if (beatClock != null)
        {
            beatClock.Beat -= OnBeat;
        }
    }

    private void Start()
    {
        if (head == null && Camera.main != null)
        {
            head = Camera.main.transform;
        }
        onHandPowerChanged?.Invoke(HandPower, maxHandPower);
    }

    private void Update()
    {
        ReadKeyboard();
        UpdateTarget();
        ReadPoses();
        UpdateHoldTimes(Time.deltaTime);
        UpdateMarkers();

        if (beatClock != null && beatClock.IsRunning)
        {
            float beat = beatClock.BeatInBar;

            // ① 判定の時間内に、決めた秒数以上続けていたら成功
            if (beat >= judgeWindowStart && beat <= judgeWindowEnd)
            {
                if (leftFingerGunHeld >= fingerGunHoldTime) leftFingerGunOk = true;
                if (rightFingerGunHeld >= fingerGunHoldTime) rightFingerGunOk = true;
                if (guardHeld >= guardHoldTime) guardOk = true;
                if (chargeHeld >= chargeHoldTime) chargeOk = true;
                if (bigMoveHeld >= bigMoveHoldTime) bigMoveOk = true;
            }

            // ② 判定の時間が終わったら、技を決める
            if (!decidedThisBar && beat > judgeWindowEnd && beat < actionBeat)
            {
                Decide();
            }
        }

        UpdateDebugText();
    }

    // ─────────────────────────────────────────────
    // ポーズを読む

    private void ReadPoses()
    {
        bool leftAim = IsAiming(leftHand, -1f);
        bool rightAim = IsAiming(rightHand, 1f);

        rawLeftFingerGunShape = IsActive(leftFingerGunShape);
        rawRightFingerGunShape = IsActive(rightFingerGunShape);

        bool leftOpen = IsActive(leftOpenHandShape);
        bool rightOpen = IsActive(rightOpenHandShape);
        bool leftPalmFwd = IsActive(leftPalmForward);
        bool rightPalmFwd = IsActive(rightPalmForward);

        // 指銃:形+その手を敵に向けている
        rawLeftFingerGun = (rawLeftFingerGunShape && leftAim) || keyLeftFingerGun;
        rawRightFingerGun = (rawRightFingerGunShape && rightAim) || keyRightFingerGun;

        // 両手の距離
        float handDistance = float.MaxValue;
        if (leftHand != null && rightHand != null)
        {
            handDistance = Vector3.Distance(leftHand.position, rightHand.position);
        }

        // ガードの形:両手パー+両方の手のひらが前
        bool guardPose = leftOpen && rightOpen && leftPalmFwd && rightPalmFwd;

        // ★両手の大技(かめはめ波など):ハンドパワー満タン+ガードの形+両手が近い+両手の真ん中を敵に向けている
        bool twoHandBigMove = false;
        if (allowTwoHandBigMove && guardPose && HandPower >= handPowerForBigMove
            && handDistance <= twoHandBigMoveMaxDistance)
        {
            Vector3 middle = (leftHand.position + rightHand.position) * 0.5f;
            twoHandBigMove = !bigMoveRequiresAim || IsAimingFrom(middle, 0f);
        }

        // ガード:ガードの形(両手の大技になっているときは除く)
        rawGuard = (guardPose && !twoHandBigMove) || keyGuard;

        // 溜め:両手パー+手のひらが前を向いていない+両手が近い
        bool handsClose = handDistance >= chargeHandDistanceMin && handDistance <= chargeHandDistanceMax;
        rawCharge = (leftOpen && rightOpen && !leftPalmFwd && !rightPalmFwd && handsClose) || keyCharge;

        // ★片手の大技:条件を満たしていれば、あとは好きなポーズでOK
        //   条件1:右手を敵に向けている(オンのとき)
        //   条件2:右手の形の条件を満たしている(欄が空なら形は自由)
        //   条件3:右手が指銃の形ではない(オンのとき)
        //   条件4:ガードの形ではない
        bool oneHandBigMove =
            (!bigMoveRequiresAim || rightAim) &&
            (rightBigMoveShape == null || IsActive(rightBigMoveShape)) &&
            (!bigMoveExcludesFingerGun || !rawRightFingerGunShape) &&
            !guardPose;
        rawBigMove = oneHandBigMove || twoHandBigMove || keyBigMove;
    }

    private void UpdateHoldTimes(float deltaTime)
    {
        Track(rawLeftFingerGun, ref leftFingerGunHeld, ref leftFingerGunMissing, deltaTime);
        Track(rawRightFingerGun, ref rightFingerGunHeld, ref rightFingerGunMissing, deltaTime);
        Track(rawGuard, ref guardHeld, ref guardMissing, deltaTime);
        Track(rawCharge, ref chargeHeld, ref chargeMissing, deltaTime);
        Track(rawBigMove, ref bigMoveHeld, ref bigMoveMissing, deltaTime);
    }

    /// <summary>
    /// ★ポーズを続けた時間を数える。
    /// 一瞬途切れても、poseGraceTime 以内に戻れば数え直さない(ちらつき対策)。
    /// </summary>
    private void Track(bool on, ref float held, ref float missing, float deltaTime)
    {
        if (on)
        {
            held += deltaTime;
            missing = 0f;
        }
        else
        {
            missing += deltaTime;
            if (missing > poseGraceTime)
            {
                held = 0f;
            }
        }
    }

    private static bool IsActive(Object state)
    {
        return state is IActiveState activeState && activeState.Active;
    }

    /// <summary>
    /// その手を敵に向けているか。
    /// 肩から手への向きと、肩から敵への向きが、aimAngle 度以内ならOK。
    /// </summary>
    private bool IsAiming(Transform hand, float side)
    {
        return hand != null && IsAimingFrom(hand.position, side);
    }

    /// <summary>
    /// その位置(手、または両手の真ん中)を敵に向けているか。
    /// side:右手=1、左手=-1、両手の真ん中=0(胸の真ん中から見る)
    /// </summary>
    /// <summary>
    /// ★指銃の形の手で、その場所を指しているか(タイトル画面などのボタン用)
    /// </summary>
    /// <param name="point">狙う場所</param>
    /// <param name="maxAngle">どのくらいずれていても「指している」とみなすか(度)</param>
    public bool IsFingerGunPointingAt(Vector3 point, float maxAngle)
    {
        if (head == null)
        {
            return false;
        }
        return (rawRightFingerGunShape && IsPointingAt(rightHand, 1f, point, maxAngle))
            || (rawLeftFingerGunShape && IsPointingAt(leftHand, -1f, point, maxAngle));
    }

    private bool IsPointingAt(Transform hand, float side, Vector3 point, float maxAngle)
    {
        if (hand == null)
        {
            return false;
        }
        Vector3 shoulder = head.TransformPoint(new Vector3(shoulderOffset.x * side, shoulderOffset.y, shoulderOffset.z));
        Vector3 toHand = hand.position - shoulder;
        if (toHand.magnitude < minArmReach)
        {
            return false;
        }
        return Vector3.Angle(toHand, point - shoulder) <= maxAngle;
    }

    private bool IsAimingFrom(Vector3 handPosition, float side)
    {
        if (head == null || target == null)
        {
            return false;
        }

        Vector3 shoulder = head.TransformPoint(new Vector3(shoulderOffset.x * side, shoulderOffset.y, shoulderOffset.z));
        Vector3 toHand = handPosition - shoulder;
        if (toHand.magnitude < minArmReach)
        {
            return false;
        }

        Vector3 toTarget = target.transform.TransformPoint(targetOffset) - shoulder;
        return Vector3.Angle(toHand, toTarget) <= aimAngle;
    }

    private void ReadKeyboard()
    {
        keyLeftFingerGun = keyRightFingerGun = keyGuard = keyCharge = keyBigMove = false;

#if ENABLE_INPUT_SYSTEM
        if (!useKeyboard || Keyboard.current == null)
        {
            return;
        }
        Keyboard k = Keyboard.current;
        keyRightFingerGun = k[rightFingerGunKey].isPressed;
        keyLeftFingerGun = k[leftFingerGunKey].isPressed;
        keyGuard = k[guardKey].isPressed;
        keyCharge = k[chargeKey].isPressed;
        keyBigMove = k[bigMoveKey].isPressed;
#endif
    }

    // ─────────────────────────────────────────────
    // ② 技を決める

    private void Decide()
    {
        decidedThisBar = true;

        bool fingerGunOk = leftFingerGunOk || rightFingerGunOk;
        bool canBigMove = bigMoveOk && HandPower >= handPowerForBigMove;

        if (guardOk)
        {
            CurrentAction = BattleAction.Guard;
        }
        else if (chargeOk)
        {
            CurrentAction = BattleAction.Charge;
        }
        else if (canBigMove && (bigMoveOverridesRightFingerGun || !fingerGunOk))
        {
            CurrentAction = BattleAction.BigMove;
        }
        else if (fingerGunOk)
        {
            CurrentAction = BattleAction.FingerGun;
        }
        else
        {
            CurrentAction = BattleAction.None;
        }

        Debug.Log($"判定:{ActionName(CurrentAction)}");

        // ★判定の音:ポーズが認識できたら成功の音、できなかったら失敗の音
        if (CurrentAction != BattleAction.None)
        {
            PlaySound(judgeSuccessSound);
        }
        else if (playJudgeFailedSound)
        {
            PlaySound(judgeFailedSound);
        }

        onActionDecided?.Invoke(CurrentAction);
    }

    // ─────────────────────────────────────────────
    // ③ 技を出す

    private void OnBeat(int beatInBar)
    {
        // 次の小節のためにリセットする(4拍目の結果が出たあと、次の小節の1拍目で消す)
        if (beatInBar == 1)
        {
            ResetBar();
        }
    }

    /// <summary>
    /// ★次の敵と戦う前に、ハンドパワーを0にして、技の判定もリセットする(BattleSequence から呼ぶ)
    /// </summary>
    public void ResetForBattle()
    {
        SetHandPower(0);
        ResetBar();
    }

    private void ResetBar()
    {
        CurrentAction = BattleAction.None;
        decidedThisBar = false;
        leftFingerGunOk = rightFingerGunOk = guardOk = chargeOk = bigMoveOk = false;
    }

    /// <summary>
    /// この小節の技がまだ決まっていなければ、今すぐ決める(BattleResolver から呼ぶ)。
    /// </summary>
    public BattleAction EnsureDecided()
    {
        if (!decidedThisBar)
        {
            Decide();
        }
        return CurrentAction;
    }

    /// <summary>
    /// ③ 結果に合わせて技を出す(BattleResolver から4拍目に呼ぶ)。
    /// </summary>
    /// <param name="shot">★自分の攻撃がどうなったか(当たった・ガードされた・相殺された)</param>
    /// <param name="hitByEnemy">★敵の攻撃を受けたか(受けたら溜めは失敗する)</param>
    /// <param name="stopPoint">★ガードされた/相殺されたときに、弾が消える場所</param>
    public void ApplyResult(ShotResult shot, bool hitByEnemy, Vector3 stopPoint)
    {
        BattleAction action = CurrentAction;

        switch (action)
        {
            case BattleAction.FingerGun:
            {
                // 右手が成功していれば右手から、そうでなければ左手から撃つ
                Transform hand = rightFingerGunOk ? rightHand : leftHand;
                float side = rightFingerGunOk ? 1f : -1f;
                Attack(shot, hand, side, fingerGunDamage, bulletPrefab, fingerGunSound, stopPoint);
                break;
            }

            case BattleAction.BigMove:
                SetHandPower(HandPower - handPowerForBigMove);
                Attack(shot, rightHand, 1f, bigMoveDamage, bigMovePrefab != null ? bigMovePrefab : bulletPrefab, bigMoveSound, stopPoint);
                break;

            case BattleAction.Charge:
                // ★攻撃を受けたら溜めは失敗(ハンドパワーは増えない)
                if (hitByEnemy)
                {
                    Debug.Log($"攻撃を受けて溜めに失敗…自分のハンドパワー:{HandPower} / {maxHandPower}");
                }
                else
                {
                    // ★満タンになるときは、溜めの音の代わりに満タンの音(charge_max)だけを鳴らす(重ならないように)
                    bool becomesFull = HandPower + 1 >= maxHandPower && HandPower < maxHandPower && chargeMaxSound != null;
                    SetHandPower(HandPower + 1);
                    if (!becomesFull)
                    {
                        PlaySound(chargeSound);
                    }
                    SpawnChargeEffect();
                    Debug.Log($"溜め!自分のハンドパワー:{HandPower} / {maxHandPower}");
                }
                break;

            case BattleAction.Guard:
                PlaySound(guardSound);
                SpawnGuardEffect();
                break;
        }

        onActionPerformed?.Invoke(action);
    }

    /// <summary>
    /// ★攻撃する。当たるなら当たり判定つきの弾、ガード・相殺なら見た目だけの弾を、止まる場所まで飛ばす
    /// </summary>
    private void Attack(ShotResult shot, Transform hand, float side, int damage, GameObject prefab, AudioClip sound, Vector3 stopPoint)
    {
        SpawnMuzzleEffect(hand);

        if (shot == ShotResult.Hit)
        {
            Shoot(hand, side, damage, prefab, sound);
            return;
        }

        // ガードされた・相殺された:見た目だけの弾を、止まる場所まで飛ばす
        PlaySound(sound);
        VisualShot.Fire(prefab, GetHandPosition(hand), stopPoint, visualShotSpeed, null, effectLifetime, null);
    }

    /// <summary>★撃った瞬間のエフェクトを手元に出す</summary>
    private void SpawnMuzzleEffect(Transform hand)
    {
        if (muzzleEffectPrefab == null || hand == null)
        {
            return;
        }
        Vector3 from = GetHandPosition(hand);
        Vector3 to = target != null ? target.transform.TransformPoint(targetOffset) : from + (head != null ? head.forward : Vector3.forward);
        GameObject effect = Instantiate(muzzleEffectPrefab, from, Quaternion.LookRotation(to - from));
        if (effectLifetime > 0f)
        {
            Destroy(effect, effectLifetime);
        }
    }

    /// <summary>★敵の弾が当たる場所(顔の少し前・下)</summary>
    public Vector3 HitPoint
    {
        get
        {
            if (head == null)
            {
                return transform.position + Vector3.up * 1.4f;
            }
            return head.position + FlatForward() * 0.35f - Vector3.up * 0.15f;
        }
    }

    /// <summary>★ガードのバリアが出る場所(敵の弾がここで止まる)</summary>
    public Vector3 GuardPoint => head != null ? head.position + FlatForward() * guardEffectDistance : HitPoint;

    private Vector3 FlatForward()
    {
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        return forward == Vector3.zero ? head.forward : forward;
    }

    /// <summary>★ガードのバリアを、目の前に出す</summary>
    private void SpawnGuardEffect()
    {
        if (guardEffectPrefab == null || head == null)
        {
            return;
        }
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (forward == Vector3.zero)
        {
            forward = head.forward;
        }
        Vector3 position = head.position + forward * guardEffectDistance;
        GameObject effect = Instantiate(guardEffectPrefab, position, Quaternion.LookRotation(forward));
        if (effectLifetime > 0f)
        {
            Destroy(effect, effectLifetime);
        }
    }

    /// <summary>★溜めのオーラを、両手の間に出す</summary>
    private void SpawnChargeEffect()
    {
        if (chargeEffectPrefab == null)
        {
            return;
        }
        Vector3 position;
        if (leftHand != null && rightHand != null)
        {
            position = (leftHand.position + rightHand.position) * 0.5f;
        }
        else if (head != null)
        {
            position = head.position + head.forward * 0.4f - Vector3.up * 0.3f;
        }
        else
        {
            return;
        }
        GameObject effect = Instantiate(chargeEffectPrefab, position, Quaternion.identity);
        if (effectLifetime > 0f)
        {
            Destroy(effect, effectLifetime);
        }
    }

    /// <summary>ハンドパワーの最大数</summary>
    public int MaxHandPower => maxHandPower;

    /// <summary>★判定の時間の始まり(何拍目から)</summary>
    public float JudgeWindowStart => judgeWindowStart;

    /// <summary>★判定の時間の終わり(何拍目まで)</summary>
    public float JudgeWindowEnd => judgeWindowEnd;

    /// <summary>★この小節の技がもう決まったか</summary>
    public bool IsDecidedThisBar => decidedThisBar;

    /// <summary>
    /// ★今この瞬間に、どの技のポーズになっているか(表示用。優先順位はガード>溜め>大技>指銃)
    /// </summary>
    public BattleAction LivePose
    {
        get
        {
            if (rawGuard) return BattleAction.Guard;
            if (rawCharge) return BattleAction.Charge;
            if (rawBigMove && HandPower >= handPowerForBigMove) return BattleAction.BigMove;
            if (rawLeftFingerGun || rawRightFingerGun) return BattleAction.FingerGun;
            return BattleAction.None;
        }
    }

    /// <summary>★大技の構えがどこまで進んだか(0〜1)。UIで「溜まっていく輪」などを見せるのに使う</summary>
    public float BigMoveHoldProgress =>
        HandPower >= handPowerForBigMove && bigMoveHoldTime > 0f ? Mathf.Clamp01(bigMoveHeld / bigMoveHoldTime) : 0f;

    private void SetHandPower(int value)
    {
        int before = HandPower;
        HandPower = Mathf.Clamp(value, 0, maxHandPower);
        onHandPowerChanged?.Invoke(HandPower, maxHandPower);

        // ★満タンになった瞬間に音を鳴らす
        if (before < maxHandPower && HandPower >= maxHandPower)
        {
            PlaySound(chargeMaxSound);
        }
    }

    /// <summary>
    /// 弾を撃つ。
    ///   ・弾のPrefabに Projectile が付いていれば、狙った方向に飛ばして、当たったらダメージ
    ///   ・付いていなければ、撃った瞬間にダメージを与えて、見た目だけ敵まで飛ばす
    /// </summary>
    /// <param name="side">右手なら 1、左手なら -1</param>
    private void Shoot(Transform hand, float side, int damage, GameObject projectilePrefab, AudioClip sound)
    {
        if (target == null)
        {
            Debug.Log("撃ったけど、敵がいない");
            return;
        }

        PlaySound(sound);

        Vector3 from = GetHandPosition(hand);
        Vector3 to = target.transform.TransformPoint(targetOffset);

        // 当たり判定つきの弾
        if (projectilePrefab != null && projectilePrefab.GetComponent<Projectile>() != null)
        {
            Vector3 toTargetDirection = (to - from).normalized;
            Vector3 direction = toTargetDirection;

            // 手を敵に向けているなら、手の向きと敵の方向の間に飛ばす(Aim Assist で調整)
            if (IsAiming(hand, side))
            {
                Vector3 shoulder = head.TransformPoint(new Vector3(shoulderOffset.x * side, shoulderOffset.y, shoulderOffset.z));
                Vector3 aimDirection = (hand.position - shoulder).normalized;
                direction = Vector3.Slerp(aimDirection, toTargetDirection, aimAssist);
            }

            GameObject projectile = Instantiate(projectilePrefab, from, Quaternion.LookRotation(direction));
            projectile.GetComponent<Projectile>().Launch(direction, damage, impactPrefab);
            Debug.Log($"{ActionName(CurrentAction)}!弾を発射");
            return;
        }

        // 当たり判定のない弾(または弾なし):撃った瞬間にダメージ
        Health hitTarget = target;
        hitTarget.TakeDamage(damage);
        Debug.Log($"{ActionName(CurrentAction)}!敵のHP:ハート{hitTarget.CurrentHearts}");

        StartCoroutine(ProjectileRoutine(projectilePrefab, from, to));
    }

    private IEnumerator ProjectileRoutine(GameObject prefab, Vector3 from, Vector3 to)
    {
        GameObject projectile = null;
        if (prefab != null)
        {
            projectile = Instantiate(prefab, from, Quaternion.LookRotation(to - from));
        }

        float elapsed = 0f;
        while (elapsed < bulletTravelTime)
        {
            if (projectile != null)
            {
                projectile.transform.position = Vector3.Lerp(from, to, elapsed / bulletTravelTime);
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (projectile != null)
        {
            Destroy(projectile);
        }

        if (impactPrefab != null)
        {
            GameObject impact = Instantiate(impactPrefab, to, Quaternion.LookRotation(from - to));
            if (effectLifetime > 0f)
            {
                Destroy(impact, effectLifetime);
            }
        }
    }

    private Vector3 GetHandPosition(Transform hand)
    {
        if (hand != null)
        {
            return hand.position;
        }
        if (head != null)
        {
            return head.position + head.forward * 0.3f - head.up * 0.2f;
        }
        return transform.position;
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }

    // ─────────────────────────────────────────────
    // 狙う敵を探す(倒れていない敵のうち、最初に見つかったもの)

    private void UpdateTarget()
    {
        bool targetGone = target == null || target.IsDead || !target.gameObject.activeInHierarchy;
        if (!targetGone && Time.time < nextTargetSearchTime)
        {
            return;
        }
        nextTargetSearchTime = Time.time + 0.5f;

        target = null;
        foreach (EnemyDeath enemy in FindObjectsByType<EnemyDeath>(FindObjectsSortMode.None))
        {
            if (enemy.IsDying)
            {
                continue;
            }
            Health health = enemy.GetComponent<Health>();
            if (health != null && !health.IsDead)
            {
                target = health;
                return;
            }
        }
    }

    // ─────────────────────────────────────────────
    // 実機での確認用

    private void UpdateMarkers()
    {
        if (leftFingerGunMarker != null)
        {
            leftFingerGunMarker.SetActive(rawLeftFingerGunShape);
        }
        if (rightFingerGunMarker != null)
        {
            rightFingerGunMarker.SetActive(rawRightFingerGunShape);
        }
    }

    private void UpdateDebugText()
    {
        if (debugText == null)
        {
            return;
        }

        // 標準のフォントは日本語が表示できないので、英語で表示する
        float beat = beatClock != null ? beatClock.BeatInBar : 0f;
        debugText.text =
            $"Beat: {beat:0.0}\n" +
            $"Gun  L:{Mark(rawLeftFingerGun)} R:{Mark(rawRightFingerGun)}\n" +
            $"Guard:{Mark(rawGuard)} Charge:{Mark(rawCharge)} Big:{Mark(rawBigMove)}\n" +
            $"HandPower: {HandPower}/{maxHandPower}\n" +
            $"Action: {CurrentAction}";
    }

    private static string Mark(bool on) => on ? "O" : "-";

    private static string ActionName(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return "指銃";
            case BattleAction.Guard: return "ガード";
            case BattleAction.Charge: return "溜め";
            case BattleAction.BigMove: return "大技";
            default: return "なし";
        }
    }
}