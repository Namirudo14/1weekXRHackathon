using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 「見た目だけの弾」。当たり判定はなく、決めた場所まで飛んで消える。
/// 使う場面:
///   ・敵の弾(プレイヤーに向かって飛び、着いたらダメージ)
///   ・ガードされた弾(バリアの位置で消える)
///   ・相殺された弾(真ん中でぶつかって消える)
/// 弾のPrefabに Projectile が付いていても、ここでは当たり判定を外して使う。
/// </summary>
public class VisualShot : MonoBehaviour
{
    /// <summary>
    /// 見た目だけの弾を飛ばす。
    /// </summary>
    /// <param name="prefab">弾のPrefab(空なら見た目なしで、時間だけ待つ)</param>
    /// <param name="from">出発する場所</param>
    /// <param name="to">着く場所</param>
    /// <param name="speed">速さ(メートル/秒)</param>
    /// <param name="arriveEffect">着いたときに出すエフェクト(空でもよい)</param>
    /// <param name="effectLifetime">エフェクトを消すまでの時間(秒)</param>
    /// <param name="onArrive">着いたときにすること(ダメージなど)</param>
    public static void Fire(GameObject prefab, Vector3 from, Vector3 to, float speed,
        GameObject arriveEffect, float effectLifetime, Action onArrive)
    {
        Vector3 direction = to - from;
        Quaternion rotation = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : Quaternion.identity;

        GameObject shot = prefab != null ? Instantiate(prefab, from, rotation) : new GameObject("VisualShot");
        MakeVisualOnly(shot);

        VisualShot mover = shot.AddComponent<VisualShot>();
        mover.StartCoroutine(mover.Fly(from, to, Mathf.Max(0.1f, speed), arriveEffect, effectLifetime, onArrive));
    }

    /// <summary>当たり判定と、勝手に飛ぶ仕組みを外す(見た目だけのエフェクトにする)</summary>
    public static void MakeVisualOnly(GameObject shot)
    {
        foreach (Projectile projectile in shot.GetComponentsInChildren<Projectile>(true))
        {
            projectile.enabled = false;
        }
        foreach (Collider collider in shot.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
        }
        foreach (Rigidbody body in shot.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
        }
    }

    private IEnumerator Fly(Vector3 from, Vector3 to, float speed, GameObject arriveEffect, float effectLifetime, Action onArrive)
    {
        float duration = Vector3.Distance(from, to) / speed;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            transform.position = Vector3.Lerp(from, to, elapsed / duration);
            elapsed += Time.deltaTime;
            yield return null;
        }
        transform.position = to;

        onArrive?.Invoke();

        if (arriveEffect != null)
        {
            GameObject effect = Instantiate(arriveEffect, to, Quaternion.LookRotation(from - to));
            if (effectLifetime > 0f)
            {
                Destroy(effect, effectLifetime);
            }
        }

        Destroy(gameObject);
    }
}