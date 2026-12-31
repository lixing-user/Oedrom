public enum BoardLightingMood
{
    Normal,         // 標準待機（MGF 自由選擇期 / Battle 玩家回合基準）
    FocusBoard,     // 聚焦棋盤（操作棋子中 / 出牌後引導）
    SetupDim,       // 暗場佈陣（Battle 佈陣面板開啟時）
    EnemyTurn       // 敵方回合（壓暗區隔非玩家操作期）
}

public enum CardLightMode
{
    Active,         // 全亮（可出牌）
    SoftDim,        // 微暗（未鎖定，可回頭選牌）
    Locked          // 深暗（已鎖定 / 非玩家回合）
}

public enum ActivePieceBreathMode
{
    Off,            // 關閉
    WeakBreath,     // 微弱呼吸（提示可操作）
    StrongBreath,   // 強烈呼吸（強引導下一步）
    Steady          // 穩定高亮（拿起棋子瞄準中）
}

public interface IBoardLightingView
{
    /// <summary>供 Director 透過 PieceView.SetActivePieceLight 開關棋子專屬光層</summary>
    uint ActivePieceLayerBit { get; }

    void SetMood(BoardLightingMood mood);
    void PlayMainLightPulse(BoardLightingMood settleMood = BoardLightingMood.FocusBoard);
    void SetCardLight(CardLightMode mode);
    void SetActivePieceBreath(ActivePieceBreathMode mode);
    void StopAllEffects();
}