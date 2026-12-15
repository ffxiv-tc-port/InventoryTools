using System.Collections.Generic;
using CriticalCommonLib.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace InventoryTools.Extensions
{
    /// <summary>
    /// 跨角色與雇員的物品總數（64 位元）。IInventoryMonitor.ItemCounts 是 int，總數過 2,147,483,647 就溢位（例：Gil）。
    /// 這裡改由逐角色／雇員的 CharacterItemCounts（單筆不會溢位）以 long 重新加總；
    /// 監視器重算時一律換新字典實例，所以用參考相等判斷快取是否過期。
    /// </summary>
    public static class ItemCountExtensions
    {
        private static readonly object Lock = new();
        private static object? _source;
        private static Dictionary<(uint, InventoryItem.ItemFlags), long> _totals = new();

        public static long GetTotalItemCount(this IInventoryMonitor inventoryMonitor, uint itemId, InventoryItem.ItemFlags flags)
        {
            var source = inventoryMonitor.CharacterItemCounts;
            lock (Lock)
            {
                if (!ReferenceEquals(source, _source))
                {
                    var totals = new Dictionary<(uint, InventoryItem.ItemFlags), long>();
                    foreach (var entry in source)
                    {
                        var key = (entry.Key.Item1, entry.Key.Item2);
                        totals.TryGetValue(key, out var current);
                        totals[key] = current + entry.Value;
                    }

                    _totals = totals;
                    _source = source;
                }

                return _totals.GetValueOrDefault((itemId, flags), 0);
            }
        }
    }
}
