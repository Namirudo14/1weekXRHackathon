using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 被弾時の演出。
///   ・赤く光らせる
///   ・少し動かす(「後ろか左右にずれて戻る」か「ブルブル揺れる」を選べる)
///   ・被弾アニメーションがある敵(ゴーレム)は、Animatorに「Hit」の合図を出す
/// 敵のダメージ処理(Health)から OnHit() が呼ばれると動く。
/// 色・時間・動きの大きさはすべてInspectorで調整できる。
/// </summary>
[DisallowMultipleComponent]
public class EnemyHitFeedback : MonoBehaviour
{
    public enum HitMotion
    {
        [Tooltip("後ろか左右に少しずれて戻る")]
        Knockback,
        [Tooltip("ブルブル揺れる")]
        Shake,
        [Tooltip("動かさない(光るだけ)")]
        None,
    }

    public enum KnockbackDirection
    {
        [Tooltip("後ろ(プレイヤーから離れる方向)")]
        Back,
        [Tooltip("左か右(毎回ランダム)")]
        RandomLeftRight,
    }

    [Header("光らせる")]
    [Tooltip("光る色")]
    [SerializeField] private Color flashColor = new Color(1f, 0.15f, 0.15f, 1f);

    [Tooltip("光っている時間(秒)。この時間をかけて元の色に戻る")]
    [SerializeField, Min(0.01f)] private float flashDuration = 0.1f;

    [Tooltip("元の色をどれだけ光る色に寄せるか(0=変えない、1=完全に光る色)")]
    [SerializeField, Range(0f, 1f)] private float tintStrength = 0.8f;

    [Tooltip("発光(Emission)も使う。暗いテクスチャでも赤く光って見える")]
    [SerializeField] private bool useEmission = true;

    [Tooltip("発光の強さ")]
    [SerializeField, Min(0f)] private float emissionIntensity = 2f;

    [Header("動かす")]
    [Tooltip("当たったときの動き方")]
    [SerializeField] private HitMotion hitMotion = HitMotion.Knockback;

    [Tooltip("動かすオブジェクト。★空なら子の「visual」を自動で使う")]
    [SerializeField] private Transform shakeTarget;

    [Tooltip("動いている時間(秒)")]
    [SerializeField, Min(0.01f)] private float shakeDuration = 0.2f;

    [Tooltip("Knockback:ずれる方向")]
    [SerializeField] private KnockbackDirection knockbackDirection = KnockbackDirection.Back;

    [Tooltip("Knockback:ずれる距離(メートル)")]
    [SerializeField, Min(0f)] private float knockbackDistance = 0.08f;

    [Tooltip("Knockback:ずれ方のカーブ。横が時間、縦がずれ具合。初期値は「すばやくずれて、ゆっくり戻る」")]
    [SerializeField] private AnimationCurve knockbackCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 8f),
        new Keyframe(0.2f, 1f, 0f, 0f),
        new Keyframe(1f, 0f, 0f, 0f));

    [Tooltip("Shake:揺れ幅(メートル)")]
    [SerializeField, Min(0f)] private float shakeAmplitude = 0.05f;

    [Tooltip("Shake:揺れの速さ。大きいほど細かく速く揺れる")]
    [SerializeField, Min(0f)] private float shakeFrequency = 25f;

    [Header("被弾アニメーション(ゴーレムなど、ある敵だけ)")]
    [Tooltip("被弾アニメーションを再生するか。アニメーションがない敵はオフのまま")]
    [SerializeField] private bool playHitAnimation = false;

    [Tooltip("敵のAnimator(もちよもさんのPrefabに付いているもの)。★空なら子の中から自動で探す")]
    [SerializeField] private Animator animator;

    [Tooltip("被弾アニメーションを始める合図(Trigger)の名前")]
    [SerializeField] private string hitTriggerName = "Hit";

    [Header("色を変える対象")]
    [Tooltip("色を変えるレンダラー。空なら子オブジェクトから自動で集める")]
    [SerializeField] private Renderer[] targetRenderers;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");     // URPのシェーダー
    private static readonly int ColorId = Shader.PropertyToID("_Color");             // 旧来のシェーダー
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private struct MaterialSlot
    {
        public Renderer renderer;
        public int index;
        public bool hasBaseColor;
        public bool hasColor;
        public bool hasEmission;
        public Color originalColor;
        public Color originalEmission;
    }

    private readonly List<MaterialSlot> slots = new List<MaterialSlot>();
    private MaterialPropertyBlock block;
    private Coroutine flashRoutine;
    private Coroutine motionRoutine;
    private Vector3 motionBasePosition;

    /// <summary>★子の中から「visual」という名前のオブジェクトを探す。なければ自分自身</summary>
    public static Transform FindVisual(Transform root)
    {
        foreach (Transform child in root)
        {
            if (string.Equals(child.name, "visual", System.StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }
        return root;
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock();

        // ★空なら、子の「visual」を自動で使う(なければ自分自身)
        if (shakeTarget == null)
        {
            shakeTarget = FindVisual(transform);
        }
        // ★空なら、子の中から Animator を自動で探す
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        if (targetRenderers == null || targetRenderers.Length == 0)
        {
            targetRenderers = GetComponentsInChildren<Renderer>(true);
        }

        foreach (Renderer r in targetRenderers)
        {
            // エフェクト類は対象外
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
            {
                continue;
            }

            // 発光を使うときはマテリアルの発光をオンにする必要があるので、この敵専用のマテリアルを使う
            Material[] materials = useEmission ? r.materials : r.sharedMaterials;

            for (int i = 0; i < materials.Length; i++)
            {
                Material m = materials[i];
                if (m == null)
                {
                    continue;
                }

                MaterialSlot slot = new MaterialSlot
                {
                    renderer = r,
                    index = i,
                    hasBaseColor = m.HasProperty(BaseColorId),
                    hasColor = m.HasProperty(ColorId),
                    hasEmission = useEmission && m.HasProperty(EmissionColorId),
                };

                if (slot.hasBaseColor)
                {
                    slot.originalColor = m.GetColor(BaseColorId);
                }
                else if (slot.hasColor)
                {
                    slot.originalColor = m.GetColor(ColorId);
                }
                else
                {
                    slot.originalColor = Color.white;
                }

                if (slot.hasEmission)
                {
                    m.EnableKeyword("_EMISSION");
                    slot.originalEmission = m.GetColor(EmissionColorId);
                }

                slots.Add(slot);
            }
        }
    }

    /// <summary>
    /// 被弾したときに呼ぶ。連続で呼ばれたら最初からやり直す。
    /// </summary>
    public void OnHit()
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        // 光らせる
        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
        }
        flashRoutine = StartCoroutine(FlashRoutine());

        // 動かす
        if (hitMotion != HitMotion.None)
        {
            if (motionRoutine != null)
            {
                // 動いている途中なら、最初に覚えた位置を基準のまま使う
                StopCoroutine(motionRoutine);
            }
            else
            {
                motionBasePosition = shakeTarget.localPosition;
            }

            motionRoutine = hitMotion == HitMotion.Knockback
                ? StartCoroutine(KnockbackRoutine())
                : StartCoroutine(ShakeRoutine());
        }

        // 被弾アニメーション
        if (playHitAnimation && animator != null && !string.IsNullOrEmpty(hitTriggerName))
        {
            animator.SetTrigger(hitTriggerName);
        }
    }

    private IEnumerator FlashRoutine()
    {
        float elapsed = 0f;
        while (elapsed < flashDuration)
        {
            ApplyFlash(1f - elapsed / flashDuration);
            elapsed += Time.deltaTime;
            yield return null;
        }

        ApplyFlash(0f);
        flashRoutine = null;
    }

    /// <summary>後ろか左右に少しずれて戻る</summary>
    private IEnumerator KnockbackRoutine()
    {
        // ずれる方向(入れ物の親から見た向き。敵の後ろ = プレイヤーから離れる方向)
        Vector3 direction = Vector3.back;
        if (knockbackDirection == KnockbackDirection.RandomLeftRight)
        {
            direction = Random.value < 0.5f ? Vector3.left : Vector3.right;
        }

        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            float amount = knockbackCurve.Evaluate(elapsed / shakeDuration);
            shakeTarget.localPosition = motionBasePosition + direction * (knockbackDistance * amount);

            elapsed += Time.deltaTime;
            yield return null;
        }

        shakeTarget.localPosition = motionBasePosition;
        motionRoutine = null;
    }

    /// <summary>ブルブル揺れる</summary>
    private IEnumerator ShakeRoutine()
    {
        float elapsed = 0f;
        float seed = Random.value * 100f;

        while (elapsed < shakeDuration)
        {
            float falloff = 1f - elapsed / shakeDuration; // だんだん弱くする
            float time = elapsed * shakeFrequency;

            Vector3 offset = new Vector3(
                Mathf.PerlinNoise(seed, time) - 0.5f,
                Mathf.PerlinNoise(seed + 10f, time) - 0.5f,
                Mathf.PerlinNoise(seed + 20f, time) - 0.5f) * (2f * shakeAmplitude * falloff);

            shakeTarget.localPosition = motionBasePosition + offset;

            elapsed += Time.deltaTime;
            yield return null;
        }

        shakeTarget.localPosition = motionBasePosition;
        motionRoutine = null;
    }

    /// <param name="amount">1で一番光った状態、0で元の色</param>
    private void ApplyFlash(float amount)
    {
        foreach (MaterialSlot slot in slots)
        {
            if (slot.renderer == null)
            {
                continue;
            }

            slot.renderer.GetPropertyBlock(block, slot.index);

            Color color = Color.Lerp(slot.originalColor, flashColor, tintStrength * amount);
            if (slot.hasBaseColor)
            {
                block.SetColor(BaseColorId, color);
            }
            if (slot.hasColor)
            {
                block.SetColor(ColorId, color);
            }
            if (slot.hasEmission)
            {
                block.SetColor(EmissionColorId, slot.originalEmission + flashColor * (emissionIntensity * amount));
            }

            slot.renderer.SetPropertyBlock(block, slot.index);
        }
    }

    private void OnDisable()
    {
        // 途中で無効になったら、色と位置を元に戻す
        if (motionRoutine != null && shakeTarget != null)
        {
            shakeTarget.localPosition = motionBasePosition;
        }
        flashRoutine = null;
        motionRoutine = null;

        if (block != null)
        {
            ApplyFlash(0f);
        }
    }

    // 再生中に、コンポーネント右上の「⋮」メニューから演出を試せる(調整用)
    [ContextMenu("テスト:被弾演出を再生")]
    private void TestHit()
    {
        OnHit();
    }
}
