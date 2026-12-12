// 从源码提取 public API 表面，输出完整成员参考与类型索引供 docs/ 使用。
// 用法：dotnet run --file scripts/api-extract.cs -- src/Flint.Core [--out docs/api-reference.md] [--index tmp/type-index.md] [--check]
#:package Microsoft.CodeAnalysis.CSharp@5.12.0
#:property PublishAot=false
#:property ManagePackageVersionsCentrally=false
#:property EnableNETAnalyzers=false

using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var argsList = args.ToList();
if (argsList.Count == 0)
{
    Console.Error.WriteLine("用法: dotnet run --file scripts/api-extract.cs -- <源码目录> [--out <输出文件>]");
    return 1;
}

var root = Path.GetFullPath(argsList[0]);
var checkOnly = argsList.Contains("--check");
var outPath = "docs/api-reference.md";
var outIndex = argsList.IndexOf("--out");
if (outIndex >= 0 && outIndex + 1 < argsList.Count)
{
    outPath = argsList[outIndex + 1];
}
var indexPath = "tmp/type-index.md";
var indexArg = argsList.IndexOf("--index");
if (indexArg >= 0 && indexArg + 1 < argsList.Count)
{
    indexPath = argsList[indexArg + 1];
}

var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
    .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
             && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
    .OrderBy(f => f, StringComparer.Ordinal)
    .ToList();

var byNamespace = new SortedDictionary<string, List<TypeEntry>>(StringComparer.Ordinal);
var typeCount = 0;
var memberCount = 0;

foreach (var file in files)
{
    var text = File.ReadAllText(file);
    var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview));
    var rootNode = tree.GetRoot();

    foreach (var ns in rootNode.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
    {
        var nsName = ns.Name.ToString();
        foreach (var type in ns.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            if (!HasModifier(type.Modifiers, "public") || IsNested(type)) continue;
            if (type is InterfaceDeclarationSyntax) { }
            var entry = BuildType(type, text);
            if (!byNamespace.TryGetValue(nsName, out var list))
            {
                list = new List<TypeEntry>();
                byNamespace[nsName] = list;
            }
            list.Add(entry);
            typeCount++;
            memberCount += entry.Members.Count;
        }
        // enum 声明不继承 TypeDeclarationSyntax
        foreach (var en in ns.DescendantNodes().OfType<EnumDeclarationSyntax>())
        {
            if (!HasModifier(en.Modifiers, "public")) continue;
            var summary = GetSummary(en);
            var entry = new TypeEntry("enum", en.Identifier.Text, en.BaseList?.ToString() ?? "", summary,
                en.Members.Select(m => new MemberEntry(m.Identifier.Text, "enum value", GetSummary(m))).ToList());
            if (!byNamespace.TryGetValue(nsName, out var list))
            {
                list = new List<TypeEntry>();
                byNamespace[nsName] = list;
            }
            list.Add(entry);
            typeCount++;
            memberCount += entry.Members.Count;
        }
    }
}

var sb = new StringBuilder();
sb.AppendLine("# Flint.Core API 参考（完整成员清单）");
sb.AppendLine();
sb.AppendLine("> 本文件由 `scripts/api-extract.cs` 从源码自动生成，请勿手改。");
sb.AppendLine("> 重新生成命令见 `docs/API.md` 文末；手写指南与扩展说明见 `docs/API.md`。");
sb.AppendLine();
var relRoot = Path.GetRelativePath(Directory.GetCurrentDirectory(), root).Replace('\\', '/');
sb.AppendLine($"> 生成时间：{DateTime.Now:yyyy-MM-dd}；源目录：`{relRoot}`；规模：{files.Count} 个源文件，{typeCount} 个 public 类型，{memberCount} 个 public 成员。");
sb.AppendLine();

// partial 类型可能跨文件声明，按名称合并成员
var deduped = new SortedDictionary<string, List<TypeEntry>>(StringComparer.Ordinal);
foreach (var (ns, types) in byNamespace)
{
    var merged = new List<TypeEntry>();
    foreach (var t in types.OrderBy(t => t.Name, StringComparer.Ordinal))
    {
        var found = merged.FindIndex(x => x.Name == t.Name);
        if (found < 0)
        {
            merged.Add(t);
            continue;
        }
        merged[found] = merged[found] with { Members = merged[found].Members.Concat(t.Members).ToList() };
    }
    deduped[ns] = merged;
}
byNamespace = deduped;

foreach (var (ns, types) in byNamespace)
{
    sb.AppendLine($"## {ns}");
    sb.AppendLine();
    foreach (var t in types.OrderBy(t => t.Name, StringComparer.Ordinal))
    {
        sb.AppendLine($"### `{t.Name}` ({t.Kind}{t.Base})");
        if (!string.IsNullOrWhiteSpace(t.Summary))
        {
            sb.AppendLine();
            sb.AppendLine(t.Summary);
        }
        if (t.Members.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("| 成员 | 种类 | 说明 |");
            sb.AppendLine("|---|---|---|");
            foreach (var m in t.Members)
            {
                var sig = m.Signature.Replace("|", "\\|").Replace("\r", "").Replace("\n", " ");
                if (sig.Length > 400) sig = sig[..397] + "...";
                var sum = (m.Summary ?? "").Replace("|", "\\|").Replace("\r", "").Replace("\n", " ");
                if (sum.Length > 300) sum = sum[..297] + "...";
                sb.AppendLine($"| `{sig}` | {m.Kind} | {sum} |");
            }
        }
        sb.AppendLine();
    }
}

var rendered = sb.ToString();
if (checkOnly)
{
    if (!File.Exists(outPath))
    {
        Console.Error.WriteLine($"检查失败：{outPath} 不存在");
        return 1;
    }

    static string Normalize(string text) =>
        Regex.Replace(text, @"生成时间：\d{4}-\d{2}-\d{2}", "生成时间：DATE");

    if (!string.Equals(Normalize(File.ReadAllText(outPath)), Normalize(rendered), StringComparison.Ordinal))
    {
        Console.Error.WriteLine($"检查失败：{outPath} 与源码不一致，请重新生成");
        return 1;
    }

    Console.Error.WriteLine($"检查通过：{outPath} 与源码一致");
    return 0;
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
File.WriteAllText(outPath, rendered);
Console.Error.WriteLine($"已写出 {outPath}：{typeCount} 类型 / {memberCount} 成员");

// 类型索引：类型 / 种类 / 命名空间 / 成员数 / 一句话说明（供 docs/API.md 引用）
var idx = new StringBuilder();
idx.AppendLine("| 类型 | 种类 | 命名空间 | 成员 | 说明 |");
idx.AppendLine("|---|---|---|---|---|");
foreach (var (ns, types) in byNamespace)
{
    foreach (var t in types.OrderBy(t => t.Name, StringComparer.Ordinal))
    {
        var sum = (t.Summary ?? "").Replace("|", "\\|").Replace("\n", " ");
        if (sum.Length > 60) sum = sum[..57] + "...";
        var shortNs = ns.Replace("Flint.Core", "").TrimStart('.');
        idx.AppendLine($"| `{t.Name}` | {t.Kind}{t.Base} | {shortNs} | {t.Members.Count} | {sum} |");
    }
}
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(indexPath))!);
File.WriteAllText(indexPath, idx.ToString());
Console.Error.WriteLine($"已写出 {indexPath}：{typeCount} 行索引");
return 0;

static bool IsNested(TypeDeclarationSyntax t) => t.Parent is TypeDeclarationSyntax;

static bool HasModifier(SyntaxTokenList modifiers, string name) =>
    modifiers.Any(m => m.Text == name);

static TypeEntry BuildType(TypeDeclarationSyntax type, string source)
{
    var summary = GetSummary(type);
    var kind = type switch
    {
        InterfaceDeclarationSyntax => "interface",
        RecordDeclarationSyntax r => r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "record struct" : "record",
        StructDeclarationSyntax => "struct",
        _ => "class"
    };
    var baseList = type.BaseList is null ? "" : " : " + string.Join(", ", type.BaseList.Types.Select(b => b.Type.ToString()));
    var members = new List<MemberEntry>();
    var isInterface = type is InterfaceDeclarationSyntax;

    bool Visible(SyntaxTokenList modifiers) =>
        isInterface
            ? !modifiers.Any(m => m.Text is "private" or "protected" or "internal")
            : HasModifier(modifiers, "public");

    // record 主构造参数属于 public API 表面
    if (type is RecordDeclarationSyntax { ParameterList: { } pList })
    {
        var recParams = string.Join(", ", pList.Parameters.Select(p => p.ToString()));
        if (recParams.Length > 0)
        {
            members.Add(new MemberEntry($"({recParams})", "primary ctor", null));
        }
    }

    foreach (var member in type.Members)
    {
        switch (member)
        {
            case MethodDeclarationSyntax m when Visible(m.Modifiers):
            {
                var sig = SignatureOf(m);
                members.Add(new MemberEntry(sig, "method", GetSummary(m)));
                break;
            }
            case PropertyDeclarationSyntax p when Visible(p.Modifiers):
                members.Add(new MemberEntry(SignatureOf(p), "property", GetSummary(p)));
                break;
            case FieldDeclarationSyntax f when Visible(f.Modifiers):
                foreach (var v in f.Declaration.Variables)
                {
                    var mods = f.Modifiers.ToString();
                    var init = v.Initializer is null ? "" : " = " + v.Initializer.Value.ToString();
                    var sig = string.IsNullOrWhiteSpace(mods)
                        ? $"{f.Declaration.Type} {v.Identifier.Text}{init}"
                        : $"{mods} {f.Declaration.Type} {v.Identifier.Text}{init}";
                    members.Add(new MemberEntry(Regex.Replace(sig, @"\s+", " "), "field", GetSummary(f)));
                }
                break;
            case ConstructorDeclarationSyntax c when Visible(c.Modifiers):
                members.Add(new MemberEntry(SignatureOf(c), "ctor", GetSummary(c)));
                break;
            case EventDeclarationSyntax e when Visible(e.Modifiers):
                members.Add(new MemberEntry(SignatureOf(e), "event", GetSummary(e)));
                break;
        }
    }
    return new TypeEntry(kind, type.Identifier.Text, baseList, summary, members);
}

// 签名重建：去掉 body / expression body / 特性与注释，只留声明头和分号。
static string SignatureOf(SyntaxNode node)
{
    var header = node switch
    {
        MethodDeclarationSyntax m => m.WithBody(null).WithExpressionBody(null).WithSemicolonToken(default)
            .WithAttributeLists(default).WithLeadingTrivia().WithTrailingTrivia(),
        PropertyDeclarationSyntax p => p.WithAccessorList(null).WithExpressionBody(null).WithInitializer(null).WithSemicolonToken(default)
            .WithAttributeLists(default).WithLeadingTrivia().WithTrailingTrivia(),
        ConstructorDeclarationSyntax c => c.WithBody(null).WithExpressionBody(null).WithSemicolonToken(default)
            .WithAttributeLists(default).WithLeadingTrivia().WithTrailingTrivia(),
        EventDeclarationSyntax e => e.WithAccessorList(null).WithSemicolonToken(default)
            .WithAttributeLists(default).WithLeadingTrivia().WithTrailingTrivia(),
        _ => node
    };
    var text = header.ToString();
    text = Regex.Replace(text, @"\s+", " ").Trim();
    text = Regex.Replace(text, @"\(\s+", "(");
    text = Regex.Replace(text, @"\s+\)", ")");
    text = Regex.Replace(text, @",\s*$", "");
    text = text.TrimEnd(';').Trim();
    return text;
}

// 取 /// <summary> 的正文，合并多行。
static string GetSummary(SyntaxNode node)
{
    var trivia = node.GetLeadingTrivia()
        .Select(t => t.GetStructure())
        .OfType<DocumentationCommentTriviaSyntax>()
        .FirstOrDefault();
    if (trivia is null) return "";
    var summary = trivia.Content.OfType<XmlElementSyntax>()
        .FirstOrDefault(e => e.StartTag.Name.ToString() == "summary");
    if (summary is null) return "";
    var raw = string.Concat(summary.Content.Select(c => c.ToString()));
    raw = Regex.Replace(raw, @"\s*///\s?", " ");
    raw = raw.Replace("<summary>", "").Replace("</summary>", "");
    // 去 XML 行内标签：<see cref="X">Y</see> → Y；<see cref="X"/> / <c>X</c> → X
    raw = Regex.Replace(raw, @"<see cref=""[^""]*"">([^<]*)</see>", "$1");
    raw = Regex.Replace(raw, @"<see cref=""([^""]*)""\s*/>", "$1");
    raw = Regex.Replace(raw, @"</?(c|para|remarks|paramref|inheritdoc|exception|returns|value|list|item|description|term)\b[^>]*>", " ");
    raw = Regex.Replace(raw, @"\s+", " ");
    return raw.Trim();
}

record MemberEntry(string Signature, string Kind, string? Summary);
record TypeEntry(string Kind, string Name, string Base, string? Summary, List<MemberEntry> Members);
