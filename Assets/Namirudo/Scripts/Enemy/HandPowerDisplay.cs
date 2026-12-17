using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ハンドパワーを個数(◆◆◇ のように)で表示する。プレイヤー用にも敵用にも使える。
///
/// 使い方:
///   ・Canvas の中に、横に並べる入れ物(Horizontal Layout Group 付き)を作る
///   ・その子に、お手本の Image を1つ置いて、Icon Template に入れる
///   ・アイコンの数は、ハンドパワーの最大数に合わせて自動で増える(お手本は非表示になる)
///   ・マスターハンドでは表示しないので、マスターハンドの派生Prefabでは、この表示ごとオフにする
/// </summary>
public class HandPowerDisplay : MonoBehaviour
{
    [Header("Whose Hand Power")]
    [Tooltip("オン=プレイヤーのハンドパワー/オフ=親にいる敵のハンドパワー")]
    [SerializeField] private bool showPlayer = true;

    [Tooltip("(空なら自動)プレイヤーの Player Actions")]
    [SerializeField] private PlayerActions playerActions;

    [Tooltip("(空なら自動)敵の Enemy Brain")]
    [SerializeField] private EnemyBrain enemyBrain;

    [Header("Images (from もちよも)")]
    [Tooltip("お手本のアイコン(Image)。この子が自動で増える")]
    [SerializeField] private Image iconTemplate;

    [Tooltip("溜まっているアイコン(◆)")]
    [SerializeField] private Sprite filledIcon;

    [Tooltip("溜まっていないアイコン(◇)")]
    [SerializeField] private Sprite emptyIcon;

    [Tooltip("大技が撃てるとき(満タン)に、アイコンを点滅させるか")]
    [SerializeField] private bool blinkWhenFull = true;

    [SerializeField, Min(0.1f)] private float blinkSpeed = 4f;

    private readonly List<Image> icons = new List<Image>();
    private int shownPower = -1;
    private int shownMax = -1;

    private void Start()
    {
        if (showPlayer && playerActions == null)
        {
            playerActions = FindAnyObjectByType<PlayerActions>();
        }
        if (!showPlayer && enemyBrain == null)
        {
            enemyBrain = GetComponentInParent<EnemyBrain>();
        }

        if (iconTemplate == null)
        {
            Debug.LogWarning($"{name}:Icon Template が空です");
        }
        else
        {
            iconTemplate.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (iconTemplate == null || !TryRead(out int power, out int max))
        {
            return;
        }

        if (max != shownMax)
        {
            Rebuild(max);
        }
        if (power != shownPower)
        {
            Refresh(power);
        }

        // 満タンのときは点滅させる(大技が撃てる合図)
        float alpha = blinkWhenFull && power >= max && max > 0
            ? 0.6f + 0.4f * Mathf.Sin(Time.time * blinkSpeed * Mathf.PI)
            : 1f;
        foreach (Image icon in icons)
        {
            Color c = icon.color;
            c.a = alpha;
            icon.color = c;
        }
    }

    /// <summary>表示する敵を切り替える(敵が替わったときなど)</summary>
    public void SetEnemy(EnemyBrain newEnemy)
    {
        enemyBrain = newEnemy;
        shownMax = -1;
        shownPower = -1;
    }

    private bool TryRead(out int power, out int max)
    {
        if (showPlayer && playerActions != null)
        {
            power = playerActions.HandPower;
            max = playerActions.MaxHandPower;
            return true;
        }
        if (!showPlayer && enemyBrain != null)
        {
            power = enemyBrain.HandPower;
            max = enemyBrain.MaxHandPower;
            return true;
        }
        power = max = 0;
        return false;
    }

    private void Rebuild(int max)
    {
        foreach (Image icon in icons)
        {
            if (icon != null)
            {
                Destroy(icon.gameObject);
            }
        }
        icons.Clear();

        for (int i = 0; i < max; i++)
        {
            Image icon = Instantiate(iconTemplate, iconTemplate.transform.parent);
            icon.gameObject.SetActive(true);
            icon.name = $"HandPower {i + 1}";
            icons.Add(icon);
        }

        shownMax = max;
        shownPower = -1;
    }

    private void Refresh(int power)
    {
        for (int i = 0; i < icons.Count; i++)
        {
            icons[i].sprite = i < power ? filledIcon : emptyIcon;
        }
        shownPower = power;
    }
}
