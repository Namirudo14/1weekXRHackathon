using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// 敵を順番に出す仕組み。GameManager に1つだけ置く。
///
/// 流れ:
///   1体目が下からせり上がって登場 → その敵の曲とBPMに切り替え → 戦う
///   → 倒す → やられ演出が終わるのを待つ → (少し待つ) → 次の敵が登場 → …
///   → 最後の敵を倒したら「勝ち」
///   負けたら「負け」を出して、「やり直す」(同じ敵から)か「諦める」(タイトルへ)を待つ
///
/// 敵ごとの設定(Prefab・BPM・曲)は、Inspector の Enemies に並べる。
/// </summary>
public class BattleSequence : MonoBehaviour
{
    [Serializable]
    public class EnemyEntry
    {
        [Tooltip("敵のPrefab(Enemy_Golem など。Enemy_Base の派生)")]
        public GameObject prefab;

        [Tooltip("この敵と戦うときのBPM(曲のBPMと同じにする)")]
        [Min(30f)] public float bpm = 120f;

        [Tooltip("この敵と戦うときの曲(空なら曲なし)。下の Music Loop を入れるときは、最初の1回だけ流れる部分(イントロ)")]
        public AudioClip music;

        [Tooltip("★イントロのあとに、くり返し流す部分(boss_BGM_loop など)。空なら Music をくり返す")]
        public AudioClip musicLoop;

        [Tooltip("曲の何秒目に、最初の拍(1拍目)が来るか(秒。千夜さんに聞いた値。曲がないときは0)")]
        [Min(0f)] public float firstBeatOffset = 0f;

        [Tooltip("★この敵が登場するときの音(enemy_in、ボスは boss_in)")]
        public AudioClip appearSound;
    }

    [Header("Start")]
    [Tooltip("★ゲーム開始と同時に、バトルを始めるか。タイトル画面(GameFlow)を使うときはオフにする")]
    [SerializeField] private bool autoStart = true;

    [Header("Enemies (in order)")]
    [Tooltip("出てくる順番に並べる(1体目・2体目・3体目)")]
    [SerializeField] private EnemyEntry[] enemies;

    [Header("Spawn Position")]
    [Tooltip("★オン=プレイヤーの正面に、プレイヤーの方を向けて出す(おすすめ)/オフ=下の Spawn Point に出す")]
    [SerializeField] private bool spawnInFrontOfPlayer = true;

    [Tooltip("プレイヤーの目(CenterEyeAnchor)。空なら Main Camera")]
    [SerializeField] private Transform playerHead;

    [Tooltip("★プレイヤーから何メートル先に出すか")]
    [SerializeField, Min(0.5f)] private float spawnDistance = 2.5f;

    [Tooltip("★敵の足元の高さ(メートル。ヘッドセットでは0が床)")]
    [SerializeField] private float spawnHeight = 0f;

    [Tooltip("★敵が後ろを向いてしまうときは 180 にする(モデルの正面の向きが逆のとき)")]
    [SerializeField] private float faceYawOffset = 0f;

    [Tooltip("Spawn In Front Of Player がオフのときに、敵が立つ場所")]
    [SerializeField] private Transform spawnPoint;

    [Header("Appear (下からせり上がる)")]
    [Tooltip("どのくらい下から出てくるか(メートル)")]
    [SerializeField, Min(0f)] private float riseDistance = 2f;

    [Tooltip("せり上がるのにかける時間(秒)")]
    [SerializeField, Min(0.01f)] private float riseDuration = 1.5f;

    [Tooltip("登場するときに、足元に出すエフェクト(魔法陣など。空でもOK)")]
    [SerializeField] private GameObject appearEffectPrefab;

    [SerializeField, Min(0f)] private float appearEffectLifetime = 3f;

    [Header("Waits (seconds)")]
    [Tooltip("ゲームが始まってから、1体目が出てくるまでの時間")]
    [SerializeField, Min(0f)] private float waitBeforeFirstEnemy = 1f;

    [Tooltip("敵のやられ演出が終わってから、次の敵が出てくるまでの時間")]
    [SerializeField, Min(0f)] private float waitBetweenEnemies = 2f;

    [Tooltip("登場が終わってから、曲と拍が始まるまでの時間")]
    [SerializeField, Min(0.1f)] private float waitBeforeMusic = 0.5f;

    [Header("Rhythm Calibration")]
    [Tooltip("★全部の拍を、曲に対してどれだけ遅らせるか(秒)。拍が曲より早く感じたらプラス、遅く感じたらマイナス。Bluetoothイヤホンは0.15〜0.25くらい")]
    [SerializeField, Range(-0.5f, 0.5f)] private float audioLatency = 0f;

    [Tooltip("★敵を倒したときに、曲を消していく時間(秒)。0ならすぐ止める")]
    [SerializeField, Min(0f)] private float musicFadeOutTime = 1.5f;

    [Tooltip("最後の敵のやられ演出が終わってから、「勝ち」を出すまでの時間")]
    [SerializeField, Min(0f)] private float waitBeforeWin = 1f;

    [Header("References (auto if empty)")]
    [SerializeField] private BeatClock beatClock;
    [SerializeField] private PlayerActions playerActions;
    [SerializeField] private Health playerHealth;
    [SerializeField] private ResultDisplay resultDisplay;

    [Tooltip("曲を鳴らす Audio Source(GameManager に付ける。Play On Awake はオフ)")]
    [SerializeField] private AudioSource musicSource;

    [Header("Sound Effects")]
    [Tooltip("★効果音を鳴らす Audio Source(BGM用とは別のもの。Play On Awake はオフ)")]
    [SerializeField] private AudioSource sfxSource;

    [Tooltip("★敵を倒したときの音(beat_enemy)")]
    [SerializeField] private AudioClip enemyDefeatedSound;

    [Tooltip("★全部倒して勝ったときの音(win)")]
    [SerializeField] private AudioClip winSound;

    [Tooltip("★負けたときの音(lose)")]
    [SerializeField] private AudioClip loseSound;

    [Tooltip("★やり直すときの音(retry)")]
    [SerializeField] private AudioClip retrySound;

    [Tooltip("★プレイヤーが撃たれたときの音(damage)")]
    [SerializeField] private AudioClip playerDamageSound;

    [Tooltip("★敵が撃たれたときの音(空なら鳴らさない)")]
    [SerializeField] private AudioClip enemyDamageSound;

    [Tooltip("★HPが少なくなったときの音(alert_lowHP)")]
    [SerializeField] private AudioClip lowHpSound;

    [Tooltip("★この量以下になったら、HPが少ない音を鳴らす(1 = ハート半分。2 = ハート1つ)")]
    [SerializeField, Min(1)] private int lowHpUnits = 2;

    [Header("Give Up")]
    [Tooltip("「諦める」でもどるシーンの名前(タイトル画面ができたら入れる。空なら今のシーンを最初からやり直す)")]
    [SerializeField] private string titleSceneName = "";

    [Header("Test Keys (without headset)")]
    [SerializeField] private bool useKeyboard = true;
    [Tooltip("負けたあと:やり直す")]
    [SerializeField] private Key retryKey = Key.R;
    [Tooltip("負けたあと:諦める")]
    [SerializeField] private Key giveUpKey = Key.Escape;
    [Tooltip("テスト用:今の敵をすぐに倒す")]
    [SerializeField] private Key killEnemyKey = Key.N;

    [Header("Events")]
    [Tooltip("敵が登場し終わったとき(引数:何体目か。0から数える)")]
    public UnityEvent<int> onEnemyAppeared;

    [Tooltip("全部の敵を倒したとき")]
    public UnityEvent onAllCleared;

    [Tooltip("プレイヤーが負けたとき(やり直す/諦めるのボタンを出すのに使う)")]
    public UnityEvent onPlayerLost;

    // ===== 外から見られる状態 =====

    /// <summary>今、何体目と戦っているか(0から数える)</summary>
    public int CurrentIndex { get; private set; }

    /// <summary>今の敵</summary>
    public GameObject CurrentEnemy { get; private set; }

    /// <summary>負けて、やり直す/諦めるを待っているか</summary>
    public bool WaitingForRetry { get; private set; }

    private Coroutine running;
    private Coroutine fadeRoutine;
    private float musicVolume = -1f;
    private AudioSource musicLoopSource;

    /// <summary>ループ部分を鳴らす Audio Source(BGM用と同じ設定で、自動で作る)</summary>
    private AudioSource GetLoopSource()
    {
        if (musicLoopSource == null)
        {
            musicLoopSource = musicSource.gameObject.AddComponent<AudioSource>();
            musicLoopSource.playOnAwake = false;
            musicLoopSource.volume = musicSource.volume;
            musicLoopSource.outputAudioMixerGroup = musicSource.outputAudioMixerGroup;
            musicLoopSource.spatialBlend = musicSource.spatialBlend;
        }
        return musicLoopSource;
    }
    private int lastPlayerUnits;

    // ===================================================================

    private void Start()
    {
        if (beatClock == null) beatClock = FindAnyObjectByType<BeatClock>();
        if (playerActions == null) playerActions = FindAnyObjectByType<PlayerActions>();
        if (playerHealth == null && playerActions != null) playerHealth = playerActions.GetComponent<Health>();
        if (resultDisplay == null) resultDisplay = FindAnyObjectByType<ResultDisplay>();

        if (musicSource != null)
        {
            musicVolume = musicSource.volume;
        }

        if (playerHealth != null)
        {
            playerHealth.onDied.AddListener(OnPlayerDied);
            playerHealth.onDamaged.AddListener(OnPlayerDamaged);
            lastPlayerUnits = playerHealth.CurrentUnits;
        }

        if (enemies == null || enemies.Length == 0)
        {
            Debug.LogWarning($"{name}:Enemies に敵が1体も入っていません");
            return;
        }

        if (autoStart)
        {
            BeginBattle();
        }
        else
        {
            // タイトル画面の間は、拍を止めておく
            StartCoroutine(StopClockNextFrame());
        }
    }

    /// <summary>★1体目からバトルを始める(タイトル画面から呼ぶ)</summary>
    public void BeginBattle()
    {
        if (enemies == null || enemies.Length == 0)
        {
            return;
        }
        if (running != null)
        {
            StopCoroutine(running);
        }
        WaitingForRetry = false;
        running = StartCoroutine(StartBattle(0, waitBeforeFirstEnemy));
    }

    private IEnumerator StopClockNextFrame()
    {
        yield return null;
        StopMusicAndClock();
    }

    private void Update()
    {
        if (!useKeyboard || Keyboard.current == null)
        {
            return;
        }

        if (WaitingForRetry && Keyboard.current[retryKey].wasPressedThisFrame)
        {
            Retry();
        }
        if (WaitingForRetry && Keyboard.current[giveUpKey].wasPressedThisFrame)
        {
            GiveUp();
        }
        if (Keyboard.current[killEnemyKey].wasPressedThisFrame && CurrentEnemy != null)
        {
            Health enemyHealth = CurrentEnemy.GetComponent<Health>();
            if (enemyHealth != null && !enemyHealth.IsDead)
            {
                Debug.Log("テスト:今の敵を倒します");
                enemyHealth.TakeDamage(enemyHealth.CurrentUnits);
            }
        }
    }

    // ─────────────────────────────────────────────
    // 敵を出す

    private IEnumerator StartBattle(int index, float waitBefore)
    {
        // ほかのスクリプトが先に拍を動かしていても、いったん止める
        yield return null;
        StopMusicAndClock();

        if (waitBefore > 0f)
        {
            yield return new WaitForSeconds(waitBefore);
        }

        CurrentIndex = index;
        EnemyEntry entry = enemies[index];
        if (entry.prefab == null)
        {
            Debug.LogWarning($"{name}:{index + 1}体目の Prefab が空です");
            yield break;
        }

        // 前の敵(倒れて消えたもの)を片付ける
        if (CurrentEnemy != null)
        {
            Destroy(CurrentEnemy);
            CurrentEnemy = null;
        }

        // プレイヤーを元に戻す(HP全回復、ハンドパワー0)
        if (playerHealth != null) playerHealth.ResetHealth();
        if (playerActions != null) playerActions.ResetForBattle();

        // ① 下から、せり上がって登場
        GetSpawnPose(out Vector3 position, out Quaternion rotation);
        Vector3 startPosition = position - Vector3.up * riseDistance;
        CurrentEnemy = Instantiate(entry.prefab, startPosition, rotation);
        CurrentEnemy.name = entry.prefab.name;
        PlaySfx(entry.appearSound);
        Debug.Log($"{index + 1}体目の敵「{CurrentEnemy.name}」が登場!(BPM {entry.bpm})");

        if (appearEffectPrefab != null)
        {
            GameObject effect = Instantiate(appearEffectPrefab, position, rotation);
            if (appearEffectLifetime > 0f)
            {
                Destroy(effect, appearEffectLifetime);
            }
        }

        float elapsed = 0f;
        while (elapsed < riseDuration && CurrentEnemy != null)
        {
            float t = elapsed / riseDuration;
            float eased = 1f - (1f - t) * (1f - t); // 最後がゆっくりになる
            CurrentEnemy.transform.position = Vector3.Lerp(startPosition, position, eased);
            elapsed += Time.deltaTime;
            yield return null;
        }
        if (CurrentEnemy == null)
        {
            yield break;
        }
        CurrentEnemy.transform.position = position;

        // ★位置を調べるための記録(出す場所・敵の位置・見た目の位置)
        Transform visual = EnemyHitFeedback.FindVisual(CurrentEnemy.transform);
        Renderer body = CurrentEnemy.GetComponentInChildren<SkinnedMeshRenderer>();
        string headInfo = playerHead != null ? playerHead.position.ToString("F2") : "なし";
        Debug.Log($"[位置] 出し方:{(spawnInFrontOfPlayer ? "プレイヤーの正面" : spawnPoint != null ? "Spawn Point「" + spawnPoint.name + "」" : "決まった場所")} / 出す場所:{position.ToString("F2")} / 敵の位置:{CurrentEnemy.transform.position.ToString("F2")} / visual の位置:{visual.position.ToString("F2")} / 体の見た目の中心:{(body != null ? body.bounds.center.ToString("F2") : "なし")} / プレイヤーの目:{headInfo}");

        // 倒されたときの知らせを受け取る
        Health enemyHealth = CurrentEnemy.GetComponent<Health>();
        if (enemyHealth != null)
        {
            enemyHealth.onDied.AddListener(OnEnemyDied);
            // ★敵が撃たれたときの音(HPが減ったときだけ)
            int lastEnemyUnits = enemyHealth.CurrentUnits;
            enemyHealth.onDamaged.AddListener((current, max) =>
            {
                if (current < lastEnemyUnits && current > 0)
                {
                    PlaySfx(enemyDamageSound);
                }
                lastEnemyUnits = current;
            });
        }
        EnemyDeath enemyDeath = CurrentEnemy.GetComponent<EnemyDeath>();
        if (enemyDeath != null)
        {
            enemyDeath.onDeathFinished.AddListener(OnEnemyDeathFinished);
        }
        else
        {
            Debug.LogWarning($"{CurrentEnemy.name}:Enemy Death がありません。倒しても次の敵が出ません");
        }

        onEnemyAppeared?.Invoke(index);

        // ② 曲と拍を、ぴったり同時に始める
        yield return new WaitForSeconds(waitBeforeMusic);
        StartMusicAndClock(entry);
        running = null;
    }

    private void GetSpawnPose(out Vector3 position, out Quaternion rotation)
    {
        // ★プレイヤーの正面に、プレイヤーの方を向けて出す
        if (spawnInFrontOfPlayer)
        {
            if (playerHead == null && Camera.main != null)
            {
                playerHead = Camera.main.transform;
            }
            Vector3 headPosition = playerHead != null ? playerHead.position : Vector3.zero;
            Vector3 forward = playerHead != null ? Vector3.ProjectOnPlane(playerHead.forward, Vector3.up).normalized : Vector3.forward;
            if (forward == Vector3.zero)
            {
                forward = Vector3.forward;
            }

            position = new Vector3(headPosition.x, spawnHeight, headPosition.z) + forward * spawnDistance;
            rotation = Quaternion.LookRotation(-forward) * Quaternion.Euler(0f, faceYawOffset, 0f);
            return;
        }

        if (spawnPoint != null)
        {
            position = spawnPoint.position;
            rotation = spawnPoint.rotation;
        }
        else
        {
            position = new Vector3(0f, 0.2f, 2.5f);
            rotation = Quaternion.Euler(0f, 180f, 0f);
        }
    }

    private void StartMusicAndClock(EnemyEntry entry)
    {
        if (beatClock == null)
        {
            Debug.LogWarning($"{name}:BeatClock が見つかりません");
            return;
        }

        beatClock.SetBpm(entry.bpm);

        // 少し先の時刻を決めて、その時刻に曲を鳴らし始める(音のずれを防ぐため)
        double startTime = AudioSettings.dspTime + 0.2;

        if (musicSource != null && entry.music != null)
        {
            musicSource.clip = entry.music;
            if (entry.musicLoop == null)
            {
                musicSource.loop = true;
                musicSource.PlayScheduled(startTime);
            }
            else
            {
                // ★イントロを1回流して、終わった瞬間にループ部分をつなげる(すき間が出ないように時刻で予約する)
                musicSource.loop = false;
                musicSource.PlayScheduled(startTime);

                AudioSource loopSource = GetLoopSource();
                loopSource.clip = entry.musicLoop;
                loopSource.loop = true;
                double introLength = (double)entry.music.samples / entry.music.frequency;
                loopSource.PlayScheduled(startTime + introLength);
            }
        }

        // 曲の「最初の拍」の時刻に、拍を合わせる
        beatClock.StartClockAt(startTime + entry.firstBeatOffset + audioLatency);
    }

    private void StopMusicAndClock()
    {
        if (beatClock != null)
        {
            beatClock.StopClock();
        }
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }
        StopSource(musicSource);
        StopSource(musicLoopSource);
    }

    /// <summary>★止める(予約されている再生も取り消して、音量を元に戻す)</summary>
    private void StopSource(AudioSource source)
    {
        if (source == null)
        {
            return;
        }
        if (source.clip != null)
        {
            source.SetScheduledEndTime(AudioSettings.dspTime);
        }
        source.Stop();
        source.clip = null;
        source.volume = musicVolume > 0f ? musicVolume : source.volume;
    }

    /// <summary>★曲を少しずつ小さくして止める</summary>
    private IEnumerator FadeOutMusic()
    {
        float start = musicSource != null ? musicSource.volume : 1f;
        float elapsed = 0f;
        while (elapsed < musicFadeOutTime)
        {
            float volume = Mathf.Lerp(start, 0f, elapsed / musicFadeOutTime);
            if (musicSource != null) musicSource.volume = volume;
            if (musicLoopSource != null) musicLoopSource.volume = volume;
            elapsed += Time.deltaTime;
            yield return null;
        }
        fadeRoutine = null;
        StopSource(musicSource);
        StopSource(musicLoopSource);
    }

    // ─────────────────────────────────────────────
    // 敵を倒したとき

    private void OnEnemyDied()
    {
        PlaySfx(enemyDefeatedSound);

        // 倒れている間は、拍を止める(次の敵まで技の判定をしない)
        if (beatClock != null)
        {
            beatClock.StopClock();
        }

        // ★曲を少しずつ消す(休憩の間は静かにする)
        if (musicFadeOutTime > 0f)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeOutMusic());
        }
        else
        {
            StopSource(musicSource);
            StopSource(musicLoopSource);
        }
    }

    private void OnEnemyDeathFinished()
    {
        if (WaitingForRetry)
        {
            return;
        }

        int next = CurrentIndex + 1;
        if (next < enemies.Length)
        {
            running = StartCoroutine(StartBattle(next, waitBetweenEnemies));
        }
        else
        {
            running = StartCoroutine(AllCleared());
        }
    }

    private IEnumerator AllCleared()
    {
        if (waitBeforeWin > 0f)
        {
            yield return new WaitForSeconds(waitBeforeWin);
        }
        StopMusicAndClock();
        Debug.Log("全部の敵を倒した!勝ち!");
        PlaySfx(winSound);
        if (resultDisplay != null)
        {
            resultDisplay.ShowWin();
        }
        onAllCleared?.Invoke();
        running = null;
    }

    // ─────────────────────────────────────────────
    // 負けたとき

    private void OnPlayerDied()
    {
        if (WaitingForRetry)
        {
            return;
        }
        WaitingForRetry = true;
        StopMusicAndClock();
        PlaySfx(loseSound);

        if (resultDisplay != null && !resultDisplay.IsDecided)
        {
            resultDisplay.ShowLose();
        }

        Debug.Log($"負け…「やり直す」=キー{retryKey}/「諦める」=キー{giveUpKey}");
        onPlayerLost?.Invoke();
    }

    /// <summary>やり直す:負けた敵と、もう一度戦う</summary>
    public void Retry()
    {
        if (!WaitingForRetry)
        {
            return;
        }
        WaitingForRetry = false;

        if (running != null)
        {
            StopCoroutine(running);
        }
        if (CurrentEnemy != null)
        {
            Destroy(CurrentEnemy);
            CurrentEnemy = null;
        }
        if (resultDisplay != null)
        {
            resultDisplay.Hide();
        }

        Debug.Log($"やり直し:{CurrentIndex + 1}体目から");
        PlaySfx(retrySound);
        running = StartCoroutine(StartBattle(CurrentIndex, 0.5f));
    }

    /// <summary>★HPが減って、少なくなったら音を鳴らす(回復したときは鳴らさない)</summary>
    private void OnPlayerDamaged(int current, int max)
    {
        if (current < lastPlayerUnits)
        {
            PlaySfx(playerDamageSound);
            if (current > 0 && current <= lowHpUnits)
            {
                PlaySfx(lowHpSound);
            }
        }
        lastPlayerUnits = current;
    }

    private void PlaySfx(AudioClip clip)
    {
        if (sfxSource != null && clip != null)
        {
            sfxSource.PlayOneShot(clip);
        }
    }

    /// <summary>諦める:タイトルへ戻る</summary>
    public void GiveUp()
    {
        WaitingForRetry = false;
        StopMusicAndClock();

        string sceneName = string.IsNullOrEmpty(titleSceneName) ? SceneManager.GetActiveScene().name : titleSceneName;
        Debug.Log($"諦める:「{sceneName}」へ");
        SceneManager.LoadScene(sceneName);
    }
}