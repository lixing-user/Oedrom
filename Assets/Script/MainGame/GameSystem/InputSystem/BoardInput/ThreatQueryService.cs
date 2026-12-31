using System.Collections.Generic;
using Zenject;

public interface IThreatQueryService
{
    /// <summary>
    /// 查詢棋子移動（或從待命區放置）到目標格後，該格是否處於任何敵方棋子的攻擊範圍內。
    /// </summary>
    bool IsPositionThreatenedAfterMove(PieceID movingPieceId, PiecePosition targetPos);

    /// <summary>
    /// 查詢指定陣營若在目標格落子（例如手牌召喚，無原本站位），該格是否處於敵方攻擊範圍內。
    /// </summary>
    bool IsPositionThreatenedForPlacement(PiecePosition targetPos, Team defenderTeam);

    /// <summary>
    /// 取得移動到目標格後，所有能吃到該格的敵方棋子 ID（預留給未來畫威脅連線或高亮敵棋用）。
    /// </summary>
    List<PieceID> GetThreateningEnemiesAfterMove(PieceID movingPieceId, PiecePosition targetPos);
}

public class ThreatQueryService : IThreatQueryService
{
    [Inject] private readonly IGameBoard _board;
    [Inject] private readonly BoardDimensions _dimensions;
    [InjectOptional] private readonly IStandbyZone _standbyZone;

    private static readonly (int dx, int dy)[] OrthogonalDirs =
    {
        (0, 1), (0, -1), (-1, 0), (1, 0)
    };

    private static readonly (int dx, int dy)[] DiagonalDirs =
    {
        (-1, 1), (1, 1), (-1, -1), (1, -1)
    };

    private static readonly (int dx, int dy)[] KnightOffsets =
    {
        (-2, -1), (-2, 1), (-1, -2), (-1, 2),
        (1, -2),  (1, 2),  (2, -1),  (2, 1)
    };


    public bool IsPositionThreatenedAfterMove(PieceID movingPieceId, PiecePosition targetPos)
    {
        if (!TryResolveMovingPiece(movingPieceId, targetPos, out var movingPiece, out var vacatedPos))
            return false;

        return ScanThreats(targetPos, movingPiece.Team, vacatedPos, resultList: null);
    }

    public bool IsPositionThreatenedForPlacement(PiecePosition targetPos, Team defenderTeam)
    {
        if (targetPos == null || !IsInBounds(targetPos.X, targetPos.Y))
            return false;

        return ScanThreats(targetPos, defenderTeam, vacatedPos: null, resultList: null);
    }

    public List<PieceID> GetThreateningEnemiesAfterMove(PieceID movingPieceId, PiecePosition targetPos)
    {
        var threats = new List<PieceID>();

        if (!TryResolveMovingPiece(movingPieceId, targetPos, out var movingPiece, out var vacatedPos))
            return threats;

        ScanThreats(targetPos, movingPiece.Team, vacatedPos, resultList: threats);
        return threats;
    }

    #region 核心反向掃描

    /// <summary>
    /// 從 targetPos 向外掃描所有可能攻擊到此格的敵方棋子。
    /// 若 resultList 為 null，找到第一個威脅即提前回傳 true；否則收集所有威脅來源。
    /// </summary>
    private bool ScanThreats(
        PiecePosition targetPos,
        Team defenderTeam,
        PiecePosition vacatedPos,
        List<PieceID> resultList)
    {
        bool collectAll = resultList != null;
        bool foundAny = false;

        // 1. 正交射線：Rook / Queen / 距離 1 的 King
        foreach (var (dx, dy) in OrthogonalDirs)
        {
            var attacker = TraceRay(targetPos, dx, dy, defenderTeam, vacatedPos, isDiagonal: false);
            if (attacker != null)
            {
                if (!collectAll) return true;
                resultList.Add(attacker.Id);
                foundAny = true;
            }
        }

        // 2. 對角射線：Bishop / Queen / 距離 1 的 King / 距離 1 且方向正確的 Pawn
        foreach (var (dx, dy) in DiagonalDirs)
        {
            var attacker = TraceRay(targetPos, dx, dy, defenderTeam, vacatedPos, isDiagonal: true);
            if (attacker != null)
            {
                if (!collectAll) return true;
                resultList.Add(attacker.Id);
                foundAny = true;
            }
        }

        // 3. 騎士 L 型跳躍：不受路徑阻擋
        foreach (var (dx, dy) in KnightOffsets)
        {
            int x = targetPos.X + dx;
            int y = targetPos.Y + dy;
            if (!IsInBounds(x, y)) continue;

            var piece = GetVirtualPieceAt(x, y, vacatedPos);
            if (IsEnemy(piece, defenderTeam) && piece.Type == ChessPieceType.Knight)
            {
                if (!collectAll) return true;
                resultList.Add(piece.Id);
                foundAny = true;
            }
        }

        return foundAny;
    }

    private ChessPiece TraceRay(
        PiecePosition origin,
        int dx,
        int dy,
        Team defenderTeam,
        PiecePosition vacatedPos,
        bool isDiagonal)
    {
        int x = origin.X + dx;
        int y = origin.Y + dy;
        int step = 1;

        while (IsInBounds(x, y))
        {
            var piece = GetVirtualPieceAt(x, y, vacatedPos);

            if (piece != null)
            {
                // 射線被第一顆棋子擋住；若為己方則安全，若為敵方則檢查棋種是否能沿此方向攻擊
                if (!IsEnemy(piece, defenderTeam))
                    return null;

                return CanThreatenAlongRay(piece, origin, step, isDiagonal) ? piece : null;
            }

            x += dx;
            y += dy;
            step++;
        }

        return null;
    }

    private bool CanThreatenAlongRay(ChessPiece enemy, PiecePosition targetPos, int distance, bool isDiagonal)
    {
        switch (enemy.Type)
        {
            case ChessPieceType.Queen:
                return true;

            case ChessPieceType.Rook:
                return !isDiagonal;

            case ChessPieceType.Bishop:
                return isDiagonal;

            case ChessPieceType.King:
                return distance == 1;

            case ChessPieceType.Pawn:
                if (!isDiagonal || distance != 1)
                    return false;

                // 與 PawnStrategy 保持一致：White 預設 +1、Black 預設 -1，IsReversed 時反轉
                int pawnForwardY = (enemy.Team == Team.White) ? 1 : -1;
                if (enemy.IsReversed)
                    pawnForwardY *= -1;

                // 檢查敵方兵往前一格是否剛好對準 targetPos.Y
                return enemy.CurrentPosition != null &&
                       enemy.CurrentPosition.Y + pawnForwardY == targetPos.Y;

            default:
                return false;
        }
    }

    #endregion

    #region 虛擬盤面與輔助方法

    private bool TryResolveMovingPiece(
        PieceID movingPieceId,
        PiecePosition targetPos,
        out ChessPiece movingPiece,
        out PiecePosition vacatedPos)
    {
        movingPiece = null;
        vacatedPos = null;

        if (movingPieceId == null || targetPos == null || !IsInBounds(targetPos.X, targetPos.Y))
            return false;

        movingPiece = FindPiece(movingPieceId);
        if (movingPiece == null)
            return false;

        // 來自棋盤的移動：原格將被騰空（射線貫通判定）；來自待命區：無原格
        if (movingPiece.State != PieceState.InStandby && movingPiece.CurrentPosition != null)
        {
            vacatedPos = movingPiece.CurrentPosition;
        }

        return true;
    }

    private ChessPiece GetVirtualPieceAt(int x, int y, PiecePosition vacatedPos)
    {
        // 原格已騰空，視為空格（讓原本被我方棋子擋住的敵方車/象/后射線貫通）
        if (vacatedPos != null && vacatedPos.X == x && vacatedPos.Y == y)
            return null;

        var piece = _board.GetPieceAt(new PiecePosition(x, y));
        if (piece == null || piece.IsCaptured)
            return null;

        return piece;
    }

    private ChessPiece FindPiece(PieceID pieceId)
    {
        var piece = _board.GetPieceById(pieceId);
        if (piece != null) return piece;

        return _standbyZone?.GetPieceById(pieceId);
    }

    private bool IsEnemy(ChessPiece piece, Team defenderTeam)
    {
        return piece != null && piece.Team != defenderTeam;
    }

    private bool IsInBounds(int x, int y)
    {
        return x >= 0 && x < _dimensions.BoardSizeX &&
               y >= 0 && y < _dimensions.BoardSizeY;
    }

    #endregion
}