using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 敵の技(指銃・ガード・溜め・大技)を決めて出す。EnemyAttack の代わり。
///
/// 流れ(1小節ごと):
///   ① 1拍目:この小節で出す技を決める(割合はInspectorで調整できる)
///   ② 2拍目:予兆を出す(大技の前だけ、などInspectorで選べる)
///   ③ 4拍目:BattleResolver(結果を決める仕組み)が、プレイヤーの技と比べて結果を決め、ApplyResult を呼ぶ
///
/// ハンドパワー:溜めで1ずつ増え、溜まったら一定の確率で大技を出す。
/// </summary>
[RequireComponent(typeof(Health))]
public class EnemyBrain : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [Tooltip("拍を知らせるメトロノーム")]
    [SerializeField] private BeatClock beatClock;

    [Header("Timing (beats)")]
    [Tooltip("何拍目に、この小節の技を決めるか")]
    [SerializeField, Range(1, 8)] private int decisionBeat = 1;

    [Tooltip("何拍目に予兆を出すか(プレイヤーの判定の時間より前にする)")]
    [SerializeField, Range(1, 8)] private int telegraphBeat = 2;

    [Tooltip("ゲーム開始直後、何も出さずに待つ小節の数")]
    [SerializeField, Min(0)] private int waitBarsAtStart = 2;

    [Header("Action Weights")]
    [Tooltip("指銃を出す割合(数字が大きいほど出やすい)")]
    [SerializeField, Min(0f)] private float fingerGunWeight = 50f;

    [Tooltip("ガードを出す割合")]
    [SerializeField, Min(0f)] private float guardWeight = 20f;

    [Tooltip("溜めを出す割合(ハンドパワーが満タンのときは出さない)")]
    [SerializeField, Min(0f)] private float chargeWeight = 30f;

    [Tooltip("ハンドパワーが溜まっているとき、大技を出す確率(0〜1)")]
    [SerializeField, Range(0f, 1f)] private float bigMoveChanceWhenReady = 0.7f;

    [Header("Smart (読み合い。強い敵用)")]
    [Tooltip("★プレイヤーのハンドパワー1つにつき、ガードの割合をこれだけ増やす(0なら増やさない)")]
    [SerializeField, Min(0f)] private float guardBonusPerPlayerHandPower = 0f;

    [Tooltip("★プレイヤーのハンドパワーが満タン(大技が撃てる)のとき、ガードの割合をさらにこれだけ増やす")]
    [SerializeField, Min(0f)] private float guardBonusWhenPlayerFull = 0f;

    [Tooltip("★自分のハンドパワーが満タンでも、溜めを出すか(オフなら満タンのときは溜めない)")]
    [SerializeField] private bool chargeEvenWhenFull = false;

    [Header("Opening Pattern (tutorial)")]
    [Tooltip("★最初に、この順番で技を出す(チュートリアル用)。全部出し終わったら、上の割合でランダムに出す。空ならはじめからランダム")]
    [SerializeField] private BattleAction[] openingPattern;

    [Header("Hand Power")]
    [Tooltip("大技に必要なハンドパワーの数")]
    [SerializeField, Min(1)] private int handPowerForBigMove = 3;

    [Tooltip("ハンドパワーの最大数")]
    [SerializeField, Min(1)] private int maxHandPower = 3;

    [Header("Damage (1 = half heart)")]
    [SerializeField, Min(0)] private int fingerGunDamage = DamageValues.FingerGun;
    [SerializeField, Min(0)] private int bigMoveDamage = DamageValues.BigMove;

    [Header("Telegraph")]
    [Tooltip("★予兆を出すか。ボス(マスターハンド)は外す")]
    [SerializeField] private bool useTelegraph = true;

    [Tooltip("指銃の前に予兆を出すか")]
    [SerializeField] private bool telegraphFingerGun = true;

    [Tooltip("ガードの前に予兆を出すか")]
    [SerializeField] private bool telegraphGuard = true;

    [Tooltip("溜めの前に予兆を出すか")]
    [SerializeField] private bool telegraphCharge = true;

    [Tooltip("大技の前に予兆を出すか")]
    [SerializeField] private bool telegraphBigMove = true;

    [Tooltip("★予兆を出す場所(敵の後ろ・縁など)。空なら敵の少し後ろ")]
    [SerializeField] private Transform telegraphPoint;

    [Tooltip("★技ごとの予兆のPrefab(見た目はもちよもさんが作る)。空の技は何も出さない")]
    [SerializeField] private GameObject telegraphFingerGunPrefab;
    [SerializeField] private GameObject telegraphGuardPrefab;
    [SerializeField] private GameObject telegraphChargePrefab;
    [SerializeField] private GameObject telegraphBigMovePrefab;

    [Tooltip("予兆を消すまでの最大の時間(秒)。技を出した時点でも消える")]
    [SerializeField, Min(0f)] private float telegraphLifetime = 2f;

    [Header("Animation")]
    [Tooltip("敵のAnimator(もちよもさんのPrefabに付いているもの)。★空なら子の中から自動で探す")]
    [SerializeField] private Animator animator;

    [Tooltip("指銃のときの合図(Trigger)の名前")]
    [SerializeField] private string attackTriggerName = "Attack";

    [Tooltip("大技のときの合図(Trigger)の名前")]
    [SerializeField] private string bigAttackTriggerName = "AttackBig";

    [Tooltip("★ガードのときの合図の名前(Animator にこの合図がない敵では、何もしない)")]
    [SerializeField] private string guardTriggerName = "Guard";

    [Tooltip("★溜めのときの合図の名前(Animator にこの合図がない敵では、何もしない)")]
    [SerializeField] private string chargeTriggerName = "Charge";

    [Header("Visual Effects (optional)")]
    [Tooltip("指銃を撃った瞬間に、敵の手元に出るエフェクト(Shot_Enemy)")]
    [SerializeField] private GameObject fingerGunEffectPrefab;

    [Tooltip("大技を撃った瞬間に、敵の手元に出るエフェクト(Shot_Enemy など)")]
    [SerializeField] private GameObject bigMoveEffectPrefab;

    [Tooltip("ガードのエフェクト(Guard_Enemy)")]
    [SerializeField] private GameObject guardEffectPrefab;

    [Tooltip("溜めのエフェクト(Charge_Enemy)")]
    [SerializeField] private GameObject chargeEffectPrefab;

    [Header("Enemy Shots (flying)")]
    [Tooltip("★プレイヤーに向かって飛ぶ、指銃の弾(Bullet_Enemy)")]
    [SerializeField] private GameObject fingerGunBulletPrefab;

    [Tooltip("★プレイヤーに向かって飛ぶ、大技の弾(Beam_Enemy)")]
    [SerializeField] private GameObject bigMoveBulletPrefab;

    [Tooltip("★プレイヤーに当たったときのエフェクト(Hit_Player)。目の前に出る")]
    [SerializeField] private GameObject playerHitEffectPrefab;

    [Tooltip("★弾の速さ(メートル/秒)")]
    [SerializeField, Min(0.1f)] private float shotSpeed = 8f;

    [Tooltip("★攻撃アニメーションが始まってから、弾が出るまでの時間(秒)。アニメーションの「撃つ瞬間」に合わせる")]
    [SerializeField, Min(0f)] private float shotDelay = 0f;

    [Tooltip("エフェクトを出す場所(敵の手の先など)。空なら敵の胸のあたり")]
    [SerializeField] private Transform effectPoint;

    [Tooltip("エフェクトを自動で消すまでの時間(秒)")]
    [SerializeField, Min(0f)] private float effectLifetime = 2f;

    [Header("Sounds (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip fingerGunSound;
    [SerializeField] private AudioClip bigMoveSound;
    [SerializeField] private AudioClip guardSound;
    [SerializeField] private AudioClip chargeSound;

    [Header("Events")]
    [Tooltip("技を決めたとき(1拍目)")]
    public UnityEvent<BattleAction> onActionDecided;

    [Tooltip("予兆を出したとき")]
    public UnityEvent<BattleAction> onTelegraph;

    [Tooltip("★予兆が終わったとき(技を出したとき、次の小節に入ったとき)")]
    public UnityEvent onTelegraphEnd;

    /// <summary>★予兆が始まったとき(スクリプト用。TelegraphGlow が使う)</summary>
    public event System.Action<BattleAction> TelegraphStarted;

    /// <summary>★予兆が終わったとき(スクリプト用。TelegraphGlow が使う)</summary>
    public event System.Action TelegraphEnded;

    /// <summary>★今、予兆を出しているか</summary>
    public bool IsTelegraphing { get; private set; }

    [Tooltip("ハンドパワーが変わったとき(引数:今の数, 最大数)")]
    public UnityEvent<int, int> onHandPowerChanged;

    // ===== 外から見られる状態 =====

    /// <summary>この小節で出す技</summary>
    public BattleAction CurrentAction { get; private set; }

    /// <summary>今のハンドパワー</summary>
    public int HandPower { get; private set; }

    public int MaxHandPower => maxHandPower;

    /// <summary>戦える状態か(倒れていない、止められていない)</summary>
    public bool CanFight => isActiveAndEnabled && selfHealth != null && !selfHealth.IsDead;

    private Health selfHealth;
    private int barCount;
    private int patternIndex;
    private GameObject currentTelegraph;

    // ===================================================================

    private void Awake()
    {
        selfHealth = GetComponent<Health>();

        // ★空なら、子の中から Animator を自動で探す
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }
    }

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
        CurrentAction = BattleAction.None;
        ClearTelegraph();
    }

    private PlayerActions player;

    private void Start()
    {
        onHandPowerChanged?.Invoke(HandPower, maxHandPower);
        player = FindAnyObjectByType<PlayerActions>();
    }

    private void OnBeat(int beatInBar)
    {
        if (beatInBar == 1)
        {
            barCount++;
            CurrentAction = BattleAction.None;
            ClearTelegraph();
        }

        // ① 技を決める
        if (beatInBar == decisionBeat)
        {
            Decide();
        }

        // ② 予兆
        if (beatInBar == telegraphBeat && ShouldTelegraph(CurrentAction))
        {
            Telegraph();
        }
    }

    // ─────────────────────────────────────────────
    // ① 技を決める

    private void Decide()
    {
        if (barCount <= waitBarsAtStart || !CanFight)
        {
            CurrentAction = BattleAction.None;
            return;
        }

        // ★最初は、決めた順番で技を出す(チュートリアル用)
        if (openingPattern != null && patternIndex < openingPattern.Length)
        {
            CurrentAction = openingPattern[patternIndex];
            patternIndex++;
            onActionDecided?.Invoke(CurrentAction);
            return;
        }

        // ハンドパワーが溜まっていたら、一定の確率で大技
        if (HandPower >= handPowerForBigMove && Random.value < bigMoveChanceWhenReady)
        {
            CurrentAction = BattleAction.BigMove;
        }
        else
        {
            CurrentAction = PickByWeight();
        }

        onActionDecided?.Invoke(CurrentAction);
    }

    private BattleAction PickByWeight()
    {
        float charge = HandPower >= maxHandPower && !chargeEvenWhenFull ? 0f : chargeWeight; // 満タンなら溜めない(設定でオン/オフ)

        // ★プレイヤーのハンドパワーが多いほど、ガードしやすくする(大技を警戒する)
        float guard = guardWeight;
        if (player != null)
        {
            guard += guardBonusPerPlayerHandPower * player.HandPower;
            if (player.HandPower >= player.MaxHandPower)
            {
                guard += guardBonusWhenPlayerFull;
            }
        }

        float total = fingerGunWeight + guard + charge;
        if (total <= 0f)
        {
            return BattleAction.None;
        }

        float roll = Random.value * total;
        if (roll < fingerGunWeight)
        {
            return BattleAction.FingerGun;
        }
        roll -= fingerGunWeight;
        if (roll < guard)
        {
            return BattleAction.Guard;
        }
        return BattleAction.Charge;
    }

    // ─────────────────────────────────────────────
    // ② 予兆

    private bool ShouldTelegraph(BattleAction action)
    {
        if (!useTelegraph)
        {
            return false;
        }
        switch (action)
        {
            case BattleAction.FingerGun: return telegraphFingerGun;
            case BattleAction.Guard: return telegraphGuard;
            case BattleAction.Charge: return telegraphCharge;
            case BattleAction.BigMove: return telegraphBigMove;
            default: return false;
        }
    }

    private void Telegraph()
    {
        Debug.Log($"{name} の予兆:{BattleActionNames.ToJapanese(CurrentAction)}が来る!");
        ClearTelegraph();

        // ★技ごとのPrefabを出す(見た目はPrefabに任せる)
        GameObject prefab = TelegraphPrefabFor(CurrentAction);
        if (prefab != null)
        {
            Vector3 position = telegraphPoint != null
                ? telegraphPoint.position
                : transform.position + Vector3.up - transform.forward * 0.5f;
            Quaternion rotation = telegraphPoint != null ? telegraphPoint.rotation : transform.rotation;

            // 敵の子にして、敵と一緒に動くようにする
            currentTelegraph = Instantiate(prefab, position, rotation, telegraphPoint != null ? telegraphPoint : transform);
            if (telegraphLifetime > 0f)
            {
                Destroy(currentTelegraph, telegraphLifetime);
            }
        }

        IsTelegraphing = true;
        TelegraphStarted?.Invoke(CurrentAction);
        onTelegraph?.Invoke(CurrentAction);
    }

    private GameObject TelegraphPrefabFor(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return telegraphFingerGunPrefab;
            case BattleAction.Guard: return telegraphGuardPrefab;
            case BattleAction.Charge: return telegraphChargePrefab;
            case BattleAction.BigMove: return telegraphBigMovePrefab;
            default: return null;
        }
    }

    private void ClearTelegraph()
    {
        if (currentTelegraph != null)
        {
            Destroy(currentTelegraph);
            currentTelegraph = null;
        }

        // ★予兆を出していたら「終わった」と知らせる
        if (IsTelegraphing)
        {
            IsTelegraphing = false;
            TelegraphEnded?.Invoke();
            onTelegraphEnd?.Invoke();
        }
    }

    // ─────────────────────────────────────────────
    // ③ 結果に合わせて技を出す(BattleResolver から4拍目に呼ぶ)

    /// <param name="attackLands">攻撃が通ったか(相殺・ガードされたときは false)</param>
    /// <param name="player">プレイヤーのHP</param>
    /// <param name="hitByPlayer">★プレイヤーの攻撃を受けたか(受けたら溜めは失敗する)</param>
    /// <param name="shot">★自分の攻撃がどうなったか(当たった・ガードされた・相殺された)</param>
    /// <param name="playerActions">プレイヤー(弾を飛ばす先)</param>
    /// <param name="player">プレイヤーのHP</param>
    /// <param name="hitByPlayer">★プレイヤーの攻撃を受けたか(受けたら溜めは失敗する)</param>
    /// <param name="stopPoint">★相殺されたときに、弾が消える場所</param>
    public void ApplyResult(ShotResult shot, PlayerActions playerActions, Health player, bool hitByPlayer, Vector3 stopPoint)
    {
        ClearTelegraph(); // ★技を出したら予兆を消す

        switch (CurrentAction)
        {
            case BattleAction.FingerGun:
                SetTrigger(attackTriggerName);
                SpawnEffect(fingerGunEffectPrefab, effectLifetime);
                PlaySound(fingerGunSound);
                StartCoroutine(FireShot(shot, fingerGunBulletPrefab, fingerGunDamage, playerActions, player, stopPoint));
                break;

            case BattleAction.BigMove:
                SetHandPower(HandPower - handPowerForBigMove);
                SetTrigger(bigAttackTriggerName);
                SpawnEffect(bigMoveEffectPrefab, effectLifetime);
                PlaySound(bigMoveSound);
                StartCoroutine(FireShot(shot, bigMoveBulletPrefab, bigMoveDamage, playerActions, player, stopPoint));
                break;

            case BattleAction.Charge:
                SetTrigger(chargeTriggerName);
                // ★攻撃を受けたら溜めは失敗(ハンドパワーは増えない)
                if (hitByPlayer)
                {
                    Debug.Log($"{name} は攻撃を受けて溜めに失敗…敵のハンドパワー:{HandPower} / {maxHandPower}");
                }
                else
                {
                    SetHandPower(HandPower + 1);
                    SpawnEffect(chargeEffectPrefab, effectLifetime);
                    PlaySound(chargeSound);
                    Debug.Log($"{name} が溜めた!敵のハンドパワー:{HandPower} / {maxHandPower}");
                }
                break;

            case BattleAction.Guard:
                SetTrigger(guardTriggerName);
                SpawnEffect(guardEffectPrefab, effectLifetime);
                PlaySound(guardSound);
                break;
        }
    }

    /// <summary>敵の弾を出す場所(エフェクトを出す場所と同じ)</summary>
    public Vector3 ShotOrigin => effectPoint != null ? effectPoint.position : transform.position + Vector3.up + transform.forward * 0.3f;

    /// <summary>★敵のガードが出る場所(プレイヤーの弾がここで止まる)</summary>
    public Vector3 GuardPoint => ShotOrigin + transform.forward * 0.5f;

    /// <summary>
    /// ★弾を飛ばす。当たるならプレイヤーの目の前まで飛んで、着いたらダメージ。
    /// ガードされたらバリアの位置で、相殺されたら真ん中で消える。
    /// </summary>
    private System.Collections.IEnumerator FireShot(ShotResult shot, GameObject bulletPrefab, int damage,
        PlayerActions playerActions, Health player, Vector3 stopPoint)
    {
        if (shotDelay > 0f)
        {
            yield return new WaitForSeconds(shotDelay);
        }

        Vector3 hitPoint = playerActions != null ? playerActions.HitPoint : ShotOrigin + transform.forward * 2f;
        Vector3 to = shot == ShotResult.Hit ? hitPoint
            : shot == ShotResult.Blocked && playerActions != null ? playerActions.GuardPoint
            : stopPoint;

        System.Action onArrive = null;
        GameObject arriveEffect = null;
        if (shot == ShotResult.Hit)
        {
            arriveEffect = playerHitEffectPrefab;
            onArrive = () =>
            {
                if (player != null)
                {
                    player.TakeDamage(damage);
                }
            };
        }

        // 弾のPrefabがなければ、すぐに着いたことにする
        if (bulletPrefab == null)
        {
            onArrive?.Invoke();
            if (arriveEffect != null)
            {
                GameObject effect = Instantiate(arriveEffect, to, transform.rotation);
                if (effectLifetime > 0f)
                {
                    Destroy(effect, effectLifetime);
                }
            }
            yield break;
        }

        VisualShot.Fire(bulletPrefab, ShotOrigin, to, shotSpeed, arriveEffect, effectLifetime, onArrive);
    }

    private void SetHandPower(int value)
    {
        HandPower = Mathf.Clamp(value, 0, maxHandPower);
        onHandPowerChanged?.Invoke(HandPower, maxHandPower);
    }

    private void SetTrigger(string triggerName)
    {
        if (animator == null || string.IsNullOrEmpty(triggerName))
        {
            return;
        }

        // ★その合図が Animator にあるときだけ出す(ない敵で、警告が出続けないようにする)
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == triggerName)
            {
                animator.SetTrigger(triggerName);
                return;
            }
        }
    }

    private void SpawnEffect(GameObject prefab, float lifetime)
    {
        if (prefab == null)
        {
            return;
        }

        Vector3 position = effectPoint != null ? effectPoint.position : transform.position + Vector3.up;
        GameObject effect = Instantiate(prefab, position, transform.rotation);
        VisualShot.MakeVisualOnly(effect); // ★当たり判定があっても外す(敵が自分に当てないように)
        if (lifetime > 0f)
        {
            Destroy(effect, lifetime);
        }
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }
}