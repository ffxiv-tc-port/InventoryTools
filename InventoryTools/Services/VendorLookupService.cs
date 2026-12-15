using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dalamud.Plugin.Services;
using InventoryTools.IPC;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.Logging;

namespace InventoryTools.Services;

/// <summary>
/// 「這個道具哪個 NPC 有賣、在哪裡」的一筆答案。
/// </summary>
public class VendorHint
{
    /// <summary>ENpcResident 的列號。</summary>
    public uint NpcId;

    /// <summary>商人名字。查不到名字時是空字串——呼叫端要顯示成「?」，不要顯示成空白。</summary>
    public string NpcName = string.Empty;

    /// <summary>商店名字；沒有就是空字串。只放進 tooltip。</summary>
    public string ShopName = string.Empty;

    /// <summary>TerritoryType 列號，直接餵給 Lifestream。</summary>
    public uint TerritoryTypeId;

    /// <summary>地名（區域的 PlaceName）。查不到時是空字串。</summary>
    public string PlaceName = string.Empty;

    /// <summary>地圖座標（玩家在地圖上看到的那個 X/Y），只拿來顯示。</summary>
    public float MapX;

    /// <summary>地圖座標，只拿來顯示。</summary>
    public float MapY;

    /// <summary>
    /// <see cref="MapX"/>／<see cref="MapY"/> 是不是真的算得出來。
    /// </summary>
    /// <remarks>🔴 <see langword="false"/> 時那兩個欄位是 0，<b>不要當座標印出來</b>。</remarks>
    public bool MapCoordinatesKnown;

    /// <summary>世界座標 X，餵給 Lifestream 用。</summary>
    public float WorldX;

    /// <summary>世界座標 Z，餵給 Lifestream 用。</summary>
    public float WorldZ;

    /// <summary>代價的摘要字串（例如「3 個 亞拉戈詩學神典石」）。沒有就是空字串。</summary>
    public string CostSummary = string.Empty;
}

/// <summary>
/// 「哪裡買」這一格現在是什麼狀態。
/// </summary>
/// <remarks>
/// 🔴 <b><see cref="Unknown"/> 與 <see cref="NoVendor"/> 一定要在畫面上分得出來。</b>
/// 前者是「我們問不到」（IVL 沒裝），後者是「問到了，沒有 NPC 賣」。
/// 把前者畫成後者等於騙使用者說這東西買不到。
/// ⚠️ 這個列舉刻意讓 <see cref="Unknown"/> ＝ 0，所以 <c>default</c> 落在「不知道」這個安全值上。
/// </remarks>
public enum VendorLookupState
{
    /// <summary>問不到（ItemVendorLocation 沒安裝／沒載入／回答失敗）。</summary>
    Unknown = 0,

    /// <summary>問到了：沒有帶位置的 NPC 商人。</summary>
    NoVendor = 1,

    /// <summary>問到了：有 NPC 可以買。</summary>
    Found = 2,
}

/// <summary>
/// 製作清單「缺料」列的「哪裡買」：向 ItemVendorLocation 問商人，向 Lifestream 要「前往」。
/// </summary>
/// <remarks>
/// <para>
/// 🔴 <b>執行緒：只從主執行緒（framework／ImGui 繪製）呼叫。</b>底下的
/// <see cref="_cache"/> 是<b>裸 Dictionary</b>，這是刻意的——本服務沒有對外的 IPC 端點，
/// 唯一的呼叫路徑是製作清單的繪製，那條路徑整條都在同一個執行緒上。
/// ⚠️ <b>將來若要把這裡開成 IPC 端點或從背景 Task 呼叫，必須先換成有鎖的容器</b>，
/// 否則失敗形式不是「拿到舊值」而是字典本身壞掉。
/// </para>
/// <para>
/// 📌 <b>只在視窗開著的時候查。</b>本服務不註冊任何 tick／事件，
/// <see cref="Lookup"/> 只被繪製路徑呼叫，而繪製只在視窗開著時發生。
/// </para>
/// <para>
/// 📌 <b>快取。</b>查得到就永久留著：IVL 的資料表是它建構子裡一次建完的靜態表
/// （見 <see cref="ItemVendorLocationIpc"/> 的註解），不會隨遊戲狀態變。
/// 查不到（對方沒裝）則<b>不寫進快取</b>，只把重試時間往後推
/// <see cref="UnknownRetryInterval"/>，這樣使用者中途才裝上 IVL 也能自己恢復。
/// </para>
/// </remarks>
public class VendorLookupService
{
    /// <summary>對方不在時，隔多久再試一次（每次重試在對方沒裝時是一個例外，不能每幀來）。</summary>
    private static readonly TimeSpan UnknownRetryInterval = TimeSpan.FromSeconds(5);

    /// <summary>每個道具最多記幾個商人。挑選只看這幾個，留太多沒有意義。</summary>
    private const int MaxHintsPerItem = 8;

    private readonly ItemVendorLocationIpc _itemVendorLocationIpc;
    private readonly LifestreamIpc _lifestreamIpc;
    private readonly ExcelSheet<TerritoryType> _territoryTypes;
    private readonly IClientState _clientState;
    private readonly ILogger<VendorLookupService> _logger;

    /// <summary>道具 id → 商人清單（可能是空的＝問到了但沒有）。🔴 只在主執行緒上碰，見類別註解。</summary>
    private readonly Dictionary<uint, List<VendorHint>> _cache = new();

    /// <summary>每個道具上次挑出的那筆與當時所在區域；製作視窗每幀都查，同區域直接回這筆，換區域才重挑。</summary>
    private readonly Dictionary<uint, (uint Territory, VendorHint Best)> _bestByItem = new();

    private DateTime _retryUnknownAfter = DateTime.MinValue;

    public VendorLookupService(
        ILogger<VendorLookupService> logger,
        ItemVendorLocationIpc itemVendorLocationIpc,
        LifestreamIpc lifestreamIpc,
        ExcelSheet<TerritoryType> territoryTypes,
        IClientState clientState)
    {
        _logger = logger;
        _itemVendorLocationIpc = itemVendorLocationIpc;
        _lifestreamIpc = lifestreamIpc;
        _territoryTypes = territoryTypes;
        _clientState = clientState;
    }

    /// <summary>
    /// 查一個道具的 NPC 商人。<b>只能從主執行緒呼叫。</b>
    /// </summary>
    /// <param name="itemId">道具 id。</param>
    /// <returns>
    /// 狀態，以及（狀態為 <see cref="VendorLookupState.Found"/> 時）挑出來的那一筆。
    /// 挑選規則：優先挑<b>角色目前所在區域</b>的商人（省一次傳送），
    /// 其次挑有名字的，最後照 npcId 排序讓結果每次一樣。
    /// </returns>
    public (VendorLookupState State, VendorHint? Hint) Lookup(uint itemId)
    {
        if (itemId == 0)
        {
            return (VendorLookupState.NoVendor, null);
        }

        if (!_cache.TryGetValue(itemId, out var hints))
        {
            if (DateTime.UtcNow < _retryUnknownAfter)
            {
                return (VendorLookupState.Unknown, null);
            }

            if (!_itemVendorLocationIpc.TryGetItemVendorsWorld(itemId, out var worldVendors))
            {
                _retryUnknownAfter = DateTime.UtcNow + UnknownRetryInterval;
                return (VendorLookupState.Unknown, null);
            }

            hints = this.BuildHintsFromWorld(worldVendors);

            _cache[itemId] = hints;
        }

        if (hints.Count == 0)
        {
            return (VendorLookupState.NoVendor, null);
        }

        uint currentTerritory = _clientState.TerritoryType;
        if (_bestByItem.TryGetValue(itemId, out var picked) && picked.Territory == currentTerritory)
        {
            return (VendorLookupState.Found, picked.Best);
        }

        var best = PickBest(hints, currentTerritory);
        _bestByItem[itemId] = (currentTerritory, best);
        return (VendorLookupState.Found, best);
    }

    /// <summary>與「所在區域優先 → 有名字優先 → npcId 小的」穩定排序後取第一筆相同（同分取清單裡先出現的）。</summary>
    private static VendorHint PickBest(List<VendorHint> hints, uint currentTerritory)
    {
        var best = hints[0];
        var bestKey = SortKey(best, currentTerritory);
        for (var i = 1; i < hints.Count; i++)
        {
            var key = SortKey(hints[i], currentTerritory);
            if (key.CompareTo(bestKey) < 0)
            {
                best = hints[i];
                bestKey = key;
            }
        }

        return best;
    }

    private static (int OtherZone, int NoName, uint NpcId) SortKey(VendorHint hint, uint currentTerritory) =>
        (hint.TerritoryTypeId == currentTerritory ? 0 : 1, string.IsNullOrEmpty(hint.NpcName) ? 1 : 0, hint.NpcId);

    /// <summary>Lifestream 裝了、載入了，而且現在沒在忙。</summary>
    public bool IsTravelAvailable() => _lifestreamIpc.IsAvailable();

    /// <summary>
    /// 請 Lifestream 把角色帶到這個商人身邊。
    /// </summary>
    /// <param name="hint">要去的商人。</param>
    /// <param name="itemName">寫進記錄用的道具名，讓 log 看得出是為了哪個道具跑的。</param>
    /// <returns>對方有沒有真的排進佇列。</returns>
    public bool Travel(VendorHint hint, string itemName)
    {
        // 允許飛行：Lifestream 在不可飛的區域會自動退回地面路線，不會因此失敗。
        return _lifestreamIpc.TryGoToMapPoint(
            hint.TerritoryTypeId,
            hint.WorldX,
            hint.WorldZ,
            true,
            $"製作清單「前往」：{itemName} → {(string.IsNullOrEmpty(hint.NpcName) ? "?" : hint.NpcName)}");
    }

    /// <summary>IVL 回的商人（世界座標）→ <see cref="VendorHint"/>。</summary>
    private List<VendorHint> BuildHintsFromWorld(List<VendorLocationInfo> vendors)
    {
        var hints = new List<VendorHint>();
        foreach (var vendor in vendors.OrderBy(c => c.NpcId))
        {
            if (hints.Count >= MaxHintsPerItem)
            {
                break;
            }

            // 我們的整個賣點是「帶你過去」，沒有位置就沒有東西可以帶。
            if (!vendor.HasLocation || vendor.TerritoryTypeId == 0)
            {
                continue;
            }

            hints.Add(new VendorHint
            {
                NpcId = vendor.NpcId,
                NpcName = vendor.NpcName ?? string.Empty,
                ShopName = vendor.ShopName ?? string.Empty,
                TerritoryTypeId = vendor.TerritoryTypeId,
                PlaceName = this.GetPlaceName(vendor.TerritoryTypeId),
                MapX = vendor.MapX,
                MapY = vendor.MapY,
                MapCoordinatesKnown = vendor.MapCoordinatesKnown,
                WorldX = vendor.WorldX,
                WorldZ = vendor.WorldZ,
                CostSummary = FormatCosts(vendor.Costs),
            });
        }

        return this.LogAndReturn(hints, "world");
    }

    private List<VendorHint> LogAndReturn(List<VendorHint> hints, string source)
    {
        if (hints.Count != 0)
        {
            _logger.LogDebug(
                "Vendor lookup ({Source}): {Count} located vendor(s), first is npc {NpcId} in territory {Territory}.",
                source,
                hints.Count,
                hints[0].NpcId,
                hints[0].TerritoryTypeId);
        }

        return hints;
    }

    private string GetPlaceName(uint territoryTypeId)
    {
        return _territoryTypes.GetRowOrDefault(territoryTypeId)?.PlaceName.ValueNullable?.Name.ExtractText()
               ?? string.Empty;
    }

    private static string FormatCosts(List<VendorCostInfo>? costs)
    {
        if (costs == null || costs.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var cost in costs)
        {
            if (string.IsNullOrEmpty(cost.CurrencyName))
            {
                continue;
            }

            if (builder.Length != 0)
            {
                builder.Append(" + ");
            }

            builder.Append(cost.Amount).Append(' ').Append(cost.CurrencyName);
        }

        return builder.ToString();
    }
}
