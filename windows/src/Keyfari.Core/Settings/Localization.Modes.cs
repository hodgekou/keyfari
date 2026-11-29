// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

public static partial class Localizer
{
    // Texts shown by Keyfari.Modes: toasts and the search bar.
    // Add an entry when a mode shows a new text. The English text is the key.
    private static Dictionary<string, Entry> ModeEntries() => new()
    {
        ["Type to search"] = new("输入以搜索", "入力して検索"),
        ["1 match"] = new("1 个匹配", "1 件"),
        ["{0} matches"] = new("{0} 个匹配", "{0} 件"),
        ["There is no click to repeat yet."] = new("还没有可以重复的点击。", "繰り返すクリックがまだありません。"),
        ["The element you clicked last is not on screen."] = new("上次点击的元素不在屏幕上。", "最後にクリックした要素は画面上にありません。"),
        ["The window changed before the click, so nothing was clicked."] = new(
            "点击前窗口已变化，因此没有点击。", "クリックの前にウィンドウが変わったため、クリックしませんでした。"),
        ["The window changed before the drag, so nothing was dragged."] = new(
            "拖动前窗口已变化，因此没有拖动。", "ドラッグの前にウィンドウが変わったため、ドラッグしませんでした。"),
        ["This window runs as administrator, so Keyfari cannot control it."] = new(
            "此窗口以管理员身份运行，Keyfari 无法操作它。", "このウィンドウは管理者として実行されているため、Keyfari では操作できません。"),
    };
}
