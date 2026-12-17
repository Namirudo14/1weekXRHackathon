/// <summary>
/// 技の種類。プレイヤーも敵も、この中から1つを毎小節出す。
/// </summary>
public enum BattleAction
{
    /// <summary>何もしない</summary>
    None,

    /// <summary>指銃(小さい攻撃。ハート0.5)</summary>
    FingerGun,

    /// <summary>ガード(指銃も大技も完全に防ぐ)</summary>
    Guard,

    /// <summary>溜め(ハンドパワーが1増える)</summary>
    Charge,

    /// <summary>大技(大きい攻撃。ハート2。ハンドパワーを使う)</summary>
    BigMove,
}

/// <summary>
/// 技の名前を日本語にする(Consoleの表示用)。
/// </summary>
public static class BattleActionNames
{
    public static string ToJapanese(BattleAction action)
    {
        switch (action)
        {
            case BattleAction.FingerGun: return "指銃";
            case BattleAction.Guard: return "ガード";
            case BattleAction.Charge: return "溜め";
            case BattleAction.BigMove: return "大技";
            default: return "なし";
        }
    }
}

/// <summary>
/// ★攻撃がどうなったか(結果に合わせて、弾の飛び方を変える)
/// </summary>
public enum ShotResult
{
    /// <summary>攻撃していない</summary>
    NoAttack,

    /// <summary>当たった</summary>
    Hit,

    /// <summary>ガードで防がれた(バリアの位置で消える)</summary>
    Blocked,

    /// <summary>相手の攻撃とぶつかって消えた(相殺、または負けた)</summary>
    Clashed,
}
