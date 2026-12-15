using System;
using System.Runtime.InteropServices;
using System.Web;
using AllaganLib.GameSheets.Caches;
using AllaganLib.GameSheets.Sheets.Rows;

namespace InventoryTools.Extensions;

public static class ItemRowExtensions
{
    /// <summary>
    /// Same answer as AllaganLib's <c>HasUsesByType(types)</c> (first use in <see cref="ItemRow.Uses"/> order whose type is
    /// listed), without the closure, delegate and params array that one allocates on every call.
    /// </summary>
    public static bool HasAnyUseOfType(this ItemRow itemRow, params ReadOnlySpan<ItemInfoType> types)
    {
        foreach (var use in CollectionsMarshal.AsSpan(itemRow.Uses))
        {
            foreach (var type in types)
            {
                if (use.Type == type)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static string ToGarlandToolsUrl(this ItemRow itemRow)
    {
        return $"https://www.garlandtools.org/db/#item/{itemRow.GarlandToolsId}";
    }

    public static string ToTeamCraftUrl(this ItemRow itemRow)
    {
        return $"https://ffxivteamcraft.com/db/en/item/{itemRow.RowId}";
    }

    public static string ToUniversalisUrl(this ItemRow itemRow)
    {
        return $"https://universalis.app/market/{itemRow.RowId}";
    }

    public static string ToGamerEscapeUrl(this ItemRow itemRow)
    {
        var name = itemRow.NameString.Replace(' ', '_');
        name = name.Replace('–', '-');

        if (name.StartsWith("_")) // "level sync" icon
            name = name.Substring(2);
        return $"https://ffxiv.gamerescape.com/wiki/{HttpUtility.UrlEncode(name)}?useskin=Vector";
    }

    public static string ToConsoleGamesWikiUrl(this ItemRow itemRow)
    {
        var name = itemRow.NameString.Replace("#"," ").Replace("  ", " ").Replace(' ', '_');
        name = name.Replace('–', '-');

        if (name.StartsWith("_")) // "level sync" icon
            name = name.Substring(2);
        return $"https://ffxiv.consolegameswiki.com/wiki/{HttpUtility.UrlEncode(name)}";
    }
}