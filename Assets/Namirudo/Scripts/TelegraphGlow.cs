using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 予兆のときに、敵の縁を光らせる。Enemy Brain と同じオブジェクト(敵の土台)に付ける。
///
/// しくみ(もちよもさんの Rim_Glow_Mat 用):
///   敵のモデルには、縁が光るマテリアル(Rim_Glow_Mat)が2枚目として付いている。
///   ふだんは「光の強さ(_Intensity)」が 0 で見えない。
///   予兆が始まったら、技の色(_RimColor)にして強さを上げる。技を出したら 0 に戻す。
///
/// 色を変えるのは「その敵のマテリアルだけ」なので、ほかの敵や元のマテリアルのファイルは変わらない。
/// Rim_Glow_Mat が付いていない敵(マスターハンドなど)では、何もしない。
/// </summary>
public class TelegraphGlow : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [Tooltip("敵の頭脳。空なら同じオブジェクトか親から探す")]
    [SerializeField] private EnemyBrain enemyBrain;

    [Header("Material Property Names (from もちよも)")]
    [Tooltip("光の強さの名前")]
    [SerializeField] private string intensityPropertyName = "_Intensity";

    [Tooltip("光の色の名前")]
    [SerializeField] private string colorPropertyName = "_RimColor";

    [Header("Glow")]
    [Tooltip("予兆のときの光の強さ(もちよもさんの目安は3。実機で沈むなら上げる。10だと体全体が染まる)")]
    [SerializeField, Min(0f)] private float glowIntensity = 3f;

    [Tooltip("光り始めるときに、強さを上げていく時間(秒)。0なら一瞬で光る")]
    [SerializeField, Min(0f)] private float fadeInTime = 0.1f;

    [Header("Colors (技アイコンと同じ色)")]
    [SerializeField] private Color fingerGunColor = new Color32(8, 90, 255, 255);
    [SerializeField] private Color bigMoveColor = new Color32(255, 23, 25, 255);
    [SerializeField] private Color chargeColor = new Color32(0, 147, 22, 255);
    [SerializeField] private Color guardColor = new Color32(255, 136, 6, 255);

    private readonly List<Material> rimMaterials = new List<Material>();
    private float currentIntensity;
    private float targetIntensity;

    private void Awake()
    {
        if (enemyBrain == null)
        {
            enemyBrain = GetComponentInParent<EnemyBrain>();
        }
    }

    private void Start()
    {
        // 子の見た目の中から、縁が光るマテリアルを探す
        // (renderer.materials は、その敵専用のコピーを返すので、元のファイルは変わらない)
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
            {
                continue;
            }
            foreach (Material m in r.materials)
            {
                if (m != null && m.HasProperty(intensityPropertyName) && m.HasProperty(colorPropertyName))
                {
                    rimMaterials.Add(m);
                }
            }
        }

        if (rimMaterials.Count == 0)
        {
            Debug.Log($"{name}:縁が光るマテリアルが見つからないので、予兆の光は出しません(マスターハンドなら正常です)");

            // ★原因を調べるために、見つかった見た目とマテリアルを全部書き出す
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                {
                    continue;
                }
                foreach (Material m in r.sharedMaterials)
                {
                    string shaderName = m != null && m.shader != null ? m.shader.name : "なし";
                    bool hasIntensity = m != null && m.HasProperty(intensityPropertyName);
                    bool hasColor = m != null && m.HasProperty(colorPropertyName);
                    Debug.Log($"  見た目「{r.name}」:マテリアル「{(m != null ? m.name : "空")}」 シェーダー「{shaderName}」 {intensityPropertyName}={(hasIntensity ? "あり" : "なし")} {colorPropertyName}={(hasColor ? "あり" : "なし")}");
                }
            }
        }

        SetIntensity(0f);
    }

    private void OnEnable()
    {
        if (enemyBrain == null)
        {
            enemyBrain = GetComponentInParent<EnemyBrain>();
        }
        if (enemyBrain != null)
        {
            enemyBrain.TelegraphStarted += Show;
            enemyBrain.TelegraphEnded += Hide;
        }
        else
        {
            Debug.LogWarning($"{name}:Enemy Brain が見つかりません");
        }
    }

    private void OnDisable()
    {
        if (enemyBrain != null)
        {
            enemyBrain.TelegraphStarted -= Show;
            enemyBrain.TelegraphEnded -= Hide;
        }
        Hide();
    }

    private void Update()
    {
        if (Mathf.Approximately(currentIntensity, targetIntensity))
        {
            return;
        }

        // 光り始めは少しずつ、消えるときは一瞬で
        if (targetIntensity > currentIntensity && fadeInTime > 0f)
        {
            float step = glowIntensity / fadeInTime * Time.deltaTime;
            SetIntensity(Mathf.MoveTowards(currentIntensity, targetIntensity, step));
        }
        else
        {
            SetIntensity(targetIntensity);
        }
    }

    /// <summary>光らせる(予兆の始まり)</summary>
    public void Show(BattleAction action)
    {
        Color color = ColorFor(action);
        foreach (Material m in rimMaterials)
        {
            m.SetColor(colorPropertyName, color);
        }
        targetIntensity = glowIntensity;
        if (fadeInTime <= 0f)
        {
            SetIntensity(glowIntensity);
        }
    }

    /// <summary>光を消す(予兆の終わり)</summary>
    public void Hide()
    {
        targetIntensity = 0f;
        SetIntensity(0f);
    }

    private void SetIntensity(float value)
    {
        currentIntensity = value;
        foreach (Material m in rimMaterials)
        {
            if (m != null)
            {
                m.SetFloat(intensityPropertyName, value);
            }
        }
    }

    private Color ColorFor(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return fingerGunColor;
            case BattleAction.Guard: return guardColor;
            case BattleAction.Charge: return chargeColor;
            case BattleAction.BigMove: return bigMoveColor;
            default: return Color.white;
        }
    }

    // 再生中に、右上の「⋮」メニューから見た目を確かめられる(調整用)
    [ContextMenu("テスト:指銃の予兆で光らせる")]
    private void TestFingerGun() => Show(BattleAction.FingerGun);

    [ContextMenu("テスト:ガードの予兆で光らせる")]
    private void TestGuard() => Show(BattleAction.Guard);

    [ContextMenu("テスト:溜めの予兆で光らせる")]
    private void TestCharge() => Show(BattleAction.Charge);

    [ContextMenu("テスト:大技の予兆で光らせる")]
    private void TestBigMove() => Show(BattleAction.BigMove);

    [ContextMenu("テスト:光を消す")]
    private void TestHide() => Hide();
}