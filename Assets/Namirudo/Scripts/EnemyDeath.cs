using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 敵のHPが0になったら、後ろに倒れて、沈みながら消える。
/// 同じオブジェクトに付いている Health の「HPが0になった」合図で自動的に動く。
///
/// 流れ:
///   ① 動きと当たり判定を止める
///   ② 少し待つ(最後の被弾の光と揺れを見せるため)
///   ③ 倒れる(スクリプトで回転させる or アニメーションを再生する)
///   ④ 少し待つ
///   ⑤ 沈みながら小さくなって消える
///   ⑥ 「倒れ終わった」合図を出して、オブジェクトを非表示にする
///
/// ★ = 倒れる動きを変えたいときに見る場所
/// </summary>
[RequireComponent(typeof(Health))]
public class EnemyDeath : MonoBehaviour
{
    [Header("② 倒れる前に待つ時間")]
    [Tooltip("HPが0になってから倒れ始めるまでの時間(秒)。最後の被弾の光と揺れを見せるため、揺れの時間より少し長くする")]
    [SerializeField, Min(0f)] private float startDelay = 0.3f;

    [Header("③ 倒れる(スクリプトで動かす場合)")]
    [Tooltip("倒すオブジェクト。空なら自分自身。見た目のモデル部分を指定するのがおすすめ")]
    [SerializeField] private Transform modelRoot;

    [Tooltip("★倒れる角度(度)。マイナスで後ろ、プラスで前に倒れる。-90で真後ろに倒れる")]
    [SerializeField] private float fallAngle = -90f;

    [Tooltip("★倒れるのにかかる時間(秒)")]
    [SerializeField, Min(0.01f)] private float fallDuration = 0.6f;

    [Tooltip("★倒れ方のカーブ。横が時間、縦が倒れ具合。最初ゆっくり→最後に速く倒れる形が初期値")]
    [SerializeField] private AnimationCurve fallCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(1f, 1f, 2.5f, 0f));

    [Header("③ 倒れる(アニメーションを使う場合)")]
    [Tooltip("★倒れるアニメーションを使うときだけ設定する。空ならスクリプトで回転させる")]
    [SerializeField] private Animator animator;

    [Tooltip("Animatorの中の、倒れるアニメーションを始める合図(Trigger)の名前")]
    [SerializeField] private string dieTriggerName = "Die";

    [Tooltip("倒れるアニメーションの長さ(秒)。これだけ待ってから消え始める")]
    [SerializeField, Min(0f)] private float animationLength = 1.5f;

    [Header("④⑤ 消える")]
    [Tooltip("倒れ終わってから消え始めるまでの時間(秒)")]
    [SerializeField, Min(0f)] private float waitBeforeVanish = 0.3f;

    [Tooltip("★消えるのにかかる時間(秒)")]
    [SerializeField, Min(0.01f)] private float vanishDuration = 0.5f;

    [Tooltip("★消えるときに沈む深さ(メートル)。0なら沈まない")]
    [SerializeField, Min(0f)] private float sinkDistance = 0.3f;

    [Tooltip("★消えるときに小さくなるか")]
    [SerializeField] private bool shrink = true;

    [Tooltip("消えたあとオブジェクトを完全に削除するか。オフなら非表示にするだけ(リトライで使い回せる)")]
    [SerializeField] private bool destroyOnFinish = false;

    [Header("① 倒れたら止めるもの")]
    [Tooltip("倒れたときに止めるスクリプト(敵の攻撃など)。ここに入れたものは、倒れた瞬間に動かなくなる")]
    [SerializeField] private Behaviour[] disableOnDeath;

    [Tooltip("倒れたときに当たり判定を消すか(倒れた敵に弾が当たらないようにする)")]
    [SerializeField] private bool disableColliders = true;

    [Header("⑥ イベント")]
    [Tooltip("倒れて消え終わったとき。次の敵を出す処理や、勝利の処理につなぐ")]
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
        if (modelRoot == null)
        {
            modelRoot = transform;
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

        // ② 最後の被弾の光と揺れを見せる間、待つ
        if (startDelay > 0f)
        {
            yield return new WaitForSeconds(startDelay);
        }

        // ③ 倒れる
        if (animator != null && !string.IsNullOrEmpty(dieTriggerName))
        {
            // ★アニメーションを使う場合はこちら
            animator.SetTrigger(dieTriggerName);
            yield return new WaitForSeconds(animationLength);
        }
        else
        {
            // ★スクリプトで回転させる場合はこちら(FallRoutineの中身)
            yield return FallRoutine();
        }

        // ④ 少し待つ
        if (waitBeforeVanish > 0f)
        {
            yield return new WaitForSeconds(waitBeforeVanish);
        }

        // ⑤ 消える
        yield return VanishRoutine();

        // ⑥ 終わり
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
    /// ★倒れる動き。横向きの軸(左右の軸)を中心に回転させる。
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
    /// ★消える動き。沈みながら小さくなる。
    /// </summary>
    private IEnumerator VanishRoutine()
    {
        Vector3 startPosition = modelRoot.position;
        Vector3 startScale = modelRoot.localScale;
        float elapsed = 0f;

        while (elapsed < vanishDuration)
        {
            float progress = elapsed / vanishDuration;

            modelRoot.position = startPosition + Vector3.down * (sinkDistance * progress);
            if (shrink)
            {
                modelRoot.localScale = Vector3.Lerp(startScale, Vector3.zero, progress);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// 倒れる前の状態に戻す(リトライ用)。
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
