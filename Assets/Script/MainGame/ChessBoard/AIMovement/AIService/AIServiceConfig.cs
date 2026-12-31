public sealed class AIServiceConfig
{
    public int SkillLevel { get; }
    public int Aggressiveness { get; }
    public int ThinkTimeMs { get; }

    /// <summary>
    /// 引擎回傳 (none) 時是否改走 Fallback。
    /// 標準西洋棋（如 ChaseBattle）應為 false，直接判定無合法步；
    /// 非標準變體（盤面可能無標準國王）可設為 true。
    /// </summary>
    public bool FallbackOnNone { get; }

    /// <summary>
    /// 是否透過 IMoveValidateService 二次驗證引擎著法（避免地形／轉向等自訂規則衝突）。
    /// </summary>
    public bool ValidateEngineMove { get; }

    /// <summary>
    /// 是否禁止引擎移動國王（若命中則轉交 Fallback，取代舊版 _fallbackAI is MGFFallbackAI 判斷）。
    /// </summary>
    public bool ExcludeKingMove { get; }

    /// <summary>
    /// 是否在呼叫 Stockfish 前先執行 ITacticalAdvisorService（Tier 0 斬殺 / Tier 1 防衛 TargetPiece）。
    /// </summary>
    public bool UseTacticalSentinel { get; }

    public AIServiceConfig(
        int skillLevel = 20,
        int aggressiveness = 200,
        int thinkTimeMs = 1000,
        bool fallbackOnNone = false,
        bool validateEngineMove = true,
        bool excludeKingMove = false,
        bool useTacticalSentinel = false)
    {
        SkillLevel = skillLevel;
        Aggressiveness = aggressiveness;
        ThinkTimeMs = thinkTimeMs;
        FallbackOnNone = fallbackOnNone;
        ValidateEngineMove = validateEngineMove;
        ExcludeKingMove = excludeKingMove;
        UseTacticalSentinel = useTacticalSentinel;
    }

    /// <summary>未特別綁定時的預設組</summary>
    public static AIServiceConfig Default => new AIServiceConfig();

    /// <summary>ChaseBattle：標準西洋棋 Mate in X，高強度且 (none) 直接結束</summary>
    public static AIServiceConfig StandardChess => new AIServiceConfig(
        skillLevel: 20,
        aggressiveness: 200,
        thinkTimeMs: 1000,
        fallbackOnNone: false,
        validateEngineMove: true,
        excludeKingMove: false,
        useTacticalSentinel: false);

    /// <summary>NormalBattle：低中強度 + 啟用 TargetPiece 哨兵</summary>
    public static AIServiceConfig NormalBattle => new AIServiceConfig(
        skillLevel: 4,
        aggressiveness: 120,
        thinkTimeMs: 300,
        fallbackOnNone: true,
        validateEngineMove: true,
        excludeKingMove: false,
        useTacticalSentinel: true);

    /// <summary>FinalBattle：中高強度 + 啟用 TargetPiece 哨兵</summary>
    public static AIServiceConfig FinalBattle => new AIServiceConfig(
        skillLevel: 12,
        aggressiveness: 180,
        thinkTimeMs: 600,
        fallbackOnNone: true,
        validateEngineMove: true,
        excludeKingMove: false,
        useTacticalSentinel: true);
}