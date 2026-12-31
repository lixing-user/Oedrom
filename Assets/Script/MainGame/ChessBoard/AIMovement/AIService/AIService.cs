using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

public class AIService : IAIService
{
    [InjectOptional] private readonly ITutorialOverrideService _overrideService;
    [InjectOptional] private readonly IFallbackAIService _fallbackAI;
    [InjectOptional] private readonly ITacticalAdvisorService _tacticalAdvisor;
    [InjectOptional] private readonly IMoveValidateService _validator;
    [InjectOptional] private readonly AIServiceConfig _config;

    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly IBoardStateSnapshot _snapshot;
    [Inject] private readonly FENAdapter _fenAdapter;
    [Inject] private readonly FairyStockfishManager _engine;

    private AIServiceConfig Config => _config ?? AIServiceConfig.Default;

    public async Task<AIMovement> ExecuteMoveAsync()
    {
        try
        {
            // 1. 【最高優先】教學強制指令攔截
            if (_overrideService != null && _overrideService.TryGetForcedAIMove(out string forcedMove))
            {
                if (forcedMove == "skip_turn")
                {
                    Debug.Log("[AIService] 教學指定跳過回合");
                    return AIMovement.NoLegalMoves();
                }

                Debug.Log($"[AIService] 執行教學強制腳本步: {forcedMove}");
                return await SubmitMoveToGameLoop(forcedMove, isForced: true);
            }

            var cfg = Config;

            // 2. 【戰術哨兵】若啟用且有綁定，優先攔截 Tier 0 (斬殺 Target) / Tier 1 (防衛 Target)
            if (cfg.UseTacticalSentinel && _tacticalAdvisor != null)
            {
                var criticalMove = _tacticalAdvisor.TryGetCriticalMove(Team.Black, Team.White);
                if (criticalMove != null)
                {
                    Debug.Log("[AIService] 戰術哨兵攔截關鍵步，直接採用戰術建議。");
                    return criticalMove;
                }
            }

            // 3. 產生 FEN 並透過序列化閘門請求引擎搜尋（內含自動初始化、清空殘留輸出與逾時 stop）
            string fen = _fenAdapter.GetFEN(_snapshot);
            Debug.Log($"[AIService] 傳送給引擎的 FEN: {fen}");

            string bestMove = await _engine.RequestBestMoveAsync(
                fen,
                cfg.ThinkTimeMs,
                cfg.SkillLevel,
                cfg.Aggressiveness);

            // 4. 處理引擎無回應／逾時
            if (string.IsNullOrEmpty(bestMove))
            {
                Debug.LogWarning("[AIService] AI 引擎無回應或逾時，嘗試使用後備 AI...");
                return await ExecuteFallbackOrError("AI 返回空指令，且無後備 AI 可用");
            }

            // 5. 處理終局狀態 (none)
            if (bestMove.Contains("(none)"))
            {
                if (cfg.FallbackOnNone && _fallbackAI != null)
                {
                    Debug.Log("[AIService] 引擎回傳 (none)，依設定改用後備 AI。");
                    return await _fallbackAI.CalculateFallbackMoveAsync();
                }

                Debug.Log("[AIService] 引擎回傳 (none)，判定為無合法步（Checkmate 或 Stalemate）。");
                return AIMovement.NoLegalMoves();
            }

            Debug.Log($"[AIService] AI 決定走法: {bestMove}");

            // 6. 解析 UCI、驗證領域規則並轉換為 AIMovement
            return await SubmitMoveToGameLoop(bestMove, isForced: false);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AIService] AI 執行異常: {ex.Message}");
            return AIMovement.EngineError(ex);
        }
    }

    private async Task<AIMovement> SubmitMoveToGameLoop(string uciMove, bool isForced)
    {
        var parseResult = UCIParser.Parse(uciMove);
        if (!parseResult.IsSuccess)
        {
            Debug.LogWarning($"[AIService] UCI 解析失敗: {parseResult.Error}");
            return isForced
                ? AIMovement.ParseError(uciMove, parseResult.Error)
                : await ExecuteFallbackOrError($"UCI 解析失敗: {uciMove} - {parseResult.Error}");
        }

        var uciMoveData = parseResult.Value;
        var from = new PiecePosition(uciMoveData.FromX, uciMoveData.FromY);
        var to = new PiecePosition(uciMoveData.ToX, uciMoveData.ToY);

        var piece = _queryService.GetPieceAt(from);
        if (piece == null || piece.IsCaptured)
        {
            return isForced
                ? AIMovement.DomainValidationFailed("起始位置找不到有效棋子")
                : await ExecuteFallbackOrError($"起始位置 ({from.X},{from.Y}) 找不到有效棋子");
        }

        // 教學強制步直接放行，不套用引擎專用的防呆與回滾規則
        if (!isForced)
        {
            var cfg = Config;

            if (cfg.ExcludeKingMove && piece.Type == ChessPieceType.King)
            {
                Debug.Log("[AIService] 引擎最佳移動為 King 且設定禁止移動國王，觸發後備 AI。");
                return await ExecuteFallbackOrError("引擎選擇移動國王，且無後備 AI 可用");
            }

            if (cfg.ValidateEngineMove && _validator != null && !_validator.IsValidMove(piece.Id, to))
            {
                Debug.LogWarning($"[AIService] 引擎著法 {uciMove} 未通過領域規則驗證，觸發後備 AI。");
                return await ExecuteFallbackOrError($"引擎著法 {uciMove} 違反領域規則，且無後備 AI 可用");
            }
        }

        return AIMovement.Success(piece.Id, from, to);
    }

    private async Task<AIMovement> ExecuteFallbackOrError(string errorReason)
    {
        if (_fallbackAI != null)
        {
            return await _fallbackAI.CalculateFallbackMoveAsync();
        }

        return AIMovement.EngineError(new Exception(errorReason));
    }
}

public interface IAIService
{
    Task<AIMovement> ExecuteMoveAsync();
}