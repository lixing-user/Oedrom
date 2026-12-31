using System;
using System.Collections.Generic;

public class KingStrategy : IMovementStrategy
{
    private readonly BoardDimensions _board;

    public KingStrategy(BoardDimensions board)
    {
        _board = board;
    }

    private static readonly (int dx, int dy)[] KingOffsets =
    {
        ( 1,  0), ( 1,  1), ( 1, -1), ( 0,  1),
        ( 0, -1), (-1,  1), (-1,  0), (-1, -1)
    };

    public List<PiecePosition> GetAvailableMove<TTile>(
        ChessPiece piece,
        GameBoard<TTile> board,
        Func<PiecePosition, bool> isBlocked) where TTile : Tile
    {
        var moves = new List<PiecePosition>();
        PiecePosition currentPos = piece.CurrentPosition;

        foreach (var (dx, dy) in KingOffsets)
        {
            int targetX = currentPos.X + dx;
            int targetY = currentPos.Y + dy;

            if (!PiecePosition.TryCreate(targetX, targetY, _board, out PiecePosition targetPos))
                continue;

            var targetPiece = board.GetPieceAt(targetPos);
            if (targetPiece == null || piece.IsEnemyOf(targetPiece))
            {
                moves.Add(targetPos);
            }
        }

        return moves;
    }
}