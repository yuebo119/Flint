// Flint 静态站点生成器
// 菜单构建器

using Flint.Core.Abstractions;
using Flint.Core.Configuration;

namespace Flint.Core.Site;

/// <summary>
/// 菜单构建器
/// 构建多级嵌套菜单结构
/// </summary>
public sealed class MenuBuilder
{
    private readonly Dictionary<string, List<MenuItemConfig>> _menuConfigs = new();

    /// <summary>
    /// 添加菜单项配置
    /// </summary>
    public void AddMenuItem(string menuName, MenuItemConfig config)
    {
        if (!_menuConfigs.TryGetValue(menuName, out var items))
        {
            items = [];
            _menuConfigs[menuName] = items;
        }
        items.Add(config);
    }

    /// <summary>
    /// 从页面构建菜单
    /// </summary>
    public void AddFromPages(IEnumerable<PageContext> pages, Func<PageContext, IReadOnlyDictionary<string, MenuItemConfig>?> getMenuConfig)
    {
        foreach (var page in pages)
        {
            var menuConfigs = getMenuConfig(page);
            if (menuConfigs == null)
                continue;

            foreach (var (menuName, config) in menuConfigs)
            {
                var itemConfig = config with
                {
                    Name = config.Name ?? page.Title,
                    URL = config.URL ?? page.RelPermalink,
                    // 页面来源标记：hasMenuCurrent/IsMenuCurrent 的 Hugo 语义
                    // 依赖 MenuEntry.Page 非 nil
                    FromPage = true
                };
                AddMenuItem(menuName, itemConfig);
            }
        }
    }

    /// <summary>
    /// 构建菜单集合
    /// </summary>
    public MenuCollection Build(string? currentPath = null)
    {
        var menus = new Dictionary<string, IReadOnlyList<MenuItem>>(StringComparer.Ordinal);

        foreach (var (menuName, configs) in _menuConfigs)
        {
            var items = BuildMenuItems(configs, currentPath);
            // B1.12：站点对象全构建共享，is_active 不能构造时固定。显式传
            // currentPath 时保持旧语义（固定该页），否则渲染期按当前页投影
            menus[menuName] = new ActiveMenuItems(items, currentPath);
        }

        return new MenuCollection { Menus = menus };
    }

    /// <summary>
    /// 菜单项是否为当前页的 active 项（B1.12 单一事实源）：URL 与当前页相同，
    /// 或当前页位于 URL 指向的目录之下（按 "/" 边界，避免 "/posts" 误匹配
    /// "/posts-other"）。只对站内绝对路径（以 "/" 开头）判定，外链与相对链接
    /// 不参与高亮；空 URL 恒 false（空串前缀恒匹配的旧缺陷）
    /// </summary>
    public static bool ComputeIsActive(string? url, string? currentPath)
    {
        if (string.IsNullOrEmpty(url) || currentPath is null || url[0] != '/')
        {
            return false;
        }
        if (url == "/")
        {
            return currentPath == "/";
        }
        var target = url.TrimEnd('/');
        if (target.Length == 0)
        {
            return false;
        }
        var current = currentPath.TrimEnd('/');
        if (current.Equals(target, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return current.Length > target.Length &&
               current[target.Length] == '/' &&
               current.StartsWith(target, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>按指定页重算菜单项 active（递归 children；MenuBuilder 与动态投影共用）</summary>
    internal static MenuItem Project(MenuItem item, string? currentPath)
    {
        var isActive = ComputeIsActive(item.URL, currentPath);
        if (item.Children.Count == 0)
        {
            return item with { IsActive = isActive };
        }
        var children = new List<MenuItem>(item.Children.Count);
        foreach (var child in item.Children)
        {
            children.Add(Project(child, currentPath));
        }
        return item with { IsActive = isActive, Children = children };
    }

    private static List<MenuItem> BuildMenuItems(List<MenuItemConfig> configs, string? currentPath)
    {
        // 按权重排序
        var sorted = configs.OrderBy(c => c.Weight).ToList();

        // 构建层级结构
        var rootItems = new List<MenuItem>();
        var itemMap = new Dictionary<string, MenuItem>();

        // 第一遍：创建所有菜单项
        foreach (var config in sorted)
        {
            var item = new MenuItem
            {
                Name = config.Name ?? "",
                URL = config.URL ?? "",
                Weight = config.Weight,
                Identifier = config.Identifier,
                Parent = config.Parent,
                Pre = config.Pre,
                Post = config.Post,
                // active 规则见 ComputeIsActive（空 URL / 目录边界 / 外链均在此收口）
                IsActive = ComputeIsActive(config.URL, currentPath),
                HasPage = config.FromPage
            };

            if (!string.IsNullOrEmpty(config.Identifier))
            {
                itemMap[config.Identifier] = item;
            }

            if (string.IsNullOrEmpty(config.Parent))
            {
                rootItems.Add(item);
            }
        }

        // 第二遍：按父项分组后自底向上装配。
        // 此前逐条 with 重建不回写 itemMap：同一父项的第二个子项会加到旧实例上
        // （前面的子项静默丢失），孙项因不在 rootItems 中被直接跳过
        var childrenByParent = sorted
            .Where(c => !string.IsNullOrEmpty(c.Parent))
            .GroupBy(c => c.Parent!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        // 配置错误（重复 Identifier 等）可使父子链成环——无防护的递归会
        // StackOverflow 且不可捕获，整个进程崩溃
        var resolving = new HashSet<string>(StringComparer.Ordinal);

        MenuItem Resolve(MenuItem node)
        {
            if (node.Identifier is null ||
                !childrenByParent.TryGetValue(node.Identifier, out var kidConfigs))
            {
                return node;
            }

            if (!resolving.Add(node.Identifier))
            {
                // 已在解析栈中：环引用，保留现有子树不再下钻
                return node;
            }

            try
            {
                var children = new List<MenuItem>();
                foreach (var kidConfig in kidConfigs)
                {
                    if (kidConfig.Identifier is not null &&
                        itemMap.TryGetValue(kidConfig.Identifier, out var kid))
                    {
                        children.Add(Resolve(kid));
                    }
                }

                // MenuItem.Children 只读，with 重建并回写 itemMap（兄弟/父层引用拿到最新）
                var updated = node with { Children = children };
                itemMap[node.Identifier] = updated;
                return updated;
            }
            finally
            {
                resolving.Remove(node.Identifier);
            }
        }

        for (var i = 0; i < rootItems.Count; i++)
        {
            rootItems[i] = Resolve(rootItems[i]);
        }

        return rootItems;
    }
}

/// <summary>
/// 按当前渲染页投影 active 状态的菜单项列表（B1.12）。站点对象在单次构建内
/// 全部页面共享，菜单项 is_active 不能在构造时固定：本类型在枚举/索引时读
/// <see cref="BuildRenderStateAccess.GetCurrentPageRelPermalink"/> 重算，
/// 投影结果按页缓存（同页多次读取只算一次；并行页各自投影，最后写入者胜出，
/// 各自返回自己的局部结果）。显式 currentPath 时直接返回构造基线（已按该页算好）
/// </summary>
internal sealed class ActiveMenuItems : IReadOnlyList<MenuItem>
{
    private readonly IReadOnlyList<MenuItem> _source;
    private readonly string? _fixedPath;
    private Projection? _cache;

    public ActiveMenuItems(IReadOnlyList<MenuItem> source, string? fixedPath)
    {
        _source = source;
        _fixedPath = fixedPath;
    }

    public int Count => _source.Count;

    public MenuItem this[int index] => Projected()[index];

    public IEnumerator<MenuItem> GetEnumerator() => Projected().GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    private IReadOnlyList<MenuItem> Projected()
    {
        if (_fixedPath is not null)
        {
            return _source;
        }
        var page = BuildRenderStateAccess.GetCurrentPageRelPermalink();
        if (page is null)
        {
            // 无当前页（站点级渲染/直调）：返回构造基线，避免每次分配
            return _source;
        }
        var cached = _cache;
        if (cached is not null && string.Equals(cached.Page, page, StringComparison.Ordinal))
        {
            return cached.Items;
        }
        var items = new List<MenuItem>(_source.Count);
        foreach (var item in _source)
        {
            items.Add(MenuBuilder.Project(item, page));
        }
        _cache = new Projection(page, items);
        return items;
    }

    private sealed record Projection(string Page, IReadOnlyList<MenuItem> Items);
}

