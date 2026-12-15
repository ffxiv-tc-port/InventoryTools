using System;
using System.Collections.Generic;
using System.Linq;
using CriticalCommonLib.Services.Mediator;
using DalaMock.Host.Mediator;
using Dalamud.Bindings.ImGui;
using TcUiKit;
using InventoryTools.Extensions;
using InventoryTools.Logic.Settings.Abstract;
using InventoryTools.Services;
using Microsoft.Extensions.Logging;

namespace InventoryTools.Ui.Pages;

/// <summary>
/// Lists the settings of the given <see cref="SettingPage"/>s whose name or help text (shown text or English key)
/// contains every search term, under the same category headings, drawn with each setting's own <c>Draw</c>.
/// Settings are singletons reading the shared configuration, so a change here is the same change as on the original page.
/// The query lives only in memory; matching reruns only when the text changes. Draw thread only.
/// </summary>
public class SettingsSearchPage : Page
{
    private const int MaxBytes = 128;

    private readonly struct Row
    {
        public Row(string header, ISetting setting)
        {
            Header = header;
            Setting = setting;
        }

        public string Header { get; }
        public ISetting Setting { get; }
    }

    private readonly InventoryToolsConfiguration _configuration;
    private readonly byte[] _buffer = new byte[MaxBytes];
    private readonly List<Row> _rows = new();
    private readonly List<Row> _hits = new();
    private string _lastRaw = string.Empty;
    private string[] _terms = [];

    public SettingsSearchPage(ILogger<SettingsSearchPage> logger, ImGuiService imGuiService, InventoryToolsConfiguration configuration) : base(logger, imGuiService)
    {
        _configuration = configuration;
    }

    public override void Initialize()
    {
    }

    /// <summary>Takes the rows from the pages in sidebar order, keeping each page's own grouping and ordering.</summary>
    public void SetSources(IEnumerable<SettingPage> pages)
    {
        _rows.Clear();
        foreach (var page in pages)
        {
            foreach (var group in page.Settings)
            {
                var header = page.ChildPages != null ? page.Name + " / " + group.Key.FormattedName() : page.Name;
                foreach (var setting in group.Value.OrderBy(c => c.Order ?? 999))
                {
                    _rows.Add(new Row(header, setting));
                }
            }
        }

        Apply(_lastRaw, true);
    }

    public override string Name => "Search Settings".Loc();

    public override List<MessageBase>? Draw()
    {
        DrawBox();

        if (_terms.Length == 0)
        {
            TcUi.Wrapped("Type above to list the matching settings from every settings page; a change made here is the same as on the original page.".Loc());
            return null;
        }

        if (_hits.Count == 0)
        {
            ImGui.TextDisabled("No settings match the search.".Loc());
            return null;
        }

        string? lastHeader = null;
        foreach (var hit in _hits)
        {
            if (!ReferenceEquals(hit.Header, lastHeader))
            {
                if (lastHeader != null)
                {
                    ImGui.Spacing();
                }

                ImGui.TextUnformatted(hit.Header);
                ImGui.Separator();
                lastHeader = hit.Header;
            }

            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 5);
            hit.Setting.Draw(_configuration, null, null, null);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 5);
        }

        return null;
    }

    private void DrawBox()
    {
        var style = ImGui.GetStyle();
        var clearLabel = "Clear".Loc();
        var clearWidth = ImGui.CalcTextSize(clearLabel).X + style.FramePadding.X * 2;
        ImGui.SetNextItemWidth(Math.Max(120f * ImGui.GetFontSize() / 16f, ImGui.GetContentRegionAvail().X - clearWidth - style.ItemSpacing.X));
        if (ImGui.InputTextWithHint("###ITSettingsSearch", "Search settings by name or description".Loc(), _buffer))
        {
            Apply(ReadBuffer(), false);
        }

        if (ImGui.IsItemHovered())
        {
            TcUi.Tooltip(("Shows only the settings whose name or description contains the text; " +
                           "separate words with spaces to require all of them.\n" +
                           "The search text is not saved.").Loc());
        }

        ImGui.SameLine();
        // Not ImRaii.Disabled: it allocates a disposer each time it disables, and an empty box is the usual state.
        var empty = _terms.Length == 0;
        if (empty)
        {
            ImGui.BeginDisabled();
        }

        ImGui.PushID("ITSettingsSearchClear");
        var clear = ImGui.Button(clearLabel);
        ImGui.PopID();
        if (empty)
        {
            ImGui.EndDisabled();
        }

        if (clear)
        {
            Array.Clear(_buffer);
            Apply(string.Empty, false);
        }

        ImGui.Spacing();
    }

    private string ReadBuffer()
    {
        var length = Array.IndexOf(_buffer, (byte)0);
        if (length < 0)
        {
            length = _buffer.Length;
        }

        return System.Text.Encoding.UTF8.GetString(_buffer, 0, length);
    }

    private void Apply(string raw, bool force)
    {
        if (!force && string.Equals(raw, _lastRaw, StringComparison.Ordinal))
        {
            return;
        }

        _lastRaw = raw;
        _terms = SettingsSearchMatch.Terms(raw);
        _hits.Clear();
        if (_terms.Length == 0)
        {
            return;
        }

        foreach (var row in _rows)
        {
            var name = row.Setting.Name;
            var help = row.Setting.HelpText;
            if (SettingsSearchMatch.Matches(_terms, name, help, Original(name), Original(help)))
            {
                _hits.Add(row);
            }
        }
    }

    private static string? Original(string? shown) => shown == null ? null : Localization.Original(shown);

    public override bool IsMenuItem => false;
    public override bool DrawBorder => true;
}
