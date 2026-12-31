using System.Collections.Generic;
using System.Linq;
using AllaganLib.GameSheets.Sheets;
using CriticalCommonLib.Enums;
using CriticalCommonLib.Services;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using InventoryTools.Logic.Settings;
using InventoryTools.Services;
using Microsoft.Extensions.Logging;

namespace InventoryTools.Tooltips;

// Completion always comes from the game's IsRecipeComplete (the TC bit order differs from the CS bit array).
// Not cached: this runs once per tooltip generation, and each check is a single bit read in the game.
public class RecipeCompletedTooltip : BaseTooltip
{
    // Recipe rows at or above this id are not in the game's completion record (IsRecipeComplete always says false).
    public const uint TrackedRecipeIdLimit = 30000;

    private readonly IQuestManagerService _questManagerService;
    private readonly TooltipRecipeCompletedColorSetting _colorSetting;
    private readonly TooltipRecipeCompletedSetting _recipeCompletedSetting;
    private readonly ShowTooltipsSetting _showTooltipsSetting;

    public RecipeCompletedTooltip(ILogger<RecipeCompletedTooltip> logger, IQuestManagerService questManagerService, TooltipRecipeCompletedColorSetting colorSetting, TooltipRecipeCompletedSetting recipeCompletedSetting, ShowTooltipsSetting showTooltipsSetting, ItemSheet itemSheet, InventoryToolsConfiguration configuration, IGameGui gameGui, IChatGui chatGui) : base(6912, logger, itemSheet, configuration, gameGui, chatGui)
    {
        _questManagerService = questManagerService;
        _colorSetting = colorSetting;
        _recipeCompletedSetting = recipeCompletedSetting;
        _showTooltipsSetting = showTooltipsSetting;
    }

    public override bool IsEnabled => _showTooltipsSetting.CurrentValue(Configuration) && _recipeCompletedSetting.CurrentValue(Configuration);

    /// <summary>
    /// Any tracked recipe crafted -> "crafted"; when only some are, the crafting classes that did are listed.
    /// Returns null (no line) when no recipe is tracked or the game function is unavailable; in that case
    /// IsRecipeComplete is never called.
    /// </summary>
    public static string? BuildText(IEnumerable<(uint RecipeId, string CraftType)> recipes, IQuestManagerService questManagerService)
    {
        var tracked = recipes.Where(c => c.RecipeId != 0 && c.RecipeId < TrackedRecipeIdLimit).ToList();
        if (tracked.Count == 0 || !questManagerService.IsRecipeCompleteAvailable)
        {
            return null;
        }

        var crafted = tracked.Where(c => questManagerService.IsRecipeComplete(c.RecipeId)).ToList();
        if (crafted.Count == 0)
        {
            return "Not crafted yet".Loc();
        }

        if (crafted.Count == tracked.Count)
        {
            return "Crafted before".Loc();
        }

        return "Crafted before: ??".Loc(string.Join(" / ", crafted.Select(c => c.CraftType).Distinct()));
    }

    public override unsafe void OnGenerateItemTooltip(NumberArrayData* numberArrayData, StringArrayData* stringArrayData)
    {
        if (!ShouldShow()) return;
        var item = HoverItem;
        if (item == null)
        {
            return;
        }

        var recipes = item.Recipes;
        if (recipes.Count == 0)
        {
            return;
        }

        var text = BuildText(recipes.Select(c => (c.RowId, c.Base.CraftType.ValueNullable?.Name.ExtractText() ?? "")), _questManagerService);
        if (text == null)
        {
            return;
        }

        TooltipService.ItemTooltipField itemTooltipField = TooltipService.ItemTooltipField.ItemDescription;
        SeString? seStr = null;
        if (GetTooltipVisibility(ItemTooltipFieldVisibility.Description))
        {
            itemTooltipField = TooltipService.ItemTooltipField.ItemDescription;
            seStr = GetTooltipString(stringArrayData, itemTooltipField);
        }

        if (seStr == null && GetTooltipVisibility(ItemTooltipFieldVisibility.Effects))
        {
            itemTooltipField = TooltipService.ItemTooltipField.Effects;
            seStr = GetTooltipString(stringArrayData, itemTooltipField);
        }

        if (seStr == null && GetTooltipVisibility(ItemTooltipFieldVisibility.Levels))
        {
            itemTooltipField = TooltipService.ItemTooltipField.Levels;
            seStr = GetTooltipString(stringArrayData, itemTooltipField);
        }

        if (seStr == null)
        {
            return;
        }

        if (seStr.Payloads.Any(payload =>
                payload is DalamudLinkPayload linkPayload && linkPayload.CommandId == TooltipIdentifier))
        {
            return;
        }
        seStr.Payloads.Add(GetLinkPayload());
        seStr.Payloads.Add(RawPayload.LinkTerminator);

        var lines = new List<Payload>()
        {
            new UIForegroundPayload((ushort)(_colorSetting.CurrentValue(Configuration) ?? Configuration.TooltipColor ?? 1)),
            new UIGlowPayload(0),
            new TextPayload("\n" + text),
            new UIGlowPayload(0),
            new UIForegroundPayload(0),
        };
        foreach (var line in lines)
        {
            seStr.Payloads.Add(line);
        }
        SetTooltipString(stringArrayData, itemTooltipField, seStr);
    }

    public override uint Order => 1;
}
