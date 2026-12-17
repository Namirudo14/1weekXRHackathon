using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// じゃんけんの結果を決める仕組み。GameManager に1つだけ置く。
/// 4拍目に、プレイヤーの技と敵の技を比べて、結果表どおりに「どちらの攻撃が通るか」を決める。
///
/// 結果表のルール:
///   ・同じ攻撃どうし(指銃と指銃、大技と大技)は相殺(どちらも通らない)
///   ・指銃 < 大技(ぶつかったら大技だけ通る)
///   ・ガードは、指銃も大技も完全に防ぐ
///   ・溜め・ガード・何もしない、の相手には攻撃が通る(ガード以外)
///   ・★溜めは、相手の攻撃(指銃・大技)が当たったら失敗する(ハンドパワーが増えない)
/// </summary>
public class BattleResolver : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [Tooltip("拍を知らせるメトロノーム")]
    [SerializeField] private BeatClock beatClock;

    [Tooltip("プレイヤーの技(Camera Rig の Player Actions)")]
    [SerializeField] private PlayerActions playerActions;

    [Tooltip("プレイヤーのHP(Camera Rig の Health)")]
    [SerializeField] private Health playerHealth;

    [Tooltip("勝ち・負けの表示。勝ち負けが決まったら、結果を出すのをやめる")]
    [SerializeField] private ResultDisplay resultDisplay;

    [Header("Timing")]
    [Tooltip("何拍目に結果を出すか")]
    [SerializeField, Range(1, 8)] private int actionBeat = 4;

    [Header("Clash (相殺)")]
    [Tooltip("★攻撃どうしがぶつかったときに、真ん中に出るエフェクト(相殺エフェクト)")]
    [SerializeField] private GameObject clashEffectPrefab;

    [Tooltip("★相殺エフェクトを出すまでの時間(秒)。弾が真ん中に着くころに合わせる")]
    [SerializeField, Min(0f)] private float clashEffectDelay = 0.15f;

    [Tooltip("★ぶつかる場所。0=プレイヤー側、1=敵側、0.5=真ん中")]
    [SerializeField, Range(0f, 1f)] private float clashPosition = 0.5f;

    [SerializeField, Min(0f)] private float clashEffectLifetime = 2f;

    [Header("Events")]
    [Tooltip("結果が出たとき(引数:プレイヤーの技, 敵の技)")]
    public UnityEvent<BattleAction, BattleAction> onResolved;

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
            Debug.LogWarning($"{name}:BeatClock が見つかりません");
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
        if (playerActions == null)
        {
            playerActions = FindAnyObjectByType<PlayerActions>();
        }
        if (playerHealth == null && playerActions != null)
        {
            playerHealth = playerActions.GetComponent<Health>();
        }
        if (resultDisplay == null)
        {
            resultDisplay = FindAnyObjectByType<ResultDisplay>();
        }

        if (playerActions == null)
        {
            Debug.LogWarning($"{name}:Player Actions が見つかりません");
        }
        if (playerHealth == null)
        {
            Debug.LogWarning($"{name}:プレイヤーの Health が見つかりません(Player Actions と同じオブジェクトに付けてください)");
        }
    }

    private void OnBeat(int beatInBar)
    {
        if (beatInBar != actionBeat || playerActions == null)
        {
            return;
        }

        // 勝ち負けが決まっていたら、もう結果を出さない
        if (resultDisplay != null && resultDisplay.IsDecided)
        {
            return;
        }
        if (playerHealth != null && playerHealth.IsDead)
        {
            return;
        }

        EnemyBrain enemy = FindCurrentEnemy();

        BattleAction playerAction = playerActions.EnsureDecided();
        BattleAction enemyAction = enemy != null ? enemy.CurrentAction : BattleAction.None;

        bool playerLands = AttackLands(playerAction, enemyAction);
        bool enemyLands = AttackLands(enemyAction, playerAction);

        Debug.Log($"自分:{BattleActionNames.ToJapanese(playerAction)} vs 敵:{BattleActionNames.ToJapanese(enemyAction)} → {Describe(playerAction, enemyAction, playerLands, enemyLands)}");

        // ★攻撃どうしがぶつかる場所(プレイヤーの目の前と、敵の手元の間)
        Vector3 playerSide = playerActions.HitPoint;
        Vector3 enemySide = enemy != null ? enemy.ShotOrigin : playerSide + Vector3.forward * 2f;
        Vector3 clashPoint = Vector3.Lerp(playerSide, enemySide, clashPosition);

        ShotResult playerShot = ShotFor(playerAction, enemyAction, playerLands);
        ShotResult enemyShot = ShotFor(enemyAction, playerAction, enemyLands);

        // 結果に合わせて、両方の技を出す
        if (enemy != null)
        {
            // ★プレイヤーの攻撃が当たったら、敵の溜めは失敗
            enemy.ApplyResult(enemyShot, playerActions, playerHealth, playerLands, clashPoint);
        }
        // ★敵の攻撃が当たったら、自分の溜めは失敗。ガードされた弾は敵のガードの位置で、相殺された弾は真ん中で消える
        Vector3 playerStop = playerShot == ShotResult.Blocked && enemy != null ? enemy.GuardPoint : clashPoint;
        playerActions.ApplyResult(playerShot, enemyLands, playerStop);

        // ★攻撃どうしがぶつかったら、真ん中に相殺エフェクト
        if (AttackLevel(playerAction) > 0 && AttackLevel(enemyAction) > 0 && clashEffectPrefab != null)
        {
            StartCoroutine(SpawnClashEffect(clashPoint));
        }

        onResolved?.Invoke(playerAction, enemyAction);
    }

    // ─────────────────────────────────────────────
    // 結果表

    /// <summary>★攻撃がどうなったか</summary>
    private static ShotResult ShotFor(BattleAction attacker, BattleAction defender, bool lands)
    {
        if (AttackLevel(attacker) == 0) return ShotResult.NoAttack;
        if (lands) return ShotResult.Hit;
        if (defender == BattleAction.Guard) return ShotResult.Blocked;
        return ShotResult.Clashed;
    }

    private System.Collections.IEnumerator SpawnClashEffect(Vector3 position)
    {
        if (clashEffectDelay > 0f)
        {
            yield return new WaitForSeconds(clashEffectDelay);
        }
        GameObject effect = Instantiate(clashEffectPrefab, position, Quaternion.identity);
        if (clashEffectLifetime > 0f)
        {
            Destroy(effect, clashEffectLifetime);
        }
    }

    /// <summary>攻撃の強さ。指銃=1、大技=2、攻撃でないもの=0</summary>
    private static int AttackLevel(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return 1;
            case BattleAction.BigMove: return 2;
            default: return 0;
        }
    }

    /// <summary>attacker の攻撃が、defender に通るか</summary>
    public static bool AttackLands(BattleAction attacker, BattleAction defender)
    {
        int attack = AttackLevel(attacker);
        if (attack == 0)
        {
            return false; // そもそも攻撃していない
        }
        if (defender == BattleAction.Guard)
        {
            return false; // ガードは全部防ぐ
        }

        int counter = AttackLevel(defender);
        if (counter > 0)
        {
            return attack > counter; // 攻撃どうし:同じなら相殺、強いほうだけ通る
        }
        return true; // 溜め・何もしない相手には通る
    }

    private static string Describe(BattleAction player, BattleAction enemy, bool playerLands, bool enemyLands)
    {
        int p = AttackLevel(player);
        int e = AttackLevel(enemy);

        if (p > 0 && e > 0 && p == e)
        {
            return "相殺";
        }

        string text = "";
        if (playerLands) text += "自分の攻撃が当たる ";
        if (enemyLands) text += "敵の攻撃が当たる ";
        if (p > 0 && !playerLands) text += enemy == BattleAction.Guard ? "自分の攻撃は防がれた " : "自分の攻撃は負けた ";
        if (e > 0 && !enemyLands) text += player == BattleAction.Guard ? "敵の攻撃を防いだ " : "敵の攻撃は負けた ";
        if (player == BattleAction.Charge) text += enemyLands ? "自分の溜めは失敗 " : "自分が溜まる ";
        if (enemy == BattleAction.Charge) text += playerLands ? "敵の溜めは失敗 " : "敵が溜まる ";

        return text.Length > 0 ? text.Trim() : "何も起きない";
    }

    /// <summary>今戦っている敵(倒れていない、最初に見つかったもの)</summary>
    private EnemyBrain FindCurrentEnemy()
    {
        foreach (EnemyBrain enemy in FindObjectsByType<EnemyBrain>(FindObjectsSortMode.None))
        {
            if (enemy.CanFight)
            {
                return enemy;
            }
        }
        return null;
    }
}
