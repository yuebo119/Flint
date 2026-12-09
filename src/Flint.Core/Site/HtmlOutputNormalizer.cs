// Flint 静态站点生成器
// HTML 输出规范化：对齐 Go html/template 的序列化行为
//
// Hugo 的模板输出经过 html/template 解析再序列化——void 元素（meta/link/br…）
// 的自闭合斜杠被剥掉（`<meta ... />` → `<meta ...>`）。Flint 直接透传模板文本，
// 主题自带的 ` />` 全部保留 → 每页每个 void 标签都与 Hugo 差一个字符，
// 是结构相似度的最大单一噪声源（21 主题全量实测）。
// 仅处理 **void 元素**（HTML5 语义下自闭合斜杠本就无意义），引号内的 `/>`
// 不受影响；非 void 元素（script/div…）保持原样。

namespace Flint.Core.Site;

internal static partial class HtmlOutputNormalizer
{
    // HTML 注释剥离：Go html/template 序列化时丢弃**普通**注释，但
    // **条件注释**（`<!--[if lt IE 9]>…<![endif]-->`）只剥标记、内容保留
    //（html/template 文档明载；console 的 html5shiv/respond 脚本实测——
    //  整段吞掉会让 Flint 独缺这两个脚本）。script/style 体内可能含
    //  "<!--"（旧式 JS 隐藏、字符串）——分段保护、原样保留
    //
    // 注意：Go html/template 对字面 HTML **逐字透传**——模板自写的
    // `<meta … />` 自闭合斜杠在 Hugo 产物里原样保留（xmin/narrow/console
    // 实测），故此处**不做** void 斜杠规范化（初版做过，S3 反向验证否决）

    public static string Normalize(string html)
    {
        if (string.IsNullOrEmpty(html) || !html.Contains("<!--", StringComparison.Ordinal))
        {
            return html;
        }

        // B5.2：手写线性扫描替代两遍正则（等价性由 HtmlOutputNormalizerTests 的
        // 参考实现对拍保证）。扫描顺序：script/style 整体保留（内部不解释）、
        // 条件注释标记剥除、普通注释整段剥除、其余原样输出
        var sb = new System.Text.StringBuilder(html.Length);
        var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0)
            {
                sb.Append(html, i, html.Length - i);
                break;
            }
            sb.Append(html, i, lt - i);

            // script/style：整体保留到闭合标签（内容里的 "<!--" 不参与注释扫描）
            if (TrySkipRawElement(html, lt, "script", out var rawEnd) ||
                TrySkipRawElement(html, lt, "style", out rawEnd))
            {
                sb.Append(html, lt, rawEnd - lt);
                i = rawEnd;
                continue;
            }

            if (html.AsSpan(lt).StartsWith("<!--", StringComparison.Ordinal))
            {
                // 条件注释开标记：<!--[if ...]>（可带尾随 " -->"）→ 剥标记、内容保留
                if (TryStripConditionalOpen(html, lt, out var afterOpen))
                {
                    i = afterOpen;
                    continue;
                }
                // <!--<![endif]--> → 整段剥
                if (html.AsSpan(lt + 4).StartsWith("<![endif]", StringComparison.OrdinalIgnoreCase))
                {
                    i = SkipPastArrow(html, lt);
                    continue;
                }
                // 普通注释：惰性到第一个 "-->"
                var end = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                if (end < 0)
                {
                    sb.Append(html, lt, html.Length - lt);
                    break;
                }
                i = end + 3;
                continue;
            }

            // 裸 <![endif]-->（downlevel-revealed 闭标记）
            if (html.AsSpan(lt).StartsWith("<![endif]", StringComparison.OrdinalIgnoreCase))
            {
                i = SkipPastArrow(html, lt);
                continue;
            }

            sb.Append('<');
            i = lt + 1;
        }

        return sb.ToString();
    }

    /// <summary>在 lt 处是否为指定 raw 元素（&lt;script / &lt;style，词边界）——是则给出闭合标签之后的位置</summary>
    private static bool TrySkipRawElement(string html, int lt, string tagName, out int end)
    {
        end = 0;
        var after = lt + 1 + tagName.Length;
        if (after > html.Length ||
            !html.AsSpan(lt + 1).StartsWith(tagName.AsSpan(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        // 词边界：&lt;script 后必须是空白、'>' 或 '/'
        if (after < html.Length && html[after] is not (' ' or '\t' or '\r' or '\n' or '>' or '/'))
        {
            return false;
        }

        // 闭合标签：</script 或 </style；未闭合时保留到末尾
        var close = html.IndexOf("</" + tagName, lt + 1, StringComparison.OrdinalIgnoreCase);
        if (close < 0)
        {
            end = html.Length;
            return true;
        }
        var closeGt = html.IndexOf('>', close);
        end = closeGt < 0 ? html.Length : closeGt + 1;
        return true;
    }

    /// <summary>
    /// 剥条件注释开标记：<c>&lt;!--[if ...]&gt;</c>（可带尾随 <c> --&gt;</c>）。
    /// 成功时 afterOpen 指向标记之后的第一个字符
    /// </summary>
    private static bool TryStripConditionalOpen(string html, int lt, out int afterOpen)
    {
        afterOpen = 0;
        var i = lt + 4; // 跳过 "<!--"
        if (i + 3 > html.Length || !html.AsSpan(i).StartsWith("[if", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        // 找 "]>"（允许 ] 与 > 之间有空白）
        var closeBracket = html.IndexOf(']', i);
        if (closeBracket < 0)
        {
            return false;
        }
        var gt = closeBracket + 1;
        while (gt < html.Length && char.IsWhiteSpace(html[gt]))
        {
            gt++;
        }
        if (gt >= html.Length || html[gt] != '>')
        {
            return false;
        }
        gt++; // 跳过 '>'
        // downlevel-hidden 形态：紧接 " -->"
        var j = gt;
        while (j < html.Length && char.IsWhiteSpace(html[j]))
        {
            j++;
        }
        if (j + 3 <= html.Length && html.AsSpan(j).StartsWith("-->", StringComparison.Ordinal))
        {
            gt = j + 3;
        }
        afterOpen = gt;
        return true;
    }

    /// <summary>从 lt 处跳到 "-->": 之后（含）；无 "-->" 时跳到末尾</summary>
    private static int SkipPastArrow(string html, int lt)
    {
        var end = html.IndexOf("-->", lt, StringComparison.Ordinal);
        return end < 0 ? html.Length : end + 3;
    }
}
