using System.Collections;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>プレイヤーが出す技</summary>
public enum PlayerAction
{
    None,
    FingerGun,
    Guard,
    Charge,
    BigMove,
}

/// <summary>
/// プレイヤーの技(指銃・ガード・溜め・大技)を判定して実行する。
///
/// 流れ(1小節ごと):
///   ① 判定の時間(初期値 2.5〜3.5拍)の間に、決めた秒数以上ポーズを続けたら、その技を「成功」にする
///   ② 判定の時間が終わったら、成功した技の中から1つを選ぶ(優先順位:ガード > 溜め > 大技 > 指銃)
///   ③ 4拍目に技を実行する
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
    [SerializeField, Min(0f)] private float bigMoveHoldTime = 0.3f;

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

    [Tooltip("ハンドパワーが溜まっているとき、右手の指銃も大技にするか。外すと、指銃の形のときは指銃を優先する")]
    [SerializeField] private bool bigMoveOverridesRightFingerGun = true;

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
    public UnityEvent<PlayerAction> onActionDecided;

    [Tooltip("技を出したとき(4拍目)")]
    public UnityEvent<PlayerAction> onActionPerformed;

    [Tooltip("ハンドパワーが変わったとき(引数:今の数, 最大数)。溜めゲージの表示に使う")]
    public UnityEvent<int, int> onHandPowerChanged;

    // ===== 外から見られる状態 =====

    /// <summary>この小節で出す技(判定の時間が終わるまでは None)</summary>
    public PlayerAction CurrentAction { get; private set; }

    /// <summary>この小節でガードしているか(敵の攻撃を防ぐ)</summary>
    public bool IsGuarding => CurrentAction == PlayerAction.Guard;

    /// <summary>今のハンドパワー</summary>
    public int HandPower { get; private set; }

    // ===== 内部の状態 =====

    // 今この瞬間のポーズ(続けた秒数を数える元)
    private bool rawLeftFingerGun, rawRightFingerGun, rawGuard, rawCharge, rawBigMove;
    private bool rawLeftFingerGunShape, rawRightFingerGunShape;

    // 続けている秒数
    private float leftFingerGunHeld, rightFingerGunHeld, guardHeld, chargeHeld, bigMoveHeld;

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

        // ガード:両手パー+両方の手のひらが前
        bool guardPose = leftOpen && rightOpen && leftPalmFwd && rightPalmFwd;
        rawGuard = guardPose || keyGuard;

        // 溜め:両手パー+手のひらが前を向いていない+両手が近い
        bool handsClose = false;
        if (leftHand != null && rightHand != null)
        {
            float distance = Vector3.Distance(leftHand.position, rightHand.position);
            handsClose = distance >= chargeHandDistanceMin && distance <= chargeHandDistanceMax;
        }
        rawCharge = (leftOpen && rightOpen && !leftPalmFwd && !rightPalmFwd && handsClose) || keyCharge;

        // 大技:右手を敵に向けている(形は自由)
        rawBigMove = rightAim || keyBigMove;
    }

    private void UpdateHoldTimes(float deltaTime)
    {
        leftFingerGunHeld = rawLeftFingerGun ? leftFingerGunHeld + deltaTime : 0f;
        rightFingerGunHeld = rawRightFingerGun ? rightFingerGunHeld + deltaTime : 0f;
        guardHeld = rawGuard ? guardHeld + deltaTime : 0f;
        chargeHeld = rawCharge ? chargeHeld + deltaTime : 0f;
        bigMoveHeld = rawBigMove ? bigMoveHeld + deltaTime : 0f;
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
        if (hand == null || head == null || target == null)
        {
            return false;
        }

        Vector3 shoulder = head.TransformPoint(new Vector3(shoulderOffset.x * side, shoulderOffset.y, shoulderOffset.z));
        Vector3 toHand = hand.position - shoulder;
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
            CurrentAction = PlayerAction.Guard;
        }
        else if (chargeOk)
        {
            CurrentAction = PlayerAction.Charge;
        }
        else if (canBigMove && (bigMoveOverridesRightFingerGun || !fingerGunOk))
        {
            CurrentAction = PlayerAction.BigMove;
        }
        else if (fingerGunOk)
        {
            CurrentAction = PlayerAction.FingerGun;
        }
        else
        {
            CurrentAction = PlayerAction.None;
        }

        Debug.Log($"判定:{ActionName(CurrentAction)}");
        onActionDecided?.Invoke(CurrentAction);
    }

    // ─────────────────────────────────────────────
    // ③ 技を出す

    private void OnBeat(int beatInBar)
    {
        if (beatInBar == actionBeat)
        {
            if (!decidedThisBar)
            {
                Decide();
            }
            Perform(CurrentAction);
        }

        // 次の小節のためにリセットする(ガードは次の小節の1拍目まで続く)
        if (beatInBar == 1)
        {
            ResetBar();
        }
    }

    private void ResetBar()
    {
        CurrentAction = PlayerAction.None;
        decidedThisBar = false;
        leftFingerGunOk = rightFingerGunOk = guardOk = chargeOk = bigMoveOk = false;
    }

    private void Perform(PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.FingerGun:
                // 右手が成功していれば右手から、そうでなければ左手から撃つ
                Shoot(rightFingerGunOk ? rightHand : leftHand, rightFingerGunOk ? 1f : -1f, fingerGunDamage, bulletPrefab, fingerGunSound);
                break;

            case PlayerAction.BigMove:
                SetHandPower(HandPower - handPowerForBigMove);
                Shoot(rightHand, 1f, bigMoveDamage, bigMovePrefab != null ? bigMovePrefab : bulletPrefab, bigMoveSound);
                break;

            case PlayerAction.Charge:
                SetHandPower(HandPower + 1);
                PlaySound(chargeSound);
                Debug.Log($"溜め!ハンドパワー:{HandPower} / {maxHandPower}");
                break;

            case PlayerAction.Guard:
                // 防ぐ処理は、敵の攻撃(EnemyAttack)のほうで IsGuarding を見て行う
                PlaySound(guardSound);
                break;
        }

        onActionPerformed?.Invoke(action);
    }

    private void SetHandPower(int value)
    {
        HandPower = Mathf.Clamp(value, 0, maxHandPower);
        onHandPowerChanged?.Invoke(HandPower, maxHandPower);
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

    private static string ActionName(PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.FingerGun: return "指銃";
            case PlayerAction.Guard: return "ガード";
            case PlayerAction.Charge: return "溜め";
            case PlayerAction.BigMove: return "大技";
            default: return "なし";
        }
    }
}