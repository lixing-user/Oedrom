using ChessPieceCardProduction;
using System.Collections.Generic;

public class NormalBattleTurnSnapshot
{
    public List<PieceDTO> BoardPieces { get; }
    public List<CardDTO> HandCards { get; } // 對應 _handService.CreateHandSnapshot() 的回傳型別

    public bool HasBoardSnapshot => BoardPieces != null && BoardPieces.Count > 0;
    public bool HasHandSnapshot => HandCards != null && HandCards.Count > 0;

    public NormalBattleTurnSnapshot(List<PieceDTO> boardPieces, List<CardDTO> handCards)
    {
        BoardPieces = boardPieces;
        HandCards = (handCards != null && handCards.Count > 0) ? handCards : null;
    }
}

public struct RequestTurnUndoSignal { }

public struct UndoAvailabilityChangedSignal
{
    public bool CanUndo { get; }
    public UndoAvailabilityChangedSignal(bool canUndo) => CanUndo = canUndo;
}