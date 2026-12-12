using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 被弾時に敵を赤く光らせて、少し揺らす演出。
/// 敵のダメージ処理から OnHit() を呼ぶだけで動く。
/// 色・時間・揺れ幅はすべてInspectorで調整できる。
/// </summary>
[DisallowMultipleComponent]
public class EnemyHitFeedback : MonoBehaviour
{
    [Header("光らせる")]
    [Tooltip("光る色")]
    [SerializeField] private Color flashColor = new Color(1f, 0.15f, 0.15f, 1f);

    [Tooltip("光っている時間(秒)。この時間をかけて元の色に戻る")]
    [SerializeField, Min(0.01f)] private float flashDuration = 0.25f;

    [Tooltip("元の色をどれだけ光る色に寄せるか(0=変えない、1=完全に光る色)")]
    [SerializeField, Range(0f, 1f)] private float tintStrength = 0.8f;

    [Tooltip("発光(Emission)も使う。暗いテクスチャでも赤く光って見える")]
    [SerializeField] private bool useEmission = true;

    [Tooltip("発光の強さ")]
    [SerializeField, Min(0f)] private float emissionIntensity = 2f;

    [Header("揺らす")]
    [Tooltip("揺らすオブジェクト。空なら自分自身。見た目だけの子オブジェクト(モデル)を指定するのがおすすめ")]
    [SerializeField] private Transform shakeTarget;

    [Tooltip("揺れている時間(秒)")]
    [SerializeField, Min(0.01f)] private float shakeDuration = 0.2f;

    [Tooltip("揺れ幅(メートル)")]
    [SerializeField, Min(0f)] private float shakeAmplitude = 0.05f;

    [Tooltip("揺れの速さ。大きいほど細かく速く揺れる")]
    [SerializeField, Min(0f)] private float shakeFrequency = 25f;

    [Header("対象")]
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
    private Coroutine shakeRoutine;
    private Vector3 shakeBasePosition;

    private void Awake()
    {
        block = new MaterialPropertyBlock();

        if (shakeTarget == null)
        {
            shakeTarget = transform;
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

        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
        }
        flashRoutine = StartCoroutine(FlashRoutine());

        if (shakeRoutine != null)
        {
            // 揺れている途中なら、最初に覚えた位置を基準のまま使う
            StopCoroutine(shakeRoutine);
        }
        else
        {
            shakeBasePosition = shakeTarget.localPosition;
        }
        shakeRoutine = StartCoroutine(ShakeRoutine());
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

            shakeTarget.localPosition = shakeBasePosition + offset;

            elapsed += Time.deltaTime;
            yield return null;
        }

        shakeTarget.localPosition = shakeBasePosition;
        shakeRoutine = null;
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
        if (shakeRoutine != null && shakeTarget != null)
        {
            shakeTarget.localPosition = shakeBasePosition;
        }
        flashRoutine = null;
        shakeRoutine = null;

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
