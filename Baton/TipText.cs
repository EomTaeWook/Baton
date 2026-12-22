using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Baton
{
    // 보이는 줄 뒤에 글이 남으면 마지막 줄 끝에 말줄임표를 붙인다.
    internal sealed class TipText : TextBlock
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);

        protected override TextLayout CreateTextLayout(string text)
        {
            var layout = base.CreateTextLayout(text);
            if (string.IsNullOrEmpty(text))
            {
                return layout;
            }
            var shown = layout.TextLines.Sum(line => line.Length);
            if (shown >= text.Length)
            {
                return layout;
            }
            // TextTrimming은 마지막 줄이 비었거나 자리가 남으면 말줄임표를 붙이지 않는다. 글과 말줄임표가 함께 남았을 때만 그대로 쓴다.
            var last = layout.TextLines[^1];
            if (last.HasCollapsed)
            {
                if (last.TextRuns.Count > 1)
                {
                    return layout;
                }
            }
            // 기본 메서드는 캐시된 이전 글을 돌려주므로 다시 부르지 않는다.
            Typeface typeface = new(FontFamily, FontStyle, FontWeight, FontStretch);
            TextLayout marked = new($"{text[..shown].TrimEnd()}…", typeface, FontSize, Foreground, TextAlignment, TextWrapping, TextTrimming, maxWidth: layout.MaxWidth, maxHeight: layout.MaxHeight, maxLines: MaxLines);
            layout.Dispose();
            return marked;
        }
    }
}
