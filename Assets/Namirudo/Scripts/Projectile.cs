using UnityEngine;

/// <summary>
/// 弾(当たり判定つき)。指銃や大技の弾のPrefabの、一番上(親)に付ける。
///   ・発射されると、向いている方向(前 = 青い矢印)にまっすぐ飛ぶ
///   ・敵に当たったら、ダメージを与えて、着弾エフェクトを出して消える
///   ・壁など、ほかのものに当たったら、着弾エフェクトを出して消える
///   ・プレイヤー自身(手や体)と、ほかの弾には当たらない
///
/// Prefabの作り方:
///   親(このスクリプト・Collider・Rigidbody)
///    └ 子(見た目のエフェクト)
/// Rigidbody は自動で「重力なし・物理で動かない」設定になるので、設定しなくてOK。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    [Tooltip("弾の速さ(メートル/秒)")]
    [SerializeField, Min(0.1f)] private float speed = 12f;

    [Tooltip("何秒たったら、何にも当たらなくても消えるか")]
    [SerializeField, Min(0.1f)] private float maxLifetime = 3f;

    [Tooltip("当たったときのエフェクト。空なら、撃った側(PlayerActions)の Impact Prefab を使う")]
    [SerializeField] private GameObject impactPrefab;

    [Tooltip("着弾エフェクトを自動で消すまでの時間(秒)")]
    [SerializeField, Min(0f)] private float impactLifetime = 2f;

    private Rigidbody body;
    private int damage;
    private float age;
    private bool hasHit;
    private bool launched;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;   // 物理の力では動かさず、このスクリプトで動かす
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // 速くてもすり抜けにくくする

        // 当たり判定は「すり抜けて、当たったことだけ知らせる」形にする
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            c.isTrigger = true;
        }
    }

    /// <summary>
    /// 弾を発射する(撃つ側から呼ぶ)。
    /// </summary>
    /// <param name="direction">飛ばす方向</param>
    /// <param name="damageAmount">当たったときのダメージ(単位)</param>
    /// <param name="fallbackImpactPrefab">この弾に着弾エフェクトがないときに使うエフェクト</param>
    public void Launch(Vector3 direction, int damageAmount, GameObject fallbackImpactPrefab)
    {
        if (direction.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(direction);
        }
        damage = damageAmount;
        launched = true;
        if (impactPrefab == null)
        {
            impactPrefab = fallbackImpactPrefab;
        }
    }

    private void FixedUpdate()
    {
        // ★撃たれていない弾(エフェクトや手元の玉として置いたもの)は、動かない
        if (hasHit || !launched)
        {
            return;
        }

        body.MovePosition(body.position + transform.forward * (speed * Time.fixedDeltaTime));

        age += Time.fixedDeltaTime;
        if (age >= maxLifetime)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // ★撃たれていない弾は、当たってもダメージを与えない
        if (hasHit || !launched)
        {
            return;
        }

        // プレイヤー自身(Camera Rig の中のもの)には当たらない
        if (other.GetComponentInParent<PlayerActions>() != null)
        {
            return;
        }

        // ほかの弾には当たらない
        if (other.GetComponentInParent<Projectile>() != null)
        {
            return;
        }

        hasHit = true;

        // 敵に当たったらダメージ
        Health health = other.GetComponentInParent<Health>();
        if (health != null && !health.IsDead)
        {
            health.TakeDamage(damage);
            Debug.Log($"命中!{health.name} のHP:ハート{health.CurrentHearts}");
        }
        else
        {
            Debug.Log($"{other.name} に当たった(敵ではない)");
        }

        // 着弾エフェクト
        if (impactPrefab != null)
        {
            GameObject impact = Instantiate(impactPrefab, transform.position, Quaternion.LookRotation(-transform.forward));
            if (impactLifetime > 0f)
            {
                Destroy(impact, impactLifetime);
            }
        }

        Destroy(gameObject);
    }
}