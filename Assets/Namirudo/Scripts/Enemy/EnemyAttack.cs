using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 敵の攻撃(α版:単純な攻撃1種類)。
/// BeatClock の拍を聞いて、決めた拍(初期値は4拍目)に攻撃し、プレイヤーのHPを減らす。
///
/// 自動で見つけるもの(Inspectorで空のままでOK):
///   ・BeatClock:シーンにあるものを探す
///   ・プレイヤーのHP:タグが「Player」のオブジェクトに付いている Health を探す
/// </summary>
public class EnemyAttack : MonoBehaviour
{
    [Header("つなぐもの(空なら自動で探す)")]
    [Tooltip("拍を知らせるメトロノーム")]
    [SerializeField] private BeatClock beatClock;

    [Tooltip("プレイヤーのHP。空なら、タグが「Player」のオブジェクトから探す")]
    [SerializeField] private Health playerHealth;

    [Header("攻撃のタイミング")]
    [Tooltip("何拍目に攻撃するか")]
    [SerializeField, Range(1, 8)] private int attackBeat = 4;

    [Tooltip("何小節に1回攻撃するか(1なら毎小節)")]
    [SerializeField, Min(1)] private int attackEveryBars = 1;

    [Tooltip("ゲーム開始直後、攻撃せずに待つ小節の数")]
    [SerializeField, Min(0)] private int waitBarsAtStart = 2;

    [Header("ダメージ")]
    [Tooltip("与えるダメージ(単位。1 = ハート0.5)")]
    [SerializeField, Min(0)] private int damage = DamageValues.FingerGun;

    [Header("攻撃のアニメーション")]
    [Tooltip("敵のAnimator(もちよもさんのPrefabに付いているもの)。空なら合図は出さない")]
    [SerializeField] private Animator animator;

    [Tooltip("攻撃アニメーションを始める合図(Trigger)の名前")]
    [SerializeField] private string attackTriggerName = "Attack";

    [Header("攻撃のエフェクト(なくてもOK)")]
    [Tooltip("攻撃したときに出すエフェクトのPrefab")]
    [SerializeField] private GameObject attackEffectPrefab;

    [Tooltip("エフェクトを出す場所(敵の手の先など)。空なら敵の胸のあたり")]
    [SerializeField] private Transform effectPoint;

    [Tooltip("エフェクトを自動で消すまでの時間(秒)")]
    [SerializeField, Min(0f)] private float effectLifetime = 2f;

    [Header("攻撃の音(なくてもOK)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip attackSound;

    [Header("イベント")]
    [Tooltip("攻撃したとき")]
    public UnityEvent onAttack;

    [Tooltip("プレイヤーにガードで防がれたとき")]
    public UnityEvent onBlocked;

    private Health selfHealth;
    private PlayerActions playerActions;
    private int barCount;

    private void Awake()
    {
        selfHealth = GetComponent<Health>();
    }

    private void OnEnable()
    {
        // 空なら自動で探す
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

    private void Start()
    {
        // プレイヤーのHPは、全員の準備が終わったあと(Start)に探す
        if (playerHealth == null)
        {
            playerHealth = FindPlayerHealth();
        }

        if (playerHealth != null)
        {
            Debug.Log($"{name}:プレイヤーのHPを見つけました({playerHealth.name})");
        }
        else
        {
            Debug.LogWarning($"{name}:プレイヤーの Health が見つかりません。Camera Rig に Health が付いているか、タグが「Player」か確認してください");
        }
    }

    /// <summary>
    /// プレイヤーのHPを探す。
    ///   1. タグが「Player」のオブジェクト(とその親・子)に付いている Health
    ///   2. 見つからなければ、敵ではない Health(Enemy Death が付いていないもの)
    /// </summary>
    private Health FindPlayerHealth()
    {
        foreach (GameObject obj in GameObject.FindGameObjectsWithTag("Player"))
        {
            Health found = obj.GetComponentInParent<Health>();
            if (found == null)
            {
                found = obj.GetComponentInChildren<Health>();
            }
            if (found != null && found != selfHealth)
            {
                return found;
            }
        }

        foreach (Health candidate in FindObjectsByType<Health>(FindObjectsSortMode.None))
        {
            if (candidate != selfHealth && candidate.GetComponent<EnemyDeath>() == null)
            {
                return candidate;
            }
        }

        return null;
    }

    private void OnDisable()
    {
        if (beatClock != null)
        {
            beatClock.Beat -= OnBeat;
        }
    }

    private void OnBeat(int beatInBar)
    {
        // 小節を数える
        if (beatInBar == 1)
        {
            barCount++;
        }

        if (beatInBar != attackBeat)
        {
            return;
        }

        // 最初の数小節は待つ
        if (barCount <= waitBarsAtStart)
        {
            return;
        }

        // 何小節に1回か
        if ((barCount - waitBarsAtStart - 1) % attackEveryBars != 0)
        {
            return;
        }

        // 自分かプレイヤーが倒れていたら攻撃しない
        if (selfHealth != null && selfHealth.IsDead)
        {
            return;
        }
        if (playerHealth == null)
        {
            playerHealth = FindPlayerHealth();
        }
        if (playerHealth == null || playerHealth.IsDead)
        {
            return;
        }

        Attack();
    }

    /// <summary>攻撃する</summary>
    public void Attack()
    {
        // アニメーション
        if (animator != null && !string.IsNullOrEmpty(attackTriggerName))
        {
            animator.SetTrigger(attackTriggerName);
        }

        // エフェクト(プレイヤーのほうを向けて出す)
        if (attackEffectPrefab != null)
        {
            Vector3 position = effectPoint != null
                ? effectPoint.position
                : transform.position + Vector3.up * 1f;

            Quaternion rotation = transform.rotation;
            if (playerHealth != null)
            {
                Vector3 toPlayer = playerHealth.transform.position - position;
                if (toPlayer.sqrMagnitude > 0.0001f)
                {
                    rotation = Quaternion.LookRotation(toPlayer);
                }
            }

            GameObject effect = Instantiate(attackEffectPrefab, position, rotation);
            if (effectLifetime > 0f)
            {
                Destroy(effect, effectLifetime);
            }
        }

        // 音
        if (audioSource != null && attackSound != null)
        {
            audioSource.PlayOneShot(attackSound);
        }

        onAttack?.Invoke();

        // プレイヤーがガードしていたら、ダメージを与えない
        if (playerActions == null)
        {
            playerActions = FindAnyObjectByType<PlayerActions>();
        }
        if (playerActions != null && playerActions.IsGuarding)
        {
            Debug.Log($"{name} の攻撃!→ ガードで防いだ");
            onBlocked?.Invoke();
            return;
        }

        // ダメージ
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
            Debug.Log($"{name} の攻撃!プレイヤーのHP:ハート{playerHealth.CurrentHearts}");
        }
    }

    // 再生中に、コンポーネント右上の「⋮」メニューから試せる(調整用)
    [ContextMenu("テスト:今すぐ攻撃する")]
    private void TestAttack()
    {
        Attack();
    }
}