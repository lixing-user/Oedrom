using System.Threading.Tasks;

public interface IFallbackAIService
{
    Task<AIMovement> CalculateFallbackMoveAsync();
}


