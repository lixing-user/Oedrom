using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

/// <summary>
/// MGF 專用的玩家閒置提示服務（實作 IMoveHintService）。
/// 依據 RecommendedRouteConfig.RouteNodes 推進順序，在地形合法步中挑選最快朝下一個節點前進的一步；
/// 若該場景未設定 RecommendedRouteConfig，則自動降級為朝敵方國王（或最近黑棋）逼近。
/// </summary>
public class MGFRouteHintService : IMoveHintService, IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly IMoveValidateService _validator;
    [Inject] private readonly IBoardStateSnapshot _snapshot;
    [InjectOptional] private readonly RecommendedRouteConfig _routeConfig;
    [InjectOptional] private readonly IBoardInputService _boardInputService;

    // 追蹤本回合在 Preview 模式下已經規劃移動的白棋，避免重複提示同一顆棋子
    private readonly HashSet<PieceID> _plannedPieceIds = new();


    public void Initialize()
    {
        _signalBus.Subscribe<PreviewMoveSignal>(OnPreviewMove);
        _signalBus.Subscribe<MovesConfirmedSignal>(OnClearPlanned);
        _signalBus.Subscribe<PhaseEndRequestedSignal>(OnClearPlanned);
        _signalBus.Subscribe<PhaseChangedSignal>(OnPhaseChanged);
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<PreviewMoveSignal>(OnPreviewMove);
        _signalBus?.TryUnsubscribe<MovesConfirmedSignal>(OnClearPlanned);
        _signalBus?.TryUnsubscribe<PhaseEndRequestedSignal>(OnClearPlanned);
        _signalBus?.TryUnsubscribe<PhaseChangedSignal>(OnPhaseChanged);
        _plannedPieceIds.Clear();
    }

    private void OnPreviewMove(PreviewMoveSignal signal)
    {
        if (signal.PieceId != null)
            _plannedPieceIds.Add(signal.PieceId);
    }

    private void OnClearPlanned() => _plannedPieceIds.Clear();

    private void OnPhaseChanged(PhaseChangedSignal signal)
    {
        if (signal.CurrentPhase == GamePhaseState.MainPhase2 ||
            signal.CurrentPhase == GamePhaseState.ResolutionPhase ||
            signal.CurrentPhase == GamePhaseState.EndPhase)
        {
            _plannedPieceIds.Clear();
        }
    }

    public Task<MoveHint> RequestHintAsync(CancellationToken ct = default)
    {
        try
        {
            if (ct.IsCancellationRequested || !_snapshot.IsWhiteTurn)
                return Task.FromResult<MoveHint>(null);

            var allWhitePieces = GetAlivePieces(Team.White);
            if (allWhitePieces.Count == 0)
                return Task.FromResult<MoveHint>(null);

            // 篩選出本回合尚未規劃移動、且可被選取的白棋
            var movableWhites = allWhitePieces
                .Where(p => !_plannedPieceIds.Contains(p.Id) &&
                            (_boardInputService == null || _boardInputService.CanSelectPiece(p.Id)))
                .ToList();

            if (movableWhites.Count == 0)
                return Task.FromResult<MoveHint>(null);

            var targetPos = ResolveNextTargetPosition(allWhitePieces);
            if (targetPos == null)
                return Task.FromResult<MoveHint>(null);

            var bestMove = FindBestMoveToward(movableWhites, targetPos);
            if (bestMove == null)
                return Task.FromResult<MoveHint>(null);

            string fingerprint = BuildStateFingerprint();
            return Task.FromResult(new MoveHint(
                bestMove.Value.pieceId,
                bestMove.Value.from,
                bestMove.Value.to,
                bestMove.Value.reason,
                fingerprint));
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[MGFRouteHintService] 計算推薦路徑提示時發生例外: {ex.Message}");
            return Task.FromResult<MoveHint>(null);
        }
    }

    public bool IsHintStillValid(MoveHint hint)
    {
        if (hint == null || !_snapshot.IsWhiteTurn) return false;
        return BuildStateFingerprint() == hint.SourceFen;
    }

    /// <summary>
    /// 根據全體白棋目前位置推算「下一個推薦目標點」。
    /// </summary>
    private PiecePosition ResolveNextTargetPosition(List<ChessPiece> whitePieces)
    {
        if (_routeConfig != null && _routeConfig.RouteNodes != null && _routeConfig.RouteNodes.Count > 0)
        {
            var nodes = _routeConfig.RouteNodes;

            // 1. 從終點往回找：若有白棋已抵達（或緊鄰）某節點，就以它的下一個節點為目標
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                var nodePos = new PiecePosition(nodes[i].x, nodes[i].y);
                bool reached = whitePieces.Any(w => ManhattanDistance(w.CurrentPosition, nodePos) <= 1);
                if (reached)
                {
                    int nextIdx = Math.Min(i + 1, nodes.Count - 1);
                    return new PiecePosition(nodes[nextIdx].x, nodes[nextIdx].y);
                }
            }

            // 2. 尚未靠近任何節點：挑選離我方最近的節點（若已在它往下一節點的路途中則直接指往下一個）
            int closestIdx = 0;
            int minDist = int.MaxValue;
            ChessPiece closestWhite = null;

            for (int i = 0; i < nodes.Count; i++)
            {
                var nodePos = new PiecePosition(nodes[i].x, nodes[i].y);
                foreach (var w in whitePieces)
                {
                    int d = ManhattanDistance(w.CurrentPosition, nodePos);
                    if (d < minDist)
                    {
                        minDist = d;
                        closestIdx = i;
                        closestWhite = w;
                    }
                }
            }

            if (closestIdx < nodes.Count - 1 && closestWhite != null)
            {
                var curNode = new PiecePosition(nodes[closestIdx].x, nodes[closestIdx].y);
                var nextNode = new PiecePosition(nodes[closestIdx + 1].x, nodes[closestIdx + 1].y);
                if (ManhattanDistance(closestWhite.CurrentPosition, nextNode) < ManhattanDistance(curNode, nextNode))
                {
                    return nextNode;
                }
            }

            return new PiecePosition(nodes[closestIdx].x, nodes[closestIdx].y);
        }

        // 降級：無路線設定檔時，優先瞄準黑方國王，其次瞄準最近黑棋
        var blackPieces = GetAlivePieces(Team.Black);
        var blackKing = blackPieces.FirstOrDefault(p => p.Type == ChessPieceType.King);
        if (blackKing != null) return blackKing.CurrentPosition;

        if (blackPieces.Count == 0) return null;
        return blackPieces
            .OrderBy(b => whitePieces.Min(w => ManhattanDistance(w.CurrentPosition, b.CurrentPosition)))
            .First()
            .CurrentPosition;
    }

    private (PieceID pieceId, PiecePosition from, PiecePosition to, HintReason reason)? FindBestMoveToward(
        List<ChessPiece> movableWhites,
        PiecePosition targetPos)
    {
        var dims = _queryService.Dimensions;
        bool hasBest = false;
        int bestScore = int.MinValue;
        PieceID bestPieceId = null;
        PiecePosition bestFrom = null;
        PiecePosition bestTo = null;
        HintReason bestReason = HintReason.ApproachTarget;

        foreach (var piece in movableWhites)
        {
            var fromPos = piece.CurrentPosition;
            int currentDist = ManhattanDistance(fromPos, targetPos);

            for (int x = 0; x < dims.BoardSizeX; x++)
            {
                for (int y = 0; y < dims.BoardSizeY; y++)
                {
                    if (x == fromPos.X && y == fromPos.Y) continue;

                    var candidatePos = new PiecePosition(x, y);
                    if (!_validator.IsValidMove(piece.Id, candidatePos)) continue;

                    int nextDist = ManhattanDistance(candidatePos, targetPos);
                    int progress = currentDist - nextDist;

                    var occupant = _queryService.GetPieceAt(candidatePos);
                    bool isCapture = occupant != null && !occupant.IsCaptured && occupant.Team == Team.Black;
                    bool hitsTarget = candidatePos.X == targetPos.X && candidatePos.Y == targetPos.Y;

                    int score;
                    HintReason reason = HintReason.ApproachTarget;

                    if (hitsTarget)
                    {
                        score = isCapture ? 3000 : 2500;
                        if (isCapture && occupant.Type == ChessPieceType.King)
                            reason = HintReason.WinningCapture;
                    }
                    else
                    {
                        // 優先縮短與目標節點的距離；若步數能拉近距離給予明顯加分，防止繞路退縮
                        score = 1000 - nextDist * 20 + progress * 15;
                        if (isCapture && progress >= 0)
                            score += 120;
                    }

                    if (!hasBest || score > bestScore)
                    {
                        hasBest = true;
                        bestScore = score;
                        bestPieceId = piece.Id;
                        bestFrom = fromPos;
                        bestTo = candidatePos;
                        bestReason = reason;
                    }
                }
            }
        }

        if (!hasBest) return null;
        return (bestPieceId, bestFrom, bestTo, bestReason);
    }

    /// <summary>
    /// 產生當前盤面＋已規劃棋子的指紋字串，供 IsHintStillValid 偵測同回合變化。
    /// </summary>
    private string BuildStateFingerprint()
    {
        var sb = new StringBuilder(128);
        sb.Append(_snapshot.IsWhiteTurn ? 'W' : 'B')
          .Append('|')
          .Append(_snapshot.FullMoveNumber)
          .Append('|');

        foreach (var p in _queryService.GetAllPieces()
            .Where(p => p != null && !p.IsCaptured && p.CurrentPosition != null)
            .OrderBy(p => p.Id.Value, StringComparer.Ordinal))
        {
            sb.Append(p.Id.Value)
              .Append(':')
              .Append(p.CurrentPosition.X)
              .Append(',')
              .Append(p.CurrentPosition.Y)
              .Append(';');
        }

        sb.Append('|');
        foreach (var id in _plannedPieceIds.OrderBy(id => id.Value, StringComparer.Ordinal))
        {
            sb.Append(id.Value).Append(',');
        }

        return sb.ToString();
    }

    private List<ChessPiece> GetAlivePieces(Team team)
        => _queryService.GetPiecesForTeam(team)
            .Where(p => p != null && !p.IsCaptured && p.CurrentPosition != null)
            .ToList();

    private static int ManhattanDistance(PiecePosition a, PiecePosition b)
        => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
}