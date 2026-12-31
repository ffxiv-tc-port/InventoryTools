using InventoryTools.Logic.Settings.Abstract;
using InventoryTools.Logic.Settings.Abstract.Generic;
using InventoryTools.Services;
using Microsoft.Extensions.Logging;

namespace InventoryTools.Logic.Settings;

public class TooltipRecipeCompletedSetting : GenericBooleanSetting
{
    public TooltipRecipeCompletedSetting(ILogger<TooltipRecipeCompletedSetting> logger, ImGuiService imGuiService) : base("TooltipRecipeCompleted", "Add Crafted Before".Loc(), "Adds a line saying whether you have crafted this item before, as recorded by the game for the crafting log. If several classes can craft it and only some have, those classes are listed. Recipes the game does not record are skipped; if none are recorded, no line is shown.".Loc(), false, SettingCategory.ToolTips, SettingSubCategory.RecipeCompleted, "7.30.0.43", logger, imGuiService)
    {
    }
}
