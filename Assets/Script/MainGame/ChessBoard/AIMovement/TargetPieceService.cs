using UnityEngine;
using Zenject;

/// <summary>
/// 追蹤「決定勝負的目標子」(target piece)。
///
/// 這個棋盤變體的勝負條件不一定綁在 King 上,可能是任何一顆被指定的棋子。
/// Fairy-Stockfish 的 variants.ini 只能在「棋子類型」層級設定特殊勝負規則,
/// 且引擎假設每方剛好一個 king 角色,無法表達「同類型棋子中,只有這一顆
/// 特定實例是致命弱點」。這一層網域知識必須由我們自己維護,Stockfish
/// 完全看不到。
///
/// 唯一權威來源:BattleContextHolder.CurrentBattle
/// (AttackerId/AttackerTeam/DefenderId/DefenderTeam)。
/// 由 BatchConfirmMovesHandler.HandleBattlePreview 在切場景前寫入,
/// BoardInitializeServiceN 用同一組 Id 把兩顆子生到棋盤上。
/// 已確認(ResolutionFlowStateS):attacker 或 defender 任一死亡都對稱地
/// 立即結束戰鬥,不需要分主/次要目標。
///
/// 這個服務只在 ChessboardNInstaller 的容器裡被綁定/使用,ChessboardT
/// (MainGameField)完全沒有用到 PriorityTacticalAI 這套邏輯,還是原本的
/// AIService + MGFFallbackAI。
///
/// 刻意不接 ITargetPieceTracker(TargetFlagTrackService):那個 tracker
/// 只由 MarkPieceAtPositionAction 寫入,而那個 action 只在 ChessboardT
/// (MainGameField)教學步驟裡執行,寫進去的是 ChessboardT 那個
/// GameBoard&lt;TerrainTile&gt; 上的 PieceID。這個服務活在 ChessboardN
/// (GameBoard&lt;Tile&gt;)的容器裡,拿那些 ID 去查 ChessboardN 自己的
/// IBoardQueryService.GetPieceById 只會查到 null——兩個是完全不同的
/// GameBoard 實例。之前接上 tracker 是誤判,tracker 目前看起來是給玩家
/// 看的視覺教學提示(唯一消費者是 TargetIndicatorPresenter),沒有證據
/// 顯示它原本設計成要影響 AI 判斷,所以拿掉,避免留一段永遠查不到東西、
/// 混淆維護者的死碼。
///
/// 如果未來教學想在 ChessboardN 的實際戰鬥裡標記目標子並讓 AI 據此行動,
/// 那是一個需要另外設計的新功能(讓 ChessboardTInstaller 或教學流程,在
/// 進入 ChessboardN 後,把資訊寫進這個服務或 BattleContextHolder,而不是
/// 寫進一個跨棋盤語意不通的 tracker),不是這次的範圍。
///
/// GetTargetPiece 排除 IsCaptured == true 的棋子——ResolutionFlowStateS
/// 拿到 GetPieceById 的結果後仍需要另外檢查 IsCaptured,證明這個查詢不會
/// 自動排除已死但物件仍殘留的棋子。
/// </summary>
public interface ITargetPieceService
{
    /// <summary>取得某一方目前的目標子;推導不出來,或該子已死亡時回傳 null。</summary>
    ChessPiece GetTargetPiece(Team team);

    /// <summary>判斷某顆棋子是否是任何一方目前的目標子(不論生死,純看 Id)。</summary>
    bool IsTargetPiece(PieceID pieceId);
}

public class TargetPieceService : ITargetPieceService
{
    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly BattleContextHolder _battleContext;

    public ChessPiece GetTargetPiece(Team team)
    {
        var targetId = ResolveBattleTargetId(team);
        if (targetId == null) return null;

        var piece = _queryService.GetPieceById(targetId);
        return (piece != null && !piece.IsCaptured) ? piece : null;
    }

    public bool IsTargetPiece(PieceID pieceId)
    {
        if (pieceId == null) return false;
        var battle = _battleContext?.CurrentBattle;
        return battle != null && (object.Equals(battle.AttackerId, pieceId) || object.Equals(battle.DefenderId, pieceId));
    }

    private PieceID ResolveBattleTargetId(Team team)
    {
        var battle = _battleContext?.CurrentBattle;
        if (battle == null) return null;

        if (battle.AttackerTeam == team) return battle.AttackerId;
        if (battle.DefenderTeam == team) return battle.DefenderId;

        return null;
    }
}