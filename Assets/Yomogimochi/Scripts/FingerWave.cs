using UnityEngine;

public class FingerWave : MonoBehaviour
{
    [SerializeField] private Transform[] fingers;          // 指の根元ボーン。親指から順に入れる
    [SerializeField] private Vector3 axis = Vector3.right; // 曲げる軸
    [SerializeField] private float angle = 8f;             // 振れ幅（度）
    [SerializeField] private float speed = 2f;             // 速さ
    [SerializeField] private float delayPerFinger = 0.4f;  // 指ごとのズラし。これが波になる

    private Quaternion[] baseRotations;

    private void Awake()
    {
        baseRotations = new Quaternion[fingers.Length];
        for (int i = 0; i < fingers.Length; i++)
        {
            if (fingers[i] != null) baseRotations[i] = fingers[i].localRotation;
        }
    }

    private void LateUpdate()
    {
        for (int i = 0; i < fingers.Length; i++)
        {
            if (fingers[i] == null) continue;

            float t = Time.time * speed - i * delayPerFinger;
            float a = Mathf.Sin(t) * angle;
            fingers[i].localRotation = baseRotations[i] * Quaternion.AngleAxis(a, axis);
        }
    }
}