using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

public enum HintReason
{
    WinningCapture,   // 吃掉對方 target piece 就能立即獲勝
    DefendTarget,     // 你的 target piece 正受威脅
    ApproachTarget,   // 朝對方 target piece 逼近
    EngineBestMove    // 引擎認為的最佳著法(一般局面)
}

/// <summary>一次提示的結果。SourceFen 是請求當下的局面快照。</summary>
public sealed class MoveHint
{
    public PieceID PieceId { get; }
    public PiecePosition From { get; }
    public PiecePosition To { get; }
    public HintReason Reason { get; }
    public string SourceFen { get; }

    public MoveHint(PieceID pieceId, PiecePosition from, PiecePosition to, HintReason reason, string sourceFen)
    {
        PieceId = pieceId;
        From = from;
        To = to;
        Reason = reason;
        SourceFen = sourceFen;
    }
}

// 提示顯示/隱藏的訊號。Presenter(箭頭 + 虛擬棋子)訂閱這兩個即可。
public struct ShowMoveHintSignal { public MoveHint Hint; }
public struct HideMoveHintSignal { }

public interface IMoveHintService
{
    /// <summary>
    /// 為玩家(白方)計算一次提示。僅在白方回合有效,否則回傳 null。
    /// 沒有可用提示、或結果回來時局面已變(過期)也回傳 null。
    /// </summary>
    Task<MoveHint> RequestHintAsync(CancellationToken ct = default);
    bool IsHintStillValid(MoveHint hint);
}

/// <summary>
/// 玩家提示。流程:
///  1. 戰術層(Tier 0 / Tier 1)優先 —— Stockfish 不知道 target piece 的存在,
///     它的「最佳解」可能叫新手放棄一步直接獲勝的吃子。
///  2. 戰術層沒有關鍵手 → 問 Stockfish,並用 IsValidMove 驗證(引擎不知道地形等
///     自訂規則,不合法的建議必須丟掉)。
///  3. 引擎不可用/建議不合法 → 退回「朝對方 target 逼近」。
///
/// 快照:FEN 字串就是請求當下的局面。搜尋回來後若 FEN 已變、或已被取消,
/// 結果作廢。IBoardStateSnapshot 本身是即時視圖,不是快照。
/// 視角:GetFEN 依 IsWhiteTurn 決定走子方,所以必須在白方回合呼叫(已檢查)。
/// </summary>
public class MoveHintService : IMoveHintService
{
    private const int HintThinkTimeMs = 500;   // 提示不需要 AI 回合那麼久的思考
    private const int HintSkillLevel = 20;     // 提示永遠用最強,與 AI 難度設定無關

    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly IBoardStateSnapshot _snapshot;
    [Inject] private readonly IMoveValidateService _validator;
    [Inject] private readonly FENAdapter _fenAdapter;
    [Inject] private readonly FairyStockfishManager _engine;
    [InjectOptional] private readonly ITacticalAdvisorService _tacticalAdvisor;

    // 引擎啟動失敗過(例如非 Windows 平台)就不再重試,避免每回合重複噴錯誤。
    private bool _engineUnavailable;

    public async Task<MoveHint> RequestHintAsync(CancellationToken ct = default)
    {
        try
        {
            if (!_snapshot.IsWhiteTurn) return null;

            string fen = _fenAdapter.GetFEN(_snapshot);

            // 1. 戰術層關鍵手
            var critical = _tacticalAdvisor?.GetAdvice(Team.White, Team.Black, includeApproach: false);
            if (critical != null) return ToHint(critical, fen);

            // 2. 引擎建議(驗證過的)
            var engineHint = await TryEngineHintAsync(fen, ct);
            if (engineHint != null) return engineHint;

            // 3. 逼近目標子
            if (IsStale(fen, ct)) return null;
            var approach = _tacticalAdvisor?.GetAdvice(Team.White, Team.Black, includeApproach: true);
            return approach != null ? ToHint(approach, fen) : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[MoveHintService] 計算提示時發生例外: {ex.Message}");
            return null;
        }
    }

    private async Task<MoveHint> TryEngineHintAsync(string fen, CancellationToken ct)
    {
        if (_engineUnavailable) return null;

        string uci = await _engine.RequestBestMoveAsync(fen, HintThinkTimeMs, HintSkillLevel, ct: ct);

        if (uci == null && !_engine.IsEngineReady)
        {
            _engineUnavailable = true;
            Debug.LogWarning("[MoveHintService] 引擎不可用,之後的提示只使用戰術層。");
            return null;
        }

        // 搜尋期間玩家可能已經動了棋、換了回合,過期就丟掉。
        if (IsStale(fen, ct)) return null;
        if (string.IsNullOrEmpty(uci) || uci.Contains("(none)")) return null;

        var parsed = UCIParser.Parse(uci);
        if (!parsed.IsSuccess) return null;

        var move = parsed.Value;
        var dims = _queryService.Dimensions;
        if (!move.IsWithinBounds(dims.BoardSizeX, dims.BoardSizeY)) return null; // 也擋掉 P@e4 這類落子記法

        var from = new PiecePosition(move.FromX, move.FromY);
        var to = new PiecePosition(move.ToX, move.ToY);

        var piece = _queryService.GetPieceAt(from);
        if (piece == null || piece.IsCaptured || piece.Team != Team.White) return null;
        if (!_validator.IsValidMove(piece.Id, to)) return null; // 引擎不知道地形等自訂規則

        return new MoveHint(piece.Id, from, to, HintReason.EngineBestMove, fen);
    }

    private bool IsStale(string requestFen, CancellationToken ct)
        => ct.IsCancellationRequested
           || !_snapshot.IsWhiteTurn
           || _fenAdapter.GetFEN(_snapshot) != requestFen;

    private static MoveHint ToHint(TacticalAdvice advice, string fen)
    {
        var m = advice.Move;
        if (m == null || !m.IsSuccess) return null;

        HintReason reason;
        switch (advice.Reason)
        {
            case AdviceReason.WinningCapture: reason = HintReason.WinningCapture; break;
            case AdviceReason.DefendTarget: reason = HintReason.DefendTarget; break;
            default: reason = HintReason.ApproachTarget; break;
        }
        return new MoveHint(m.PieceId, m.From, m.To, reason, fen);
    }

    public bool IsHintStillValid(MoveHint hint)
    {
        if (hint == null || !_snapshot.IsWhiteTurn) return false;
        return _fenAdapter.GetFEN(_snapshot) == hint.SourceFen;
    }
}