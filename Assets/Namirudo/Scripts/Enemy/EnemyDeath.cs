using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 敵のHPが0になったときの「やられ」。
/// 同じオブジェクトに付いている Health の「HPが0になった」合図で自動的に動く。
///
/// 流れ:
///   ① 動きと当たり判定を止める
///   ② 少し待つ(最後の被弾の光と動きを見せるため)
///   ③ Animatorに「Die」の合図を出す(Animatorを設定した敵だけ)
///      +「後ろに倒れる」動き(Fall Backをオンにした敵だけ)
///   ④ 少し待つ
///   ⑤ やられエフェクトを出す(設定した敵だけ)
///   ⑥ 消える(パッと消える/沈みながら小さくなる/小さくなる から選ぶ)
///   ⑦ 「倒れ終わった」合図を出して、オブジェクトを非表示にする
///
/// ★ = やられの動きを変えたいときに見る場所
/// </summary>
[RequireComponent(typeof(Health))]
public class EnemyDeath : MonoBehaviour
{
    public enum VanishStyle
    {
        [Tooltip("パッと消える(エフェクトで弾けて消える敵向け)")]
        Instant,
        [Tooltip("沈みながら小さくなって消える")]
        SinkAndShrink,
        [Tooltip("その場で小さくなって消える")]
        Shrink,
    }

    [Header("② 倒れ始めるまでの時間")]
    [Tooltip("HPが0になってから、やられが始まるまでの時間(秒)。最後の被弾の光と動きを見せるため")]
    [SerializeField, Min(0f)] private float startDelay = 0.2f;

    [Header("③ やられアニメーション(Animatorがある敵だけ)")]
    [Tooltip("敵のAnimator(もちよもさんのPrefabに付いているもの)。★空なら子の中から自動で探す")]
    [SerializeField] private Animator animator;

    [Tooltip("やられアニメーションを始める合図(Trigger)の名前")]
    [SerializeField] private string dieTriggerName = "Die";

    [Tooltip("★やられアニメーションの長さ(秒)。これだけ待ってから次に進む。アニメーションがない敵は0")]
    [SerializeField, Min(0f)] private float animationLength = 0f;

    [Header("③ 後ろに倒れる(スクリプトで動かす)")]
    [Tooltip("★スクリプトで後ろに倒すか。やられアニメーションがある敵や、エフェクトで消す敵はオフ")]
    [SerializeField] private bool fallBack = false;

    [Tooltip("倒すオブジェクト。★空なら子の「visual」を自動で使う")]
    [SerializeField] private Transform modelRoot;

    [Tooltip("★倒れる角度(度)。マイナスで後ろ、プラスで前に倒れる。-90で真後ろに倒れる")]
    [SerializeField] private float fallAngle = -90f;

    [Tooltip("★倒れるのにかかる時間(秒)")]
    [SerializeField, Min(0.01f)] private float fallDuration = 0.6f;

    [Tooltip("★倒れ方のカーブ。横が時間、縦が倒れ具合。最初ゆっくり→最後に速く倒れる形が初期値")]
    [SerializeField] private AnimationCurve fallCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(1f, 1f, 2.5f, 0f));

    [Header("④ 消える前に待つ時間")]
    [Tooltip("③が終わってから、エフェクトを出して消えるまでの時間(秒)")]
    [SerializeField, Min(0f)] private float waitBeforeVanish = 0f;

    [Header("⑤ やられエフェクト")]
    [Tooltip("★消える瞬間に出すエフェクトのPrefab(もちよもさんが作るもの)。空なら出さない")]
    [SerializeField] private GameObject deathEffectPrefab;

    [Tooltip("エフェクトを出す位置のずれ(メートル)。敵の足元からの距離。体の真ん中なら (0, 1, 0) など")]
    [SerializeField] private Vector3 effectOffset = new Vector3(0f, 1f, 0f);

    [Tooltip("エフェクトを自動で消すまでの時間(秒)。0なら消さない(エフェクト側で消える場合)")]
    [SerializeField, Min(0f)] private float effectLifetime = 3f;

    [Header("⑥ 消え方")]
    [Tooltip("★消え方")]
    [SerializeField] private VanishStyle vanishStyle = VanishStyle.Instant;

    [Tooltip("★消えるのにかかる時間(秒)。Instantのときは使わない")]
    [SerializeField, Min(0.01f)] private float vanishDuration = 0.5f;

    [Tooltip("★SinkAndShrinkのとき、沈む深さ(メートル)")]
    [SerializeField, Min(0f)] private float sinkDistance = 0.3f;

    [Tooltip("消えたあとオブジェクトを完全に削除するか。オフなら非表示にするだけ(リトライで使い回せる)")]
    [SerializeField] private bool destroyOnFinish = false;

    [Header("① 倒れたら止めるもの")]
    [Tooltip("倒れたときに止めるスクリプト(敵の攻撃など)。ここに入れたものは、倒れた瞬間に動かなくなる")]
    [SerializeField] private Behaviour[] disableOnDeath;

    [Tooltip("倒れたときに当たり判定を消すか(倒れた敵に弾が当たらないようにする)")]
    [SerializeField] private bool disableColliders = true;

    [Header("⑦ イベント")]
    [Tooltip("やられ終わって消えたとき。次の敵を出す処理や、勝利の処理につなぐ")]
    public UnityEvent onDeathFinished;

    public bool IsDying { get; private set; }

    private Health health;
    private Collider[] colliders;
    private Vector3 originalLocalPosition;
    private Quaternion originalLocalRotation;
    private Vector3 originalLocalScale;

    private void Awake()
    {
        health = GetComponent<Health>();

        // ★空なら、子の「visual」を自動で使う(なければ自分自身)
        if (modelRoot == null)
        {
            modelRoot = EnemyHitFeedback.FindVisual(transform);
        }
        // ★空なら、子の中から Animator を自動で探す
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        colliders = GetComponentsInChildren<Collider>(true);

        // リトライで元に戻せるように、最初の姿勢を覚えておく
        originalLocalPosition = modelRoot.localPosition;
        originalLocalRotation = modelRoot.localRotation;
        originalLocalScale = modelRoot.localScale;
    }

    private void OnEnable()
    {
        if (health != null && health.onDied != null)
        {
            health.onDied.AddListener(OnDied);
        }
    }

    private void OnDisable()
    {
        if (health != null && health.onDied != null)
        {
            health.onDied.RemoveListener(OnDied);
        }
    }

    private void OnDied()
    {
        if (IsDying)
        {
            return;
        }
        IsDying = true;
        StartCoroutine(DeathRoutine());
    }

    private IEnumerator DeathRoutine()
    {
        // ① 動きと当たり判定を止める
        SetBehavioursEnabled(false);
        if (disableColliders)
        {
            SetCollidersEnabled(false);
        }

        // ② 最後の被弾の光と動きを見せる間、待つ
        if (startDelay > 0f)
        {
            yield return new WaitForSeconds(startDelay);
        }

        // ③ やられアニメーションの合図を出す
        if (animator != null && !string.IsNullOrEmpty(dieTriggerName))
        {
            animator.SetTrigger(dieTriggerName);
        }

        // ③ 後ろに倒れる(オンの敵だけ)。アニメーションの長さと、倒れる時間の長いほうだけ待つ
        if (fallBack)
        {
            float fallStartTime = Time.time;
            yield return FallRoutine();
            float remaining = animationLength - (Time.time - fallStartTime);
            if (remaining > 0f)
            {
                yield return new WaitForSeconds(remaining);
            }
        }
        else if (animationLength > 0f)
        {
            yield return new WaitForSeconds(animationLength);
        }

        // ④ 少し待つ
        if (waitBeforeVanish > 0f)
        {
            yield return new WaitForSeconds(waitBeforeVanish);
        }

        // ⑤ やられエフェクトを出す
        SpawnDeathEffect();

        // ⑥ 消える
        yield return VanishRoutine();

        // ⑦ 終わり
        onDeathFinished?.Invoke();

        if (destroyOnFinish)
        {
            Destroy(gameObject);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// ★後ろに倒れる動き。横向きの軸(左右の軸)を中心に回転させる。
    /// 横に倒したいときは Quaternion.Euler(0f, 0f, 角度) に変えると、左右に倒れる。
    /// </summary>
    private IEnumerator FallRoutine()
    {
        Quaternion startRotation = modelRoot.localRotation;
        float elapsed = 0f;

        while (elapsed < fallDuration)
        {
            float progress = fallCurve.Evaluate(elapsed / fallDuration);
            modelRoot.localRotation = startRotation * Quaternion.Euler(fallAngle * progress, 0f, 0f);

            elapsed += Time.deltaTime;
            yield return null;
        }

        modelRoot.localRotation = startRotation * Quaternion.Euler(fallAngle, 0f, 0f);
    }

    /// <summary>
    /// ★やられエフェクトを出す。敵が消えてもエフェクトが残るように、敵の子にはしない。
    /// </summary>
    private void SpawnDeathEffect()
    {
        if (deathEffectPrefab == null)
        {
            return;
        }

        Vector3 position = transform.TransformPoint(effectOffset);
        GameObject effect = Instantiate(deathEffectPrefab, position, transform.rotation);

        if (effectLifetime > 0f)
        {
            Destroy(effect, effectLifetime);
        }
    }

    /// <summary>
    /// ★消える動き。
    /// </summary>
    private IEnumerator VanishRoutine()
    {
        if (vanishStyle == VanishStyle.Instant)
        {
            yield break;
        }

        Vector3 startPosition = modelRoot.position;
        Vector3 startScale = modelRoot.localScale;
        float elapsed = 0f;

        while (elapsed < vanishDuration)
        {
            float progress = elapsed / vanishDuration;

            if (vanishStyle == VanishStyle.SinkAndShrink)
            {
                modelRoot.position = startPosition + Vector3.down * (sinkDistance * progress);
            }
            modelRoot.localScale = Vector3.Lerp(startScale, Vector3.zero, progress);

            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// やられる前の状態に戻す(リトライ用)。
    /// </summary>
    public void ResetEnemy()
    {
        StopAllCoroutines();
        IsDying = false;

        modelRoot.localPosition = originalLocalPosition;
        modelRoot.localRotation = originalLocalRotation;
        modelRoot.localScale = originalLocalScale;

        SetBehavioursEnabled(true);
        SetCollidersEnabled(true);

        gameObject.SetActive(true);
        if (animator != null)
        {
            animator.Rebind(); // アニメーションを最初の状態(待機)に戻す
        }
        health.ResetHealth();
    }

    private void SetBehavioursEnabled(bool enabled)
    {
        if (disableOnDeath == null)
        {
            return;
        }
        foreach (Behaviour behaviour in disableOnDeath)
        {
            if (behaviour != null && behaviour != this)
            {
                behaviour.enabled = enabled;
            }
        }
    }

    private void SetCollidersEnabled(bool enabled)
    {
        foreach (Collider c in colliders)
        {
            if (c != null)
            {
                c.enabled = enabled;
            }
        }
    }

    // 再生中に、コンポーネント右上の「⋮」メニューから試せる(調整用)
    [ContextMenu("テスト:今すぐ倒す")]
    private void TestKill()
    {
        health.TakeDamage(health.CurrentUnits);
    }
}
