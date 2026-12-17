using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HPをハート(満タン・半分・空)で表示する。マイクラ風。
///
/// 使い方:
///   ・Canvas の中に、横に並べる入れ物(Horizontal Layout Group 付き)を作る
///   ・その子に、お手本のハート(Image)を1つ置いて、Heart Template に入れる
///   ・ハートの数は、HPに合わせて自動で増える(お手本は非表示になる)
/// </summary>
public class HeartsDisplay : MonoBehaviour
{
    [Header("Whose HP (auto if empty)")]
    [Tooltip("表示するHP。空なら下の Show Player の設定で自動で探す")]
    [SerializeField] private Health health;

    [Tooltip("オン=プレイヤーのHP(Camera Rig)/オフ=親にいる敵のHP")]
    [SerializeField] private bool showPlayer = false;

    [Header("Images (from もちよも)")]
    [Tooltip("お手本のハート(Image)。この子が自動で増える")]
    [SerializeField] private Image heartTemplate;

    [SerializeField] private Sprite fullHeart;
    [SerializeField] private Sprite halfHeart;
    [SerializeField] private Sprite emptyHeart;

    private readonly List<Image> hearts = new List<Image>();
    private int shownUnits = -1;
    private int shownMaxUnits = -1;

    private void Start()
    {
        if (health == null)
        {
            if (showPlayer)
            {
                PlayerActions player = FindAnyObjectByType<PlayerActions>();
                health = player != null ? player.GetComponent<Health>() : null;
            }
            else
            {
                health = GetComponentInParent<Health>();
            }
        }

        if (health == null)
        {
            Debug.LogWarning($"{name}:表示するHPが見つかりません");
        }
        if (heartTemplate == null)
        {
            Debug.LogWarning($"{name}:Heart Template が空です");
        }
        else
        {
            heartTemplate.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (health == null || heartTemplate == null)
        {
            return;
        }

        // 最大HPが変わったら(敵が替わったなど)、ハートの数を作り直す
        if (health.MaxUnits != shownMaxUnits)
        {
            Rebuild(health.MaxUnits);
        }

        // HPが変わったら、絵を更新する
        if (health.CurrentUnits != shownUnits)
        {
            Refresh(health.CurrentUnits);
        }
    }

    /// <summary>表示するHPを切り替える(敵が替わったときなど)</summary>
    public void SetHealth(Health newHealth)
    {
        health = newHealth;
        shownMaxUnits = -1;
        shownUnits = -1;
    }

    private void Rebuild(int maxUnits)
    {
        foreach (Image heart in hearts)
        {
            if (heart != null)
            {
                Destroy(heart.gameObject);
            }
        }
        hearts.Clear();

        int count = Mathf.CeilToInt(maxUnits / (float)Health.UnitsPerHeart);
        for (int i = 0; i < count; i++)
        {
            Image heart = Instantiate(heartTemplate, heartTemplate.transform.parent);
            heart.gameObject.SetActive(true);
            heart.name = $"Heart {i + 1}";
            hearts.Add(heart);
        }

        shownMaxUnits = maxUnits;
        shownUnits = -1;
    }

    private void Refresh(int units)
    {
        for (int i = 0; i < hearts.Count; i++)
        {
            // このハートが持っている量(2=満タン、1=半分、0=空)
            int inThisHeart = Mathf.Clamp(units - i * Health.UnitsPerHeart, 0, Health.UnitsPerHeart);
            hearts[i].sprite = inThisHeart >= 2 ? fullHeart : inThisHeart == 1 ? halfHeart : emptyHeart;
        }
        shownUnits = units;
    }
}
