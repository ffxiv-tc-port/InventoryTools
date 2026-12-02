using InventoryTools;
using InventoryTools.Ui.Pages;

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new Exception(message);
}

// 詞切分：半形與全形空白都算分隔，全空白＝沒在搜尋。
Check(SettingsSearchMatch.Terms(null).Length == 0, "null should mean no search");
Check(SettingsSearchMatch.Terms("").Length == 0, "empty should mean no search");
Check(SettingsSearchMatch.Terms("  \u3000 ").Length == 0, "whitespace-only (incl. ideographic space) should mean no search");
Check(SettingsSearchMatch.Terms(" 修理  坐騎 ").SequenceEqual(new[] { "修理", "坐騎" }), "split on ASCII spaces and trim");
Check(SettingsSearchMatch.Terms("修理\u3000坐騎").SequenceEqual(new[] { "修理", "坐騎" }), "split on ideographic space");

string[] T(string raw) => SettingsSearchMatch.Terms(raw);

// 沒有詞＝全部符合（空搜尋照原樣顯示）。
Check(SettingsSearchMatch.Matches([], "anything"), "no terms should match everything");
Check(SettingsSearchMatch.Matches([], null), "no terms should match even null text");

// 標籤或說明含該字。
Check(SettingsSearchMatch.Matches(T("延遲"), "製作選單加延遲"), "label substring");
Check(SettingsSearchMatch.Matches(T("動畫"), "製作選單加延遲", "如果卡動畫可以調高"), "help substring");
Check(!SettingsSearchMatch.Matches(T("坐騎"), "製作選單加延遲", "如果卡動畫可以調高"), "unrelated row must not match");

// 英文（未翻譯的鍵）不分大小寫。
Check(SettingsSearchMatch.Matches(T("sprint"), "Auto-Use Moon Sprint"), "case-insensitive ASCII");
Check(SettingsSearchMatch.Matches(T("TATARU"), null, "Calls TataruPraise once"), "case-insensitive in help");

// 多個詞：每個都要符合，可以分散在不同段（例如分節標題＋列標籤）。
Check(SettingsSearchMatch.Matches(T("安全 延遲"), "製作選單加延遲", null, null, null, "安全設定"), "terms may split across label and section title");
Check(!SettingsSearchMatch.Matches(T("安全 坐騎"), "製作選單加延遲", null, null, null, "安全設定"), "every term must be found somewhere");
Check(SettingsSearchMatch.Matches(T("修理"), "在商人處修理", null, null, "修理設定"), "group title match");
Check(SettingsSearchMatch.Matches(T("修理"), "門檻", null, null, "修理設定", "自動化"), "group title alone shows the row");

// null 段落一律略過，不擲例外。
Check(!SettingsSearchMatch.Matches(T("x"), null, null, null, null, null), "all-null text never matches a term");

// Reverse lookup used to also match the English key of a translated name or help text.
var dir = Path.Combine(Path.GetTempPath(), "it-settings-search-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    File.WriteAllText(Path.Combine(dir, "LanguageChineseTraditional.ini"),
        "Automatically download prices?==自動下載價格？\r\n" +
        "Line one\\nline two==第一行\\n第二行\r\n" +
        "Clear==清除\r\n" +
        "Clear All==清除\r\n" +
        "no separator line\r\n");
    Localization.Init(dir);
    Check(Localization.LoadError == null, "ini should load");
    Check("Automatically download prices?".Loc() == "自動下載價格？", "forward lookup");
    Check(Localization.Original("自動下載價格？") == "Automatically download prices?", "reverse lookup");
    Check(Localization.Original("第一行\n第二行") == "Line one\nline two", "reverse lookup unescapes backslash-n like the forward one");
    Check(Localization.Original("清除") == "Clear", "shared translation keeps the first key");
    Check(Localization.Original("Automatically download prices?") == null, "an English key is not a translation");
    Check(Localization.Original("沒有這個字串") == null, "unknown text has no original");

    var name = "Automatically download prices?".Loc();
    Check(SettingsSearchMatch.Matches(T("價格"), name, null, Localization.Original(name)), "Chinese term hits the shown name");
    Check(SettingsSearchMatch.Matches(T("download PRICES"), name, null, Localization.Original(name)), "English terms hit the original key");
    Check(!SettingsSearchMatch.Matches(T("download"), name), "without the original the English term misses");

    Localization.Init(null);
    Check(Localization.Original("自動下載價格？") == null, "re-init clears the reverse map");
}
finally
{
    Directory.Delete(dir, true);
}

Console.WriteLine($"SettingsSearchMatch: {checks} checks passed");
