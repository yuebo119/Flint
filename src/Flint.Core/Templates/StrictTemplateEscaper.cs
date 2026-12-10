// Flint 静态站点生成器
// 严格模板转义执行层（B0.4 第 3 项）：[security] autoEscapeTemplates 开启时，
// 非 HTML 文本字段（Title/Description/Params/菜单名）在模型取值时按 HTML
// 实体转义；Content/Summary/inner 等已渲染 HTML 与 SafeString 原样输出。
// 默认关闭：两个引擎都没有 Go html/template 的上下文分析能力，整站强制
// 转义会把 .Content 二次转义、破坏主题兼容（见 README「HTML 转义契约」）。

using Flint.Core.Site;

namespace Flint.Core.Templates;

/// <summary>严格转义工具：开关判定 + 字符串/参数树递归转义（B0.4）</summary>
internal static class StrictTemplateEscaper
{
    /// <summary>嵌套深度上限：防深层参数树递归过深（正常配置远小于此）</summary>
    private const int MaxDepth = 16;

    /// <summary>是否启用严格转义（构建级开关，由 SiteBuilder 配置加载后设置）</summary>
    public static bool Enabled => BuildRenderStateAccess.AutoEscapeTemplates;

    /// <summary>文本字段转义（null 保持 null；开关关闭原样返回）</summary>
    public static string? Text(string? value) =>
        value is null || !Enabled ? value : HtmlAttributeEncoder.Encode(value);

    /// <summary>
    /// 参数值递归转义：字符串实体化，字典转 OrdinalIgnoreCase 副本并递归，
    /// 列表逐元素递归，其余类型原样。开关关闭时原样返回
    /// </summary>
    public static object? Value(object? value) => ValueCore(value, 0);

    private static object? ValueCore(object? value, int depth)
    {
        if (!Enabled || depth > MaxDepth)
        {
            return value;
        }

        switch (value)
        {
            case string s:
                return HtmlAttributeEncoder.Encode(s);
            case IReadOnlyDictionary<string, object> dict:
                // 副本用 OrdinalIgnoreCase：Fluid 的字典成员访问走字典自身比较器
                var copy = new Dictionary<string, object>(dict.Count, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in dict)
                {
                    copy[kv.Key] = ValueCore(kv.Value, depth + 1)!;
                }
                return copy;
            case IList<object> list:
                var items = new List<object>(list.Count);
                foreach (var item in list)
                {
                    items.Add(ValueCore(item, depth + 1)!);
                }
                return items;
            default:
                return value;
        }
    }
}
