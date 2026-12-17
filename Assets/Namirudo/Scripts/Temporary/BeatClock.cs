using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 決めたテンポ(BPM)で「今、何拍目か」を知らせる、メトロノームのようなもの。
/// (千夜さんのビート管理ができるまでの仮のもの)
///
/// 使い方:
///   ・シーンに1つだけ置く(GameManagerに付ける)
///   ・拍が来るたびに、Beat(スクリプト用)と onBeat(Inspector用)で「何拍目か(1〜4)」を知らせる
///   ・BeatInBar で「今、小節の中のどのあたりか(1.0〜4.99…)」が分かる(指銃の判定に使う)
///
/// 音とずれないように、Unityの音の時計(AudioSettings.dspTime)を基準にしている。
/// </summary>
public class BeatClock : MonoBehaviour
{
    [Header("テンポ")]
    [Tooltip("1分間の拍の数。敵ごとに変える予定(後半ほど速く)")]
    [SerializeField, Min(30f)] private float bpm = 120f;

    [Tooltip("1小節の拍の数")]
    [SerializeField, Range(1, 8)] private int beatsPerBar = 4;

    [Tooltip("再生してから最初の拍が来るまでの時間(秒)")]
    [SerializeField, Min(0f)] private float startDelay = 1f;

    [Tooltip("ゲーム開始と同時に自動で動かすか")]
    [SerializeField] private bool playOnStart = true;

    [Header("テスト用のクリック音(なくてもOK)")]
    [Tooltip("音を鳴らすAudioSource")]
    [SerializeField] private AudioSource clickSource;

    [Tooltip("2〜4拍目の音")]
    [SerializeField] private AudioClip clickClip;

    [Tooltip("1拍目の音(空なら2〜4拍目と同じ音)")]
    [SerializeField] private AudioClip accentClip;

    [Header("イベント")]
    [Tooltip("拍が来たとき(引数:何拍目か 1〜4)")]
    public UnityEvent<int> onBeat;

    /// <summary>拍が来たとき(引数:何拍目か 1〜4)。スクリプトから使う</summary>
    public event Action<int> Beat;

    public float Bpm => bpm;
    public int BeatsPerBar => beatsPerBar;
    public double SecondsPerBeat => 60.0 / bpm;
    public bool IsRunning { get; private set; }

    /// <summary>今までに来た拍の数</summary>
    public long BeatCount { get; private set; }

    private double startDspTime;

    private void Start()
    {
        if (playOnStart)
        {
            StartClock();
        }
    }

    /// <summary>メトロノームを動かし始める</summary>
    public void StartClock()
    {
        startDspTime = AudioSettings.dspTime + startDelay;
        BeatCount = 0;
        IsRunning = true;
    }

    /// <summary>
    /// ★決めた時刻(AudioSettings.dspTime)に、最初の拍が来るように動かし始める。
    /// 曲と拍をぴったり合わせるときに使う(BattleSequence から呼ぶ)。
    /// </summary>
    public void StartClockAt(double firstBeatDspTime)
    {
        startDspTime = firstBeatDspTime;
        BeatCount = 0;
        IsRunning = true;
    }

    /// <summary>メトロノームを止める</summary>
    public void StopClock()
    {
        IsRunning = false;
    }

    /// <summary>
    /// テンポを変える(敵が変わったときなど)。次の拍から新しいテンポになる。
    /// </summary>
    public void SetBpm(float newBpm)
    {
        if (newBpm < 30f)
        {
            return;
        }

        if (IsRunning)
        {
            // 次の拍の時刻を変えずに、そこから新しいテンポで数え直す
            double nextBeatTime = BeatTime(BeatCount);
            bpm = newBpm;
            startDspTime = nextBeatTime - BeatCount * SecondsPerBeat;
        }
        else
        {
            bpm = newBpm;
        }
    }

    /// <summary>
    /// 今、小節の中のどのあたりか(1.0 〜 4.99…)。
    /// 例:2.5なら「2拍目と3拍目のちょうど間」。止まっているときや、最初の拍の前は0。
    /// </summary>
    public float BeatInBar
    {
        get
        {
            if (!IsRunning)
            {
                return 0f;
            }

            double beats = (AudioSettings.dspTime - startDspTime) / SecondsPerBeat;
            if (beats < 0)
            {
                return 0f;
            }

            double inBar = beats % beatsPerBar;
            return (float)inBar + 1f;
        }
    }

    private void Update()
    {
        if (!IsRunning)
        {
            return;
        }

        double now = AudioSettings.dspTime;

        // 前のフレームから今までに来た拍を、順番に知らせる
        while (now >= BeatTime(BeatCount))
        {
            int beatInBar = (int)(BeatCount % beatsPerBar) + 1;
            BeatCount++;

            PlayClick(beatInBar);
            Beat?.Invoke(beatInBar);
            onBeat?.Invoke(beatInBar);
        }
    }

    private double BeatTime(long index)
    {
        return startDspTime + index * SecondsPerBeat;
    }

    private void PlayClick(int beatInBar)
    {
        if (clickSource == null)
        {
            return;
        }

        AudioClip clip = (beatInBar == 1 && accentClip != null) ? accentClip : clickClip;
        if (clip != null)
        {
            clickSource.PlayOneShot(clip);
        }
    }
}