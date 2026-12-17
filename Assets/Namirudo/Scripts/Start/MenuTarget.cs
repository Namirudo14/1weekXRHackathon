using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 指銃で狙って選ぶボタン(タイトルのロゴ、「やり直す」「諦める」「タイトルへ」など)。
/// 空間に置いたオブジェクトに付ける。当たり判定(Collider)はいらない。
///
/// 使い方:指銃の形で、このオブジェクトを指したまま Hold Time 秒たつと「撃った」ことになり、
///         On Selected に入れたことが起きる。
/// 画面が変わってから少しの間(GameFlow の Input Lock Seconds)は、反応しない。
/// </summary>
public class MenuTarget : MonoBehaviour
{
    /// <summary>この時刻までは、どのボタンも反応しない(GameFlow が決める)</summary>
    public static float LockUntil;

    [Header("References (auto if empty)")]
    [SerializeField] private PlayerActions playerActions;

    [Header("Aim")]
    [Tooltip("指したまま、何秒たったら選んだことにするか")]
    [SerializeField, Min(0f)] private float holdTime = 0.6f;

    [Tooltip("どのくらいずれていても「指している」とみなすか(度)。大きいほど当てやすい")]
    [SerializeField, Range(1f, 45f)] private float maxAngle = 12f;

    [Header("Feedback (optional)")]
    [Tooltip("狙っている間に溜まっていく輪(Image の Image Type を Filled、Fill Method を Radial 360)")]
    [SerializeField] private Image holdRing;

    [Tooltip("狙っている間だけ表示するもの(光る枠など)")]
    [SerializeField] private GameObject hoverHighlight;

    [Tooltip("選んだときに出すエフェクト(Hit_Enemy など)")]
    [SerializeField] private GameObject selectEffectPrefab;

    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip selectSound;

    [Header("Test Key (without headset)")]
    [Tooltip("このキーを押すと、すぐ選んだことになる")]
    [SerializeField] private Key testKey = Key.Enter;

    [Header("Events")]
    [Tooltip("選ばれたとき(撃たれたとき)にすること")]
    public UnityEvent onSelected;

    private float held;

    private void OnEnable()
    {
        held = 0f;
        UpdateFeedback(false);
    }

    private void Start()
    {
        if (playerActions == null)
        {
            playerActions = FindAnyObjectByType<PlayerActions>();
        }
    }

    private void Update()
    {
        bool locked = Time.time < LockUntil;

        // キーボードでテスト
        if (!locked && Keyboard.current != null && Keyboard.current[testKey].wasPressedThisFrame)
        {
            Select();
            return;
        }

        bool pointing = !locked && playerActions != null
            && playerActions.IsFingerGunPointingAt(transform.position, maxAngle);

        held = pointing ? held + Time.deltaTime : 0f;
        UpdateFeedback(pointing);

        if (pointing && held >= holdTime)
        {
            Select();
        }
    }

    private void UpdateFeedback(bool pointing)
    {
        if (holdRing != null)
        {
            holdRing.enabled = pointing;
            holdRing.fillAmount = holdTime > 0f ? Mathf.Clamp01(held / holdTime) : 1f;
        }
        if (hoverHighlight != null && hoverHighlight.activeSelf != pointing)
        {
            hoverHighlight.SetActive(pointing);
        }
    }

    /// <summary>選ぶ(撃たれた)</summary>
    public void Select()
    {
        held = 0f;
        UpdateFeedback(false);

        if (selectEffectPrefab != null)
        {
            GameObject effect = Instantiate(selectEffectPrefab, transform.position, transform.rotation);
            Destroy(effect, 2f);
        }
        if (audioSource != null && selectSound != null)
        {
            audioSource.PlayOneShot(selectSound);
        }

        Debug.Log($"「{name}」が選ばれました");
        onSelected?.Invoke();
    }
}