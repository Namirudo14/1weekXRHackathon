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

    [Header("Gaze (look to select)")]
    [Tooltip("★オン=指銃でなくても、ボタンを見つめ続けると選べる(負けた画面・勝った画面のボタン用。タイトルのロゴはオフのまま)")]
    [SerializeField] private bool allowGaze = false;

    [Tooltip("顔の正面から何度以内なら「見ている」とみなすか")]
    [SerializeField, Range(1f, 30f)] private float gazeAngle = 8f;

    [Tooltip("見つめたまま、何秒たったら選んだことにするか")]
    [SerializeField, Min(0.1f)] private float gazeHoldTime = 1.5f;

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

    private float held;      // 0〜1 の進み具合
    private Transform head;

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
        if (Camera.main != null)
        {
            head = Camera.main.transform;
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
        bool gazing = !locked && allowGaze && IsGazing();

        // 指銃なら Hold Time 秒、見つめるだけなら Gaze Hold Time 秒で 1(=選ぶ)になる
        if (pointing)
        {
            held += holdTime > 0f ? Time.deltaTime / holdTime : 1f;
        }
        else if (gazing)
        {
            held += Time.deltaTime / gazeHoldTime;
        }
        else
        {
            held = 0f;
        }
        UpdateFeedback(pointing || gazing);

        if ((pointing || gazing) && held >= 1f)
        {
            Select();
        }
    }

    private void UpdateFeedback(bool pointing)
    {
        if (holdRing != null)
        {
            holdRing.enabled = pointing;
            holdRing.fillAmount = Mathf.Clamp01(held);
        }
        if (hoverHighlight != null && hoverHighlight.activeSelf != pointing)
        {
            hoverHighlight.SetActive(pointing);
        }
    }

    /// <summary>顔の正面で、このボタンを見ているか</summary>
    private bool IsGazing()
    {
        if (head == null)
        {
            if (Camera.main == null)
            {
                return false;
            }
            head = Camera.main.transform;
        }
        return Vector3.Angle(head.forward, transform.position - head.position) <= gazeAngle;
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