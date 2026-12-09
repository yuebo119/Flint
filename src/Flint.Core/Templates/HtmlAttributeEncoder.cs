// Flint 静态站点生成器
// HTML 拼接编码（B0.4 分层落地）：引擎自己生成 HTML 的位置（属性位、class 名）
// 统一走这里做属性值编码。模板作者输出的内容不做全局转义（引擎无 Go
// html/template 的上下文分析能力，全局实体转义会把 .Content/inner 等已渲染
// HTML 二次转义，破坏主题兼容——0.3 裁决）。

using System.Text;

namespace Flint.Core.Templates;

/// <summary>
/// HTML 属性值编码：<c>&lt; &gt; &amp; " '</c> 五字符实体化。
/// 用于引擎拼接的 src/srcset/sizes/alt/class/data-* 等属性位（B0.4）
/// </summary>
public static class HtmlAttributeEncoder
{
    /// <summary>属性值编码（null/空串返回空串）</summary>
    public static string Encode(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        // 常见路径无特殊字符时零分配返回原串
        var needsEncoding = false;
        foreach (var c in value)
        {
            if (c is '&' or '<' or '>' or '"' or '\'')
            {
                needsEncoding = true;
                break;
            }
        }
        if (!needsEncoding)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 16);
        foreach (var c in value)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&#39;"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}

/// <summary>
/// 显式安全字符串（SafeString）：由 <c>safeHTML</c>/<c>safe_html</c>/<c>safeJS</c>
/// 等过滤器返回，表示"这段内容已可信，按原始 HTML 输出"。ToString 返回原文，
/// 模板引擎按普通字符串输出；类型本身是严格转义模式（security.autoEscapeTemplates）
/// 的判定依据（B0.4 第 2 项）。
/// </summary>
public sealed record SafeString(string Value)
{
    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>隐式转换：模板输出/拼接时无需显式取 Value</summary>
    public static implicit operator string(SafeString safe) => safe.Value;
}
