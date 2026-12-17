using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// HPを管理する。敵にもプレイヤーにも同じものを付けて使う。
/// ハート0.5を1単位とした整数で管理する(ハート5 = 10単位)。
/// </summary>
public class Health : MonoBehaviour
{
    /// <summary>ハート1つあたりの単位数</summary>
    public const int UnitsPerHeart = 2;

    [Tooltip("最大HP(ハートの数)。0.5刻みで設定できる。敵=5、プレイヤー=6")]
    [SerializeField, Min(0.5f)] private float maxHearts = 5f;

    [Tooltip("被弾演出。★空なら同じオブジェクトの Enemy Hit Feedback を自動で使う")]
    [SerializeField] private EnemyHitFeedback hitFeedback;

    [Header("イベント")]
    [Tooltip("ダメージを受けたとき(引数:残りの単位数, 最大の単位数)。HP表示の更新などに使う")]
    public UnityEvent<int, int> onDamaged;

    [Tooltip("HPが0になったとき。倒れる演出や、勝ち・負けの処理につなぐ")]
    public UnityEvent onDied;

    public int MaxUnits => Mathf.RoundToInt(maxHearts * UnitsPerHeart);
    public int CurrentUnits { get; private set; }
    public float CurrentHearts => CurrentUnits / (float)UnitsPerHeart;
    public bool IsDead => CurrentUnits <= 0;

    private void Awake()
    {
        CurrentUnits = MaxUnits;

        // ★空なら、同じオブジェクトの被弾演出を自動で使う(プレイヤーには付いていないので空のまま)
        if (hitFeedback == null)
        {
            hitFeedback = GetComponent<EnemyHitFeedback>();
        }
    }

    /// <summary>
    /// ダメージを与える。単位で指定する(指銃 = DamageValues.FingerGun など)。
    /// </summary>
    public void TakeDamage(int units)
    {
        if (IsDead || units <= 0)
        {
            return;
        }

        CurrentUnits = Mathf.Max(0, CurrentUnits - units);

        if (hitFeedback != null)
        {
            hitFeedback.OnHit();
        }

        onDamaged?.Invoke(CurrentUnits, MaxUnits);

        if (IsDead)
        {
            onDied?.Invoke();
        }
    }

    /// <summary>
    /// HPを最大に戻す(リトライ用)。HP回復の仕様はないので、ゲーム中には使わない。
    /// </summary>
    public void ResetHealth()
    {
        CurrentUnits = MaxUnits;
        onDamaged?.Invoke(CurrentUnits, MaxUnits);
    }

    // 再生中に、コンポーネント右上の「⋮」メニューから試せる(調整用)
    [ContextMenu("テスト:指銃のダメージを受ける")]
    private void TestFingerGunDamage()
    {
        TakeDamage(DamageValues.FingerGun);
        Debug.Log($"{name} のHP:ハート{CurrentHearts} / {maxHearts}");
    }

    [ContextMenu("テスト:大技のダメージを受ける")]
    private void TestBigMoveDamage()
    {
        TakeDamage(DamageValues.BigMove);
        Debug.Log($"{name} のHP:ハート{CurrentHearts} / {maxHearts}");
    }
}

/// <summary>
/// ダメージ量(単位)。ハート0.5 = 1単位。
/// </summary>
public static class DamageValues
{
    /// <summary>指銃:ハート0.5</summary>
    public const int FingerGun = 1;

    /// <summary>大技:ハート2</summary>
    public const int BigMove = 4;
}
