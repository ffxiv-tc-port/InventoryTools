using FFXIVClientStructs.FFXIV.Client.Game;

namespace InventoryTools.Services;

public class QuestManagerService : IQuestManagerService
{
    public unsafe bool IsRecipeComplete(uint recipeId)
    {
        return QuestManager.IsRecipeComplete(recipeId);
    }

    public unsafe bool IsRecipeCompleteAvailable => QuestManager.MemberFunctionPointers.IsRecipeComplete != null;
}

public interface IQuestManagerService
{
    public bool IsRecipeComplete(uint recipeId);

    /// <summary>
    /// False when the game function did not resolve; IsRecipeComplete would then throw, so callers that
    /// must not fail (tooltips) check this first and show nothing instead.
    /// </summary>
    public bool IsRecipeCompleteAvailable { get; }
}