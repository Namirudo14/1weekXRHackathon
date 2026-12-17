using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 予兆のときに、敵の縁を光らせる。Enemy Brain と同じオブジェクト(敵の土台)に付ける。
///
/// しくみ:
///   予兆が始まったら、敵の見た目(Renderer)に「光るマテリアル」を重ねる。
///   予兆が終わったら(技を出したら)、重ねたマテリアルを外す。
///
/// マテリアルの用意のしかた(どちらか):
///   A:光るマテリアルを1つだけ入れる → 技ごとの色(Color)で光らせる
///   B:技ごとに4つのマテリアルを入れる → そのまま使う(色はマテリアルのまま)
/// </summary>
public class TelegraphGlow : MonoBehaviour
{
    [Header("References (auto if empty)")]
    [Tooltip("敵の頭脳。空なら同じオブジェクトか親から探す")]
    [SerializeField] private EnemyBrain enemyBrain;

    [Tooltip("光らせる見た目。空なら子の中から全部探す(エフェクトは除く)")]
    [SerializeField] private Renderer[] targetRenderers;

    [Header("A: One Material + Colors")]
    [Tooltip("縁が光るマテリアル(もちよもさんが作るもの)")]
    [SerializeField] private Material glowMaterial;

    [Tooltip("マテリアルの「色」の名前。Shader Graph で作った場合は、もちよもさんに名前を聞いて入れる(例:_BaseColor、_RimColor)")]
    [SerializeField] private string colorPropertyName = "_BaseColor";

    [SerializeField] private Color fingerGunColor = new Color(1f, 0.9f, 0.2f);
    [SerializeField] private Color guardColor = new Color(0.3f, 0.6f, 1f);
    [SerializeField] private Color chargeColor = new Color(0.3f, 1f, 0.4f);
    [SerializeField] private Color bigMoveColor = new Color(1f, 0.2f, 0.2f);

    [Header("B: One Material per Action (optional)")]
    [Tooltip("技ごとのマテリアル。入っている技は、Aの色ではなくこちらを使う")]
    [SerializeField] private Material fingerGunMaterial;
    [SerializeField] private Material guardMaterial;
    [SerializeField] private Material chargeMaterial;
    [SerializeField] private Material bigMoveMaterial;

    private readonly List<Renderer> renderers = new List<Renderer>();
    private readonly List<Material[]> originalMaterials = new List<Material[]>();
    private readonly Dictionary<BattleAction, Material> colorMaterials = new Dictionary<BattleAction, Material>();
    private bool glowing;

    private void Awake()
    {
        if (enemyBrain == null)
        {
            enemyBrain = GetComponentInParent<EnemyBrain>();
        }
    }

    private void Start()
    {
        // 光らせる見た目を集める(エフェクトは除く)
        Renderer[] found = targetRenderers != null && targetRenderers.Length > 0
            ? targetRenderers
            : GetComponentsInChildren<Renderer>(true);

        foreach (Renderer r in found)
        {
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
            {
                continue;
            }
            renderers.Add(r);
        }

        // 元のマテリアルを覚えておく(Start で覚えるのは、被弾演出が Awake でマテリアルを用意したあとにするため)
        foreach (Renderer r in renderers)
        {
            originalMaterials.Add(r.sharedMaterials);
        }

        if (glowMaterial != null && !glowMaterial.HasProperty(colorPropertyName))
        {
            Debug.LogWarning($"{name}:光るマテリアルに「{colorPropertyName}」という色がありません。Color Property Name を確認してください");
        }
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

    private void OnDestroy()
    {
        foreach (Material m in colorMaterials.Values)
        {
            if (m != null)
            {
                Destroy(m);
            }
        }
    }

    /// <summary>光らせる(予兆の始まり)</summary>
    public void Show(BattleAction action)
    {
        Material glow = MaterialFor(action);
        if (glow == null)
        {
            return;
        }

        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] == null)
            {
                continue;
            }
            Material[] original = originalMaterials[i];
            Material[] withGlow = new Material[original.Length + 1];
            original.CopyTo(withGlow, 0);
            withGlow[original.Length] = glow; // いちばん最後に重ねる
            renderers[i].sharedMaterials = withGlow;
        }
        glowing = true;
    }

    /// <summary>光を消す(予兆の終わり)</summary>
    public void Hide()
    {
        if (!glowing)
        {
            return;
        }
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].sharedMaterials = originalMaterials[i];
            }
        }
        glowing = false;
    }

    private Material MaterialFor(BattleAction action)
    {
        // B:技ごとのマテリアルがあれば、それを使う
        Material perAction = action switch
        {
            BattleAction.FingerGun => fingerGunMaterial,
            BattleAction.Guard => guardMaterial,
            BattleAction.Charge => chargeMaterial,
            BattleAction.BigMove => bigMoveMaterial,
            _ => null,
        };
        if (perAction != null)
        {
            return perAction;
        }

        // A:1つのマテリアルを、技ごとの色にして使う(色ごとに1回だけ作る)
        if (glowMaterial == null)
        {
            return null;
        }
        if (!colorMaterials.TryGetValue(action, out Material colored) || colored == null)
        {
            colored = new Material(glowMaterial) { name = $"{glowMaterial.name} ({action})" };
            if (colored.HasProperty(colorPropertyName))
            {
                colored.SetColor(colorPropertyName, ColorFor(action));
            }
            colorMaterials[action] = colored;
        }
        return colored;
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
