// 第三方引擎臂的站点脚手架（配置/模板/package.json）。
// 这些引擎只用于性能对比，与 Flint 无关：站点目录不随源码入库，由 harness 在
// --bootstrap 或运行前写出；依赖包由 npm/pip/gem 临时安装。
using System.Text;

static class Scaffold
{
    static readonly Dictionary<string, Dictionary<string, string>> Arms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hugo"] = new()
        {
            ["hugo.toml"] = """
            baseURL = "http://localhost:1313/"
            title = "SSG Bench"
            # 最小产物口径：其余各臂默认不产分类/RSS/sitemap，保留这些属于单侧额外工作。
            disableKinds = ["taxonomy", "term", "RSS", "sitemap", "robotsTXT"]
            """ + "\n",
            ["layouts/_default/single.html"] = """
            <article><h1>{{ .Title }}</h1>{{ .Content }}</article>
            """ + "\n",
            ["layouts/index.html"] = """
            <h1>Home</h1><ul>{{ range .Site.RegularPages }}<li>{{ .Title }}</li>{{ end }}</ul>
            """ + "\n",
        },
        ["zola"] = new()
        {
            ["config.toml"] = """
            base_url = "http://localhost:1313/"
            title = "SSG Bench"
            """ + "\n",
            ["content/blog/_index.md"] = """
            +++
            render = true
            +++
            """,
            ["templates/index.html"] = """
            {% set blog = get_section(path="blog/_index.md") %}<h1>Home</h1><ul>{% for p in blog.pages %}<li>{{ p.title }}</li>{% endfor %}</ul>
            """ + "\n",
            ["templates/page.html"] = """
            <article><h1>{{ page.title }}</h1>{{ page.content | safe }}</article>
            """ + "\n",
        },
        ["astro"] = new()
        {
            ["astro.config.mjs"] = """
            import { defineConfig } from 'astro/config';

            export default defineConfig({
              // 官方构建并发旋钮（默认 1）：万页纯 CPU 渲染，串行是主要瓶颈。
              build: { concurrency: 8 },
            });
            """,
            ["package.json"] = """
            {
              "name": "ssg-matrix-astro",
              "private": true,
              "type": "module",
              "dependencies": {
                "astro": "7.4.13"
              }
            }
            """ + "\n",
            ["src/layouts/post.astro"] = """
            ---
            const { frontmatter } = Astro.props;
            ---
            <article><h1>{frontmatter.title}</h1><slot /></article>
            """ + "\n",
            ["src/pages/index.astro"] = """
            ---
            const posts = Object.entries(import.meta.glob('./posts/*.md', { eager: true }));
            ---
            <h1>Home</h1><ul>{posts.map(([, p]) => <li>{p.frontmatter.title}</li>)}</ul>
            """ + "\n",
        },
        ["eleventy"] = new()
        {
            ["eleventy.config.js"] = """
            module.exports = function (eleventyConfig) {
              // 语料不含 tag，索引页用的 collections.posts 需要显式定义，否则首页为空
              eleventyConfig.addCollection("posts", (api) => api.getFilteredByGlob("src/posts/*.md"));

              return {
                dir: { input: "src", output: "_site", includes: "_includes" },
              };
            };
            """,
            ["package.json"] = """
            {
              "name": "ssg-matrix-eleventy",
              "private": true,
              "type": "commonjs",
              "dependencies": {
                "@11ty/eleventy": "3.1.8"
              }
            }
            """ + "\n",
            ["src/_includes/post.njk"] = """
            <article><h1>{{ title }}</h1>{{ content | safe }}</article>
            """ + "\n",
            ["src/index.njk"] = """
            <h1>Home</h1><ul>{% for p in collections.posts %}<li>{{ p.data.title }}</li>{% endfor %}</ul>
            """ + "\n",
        },
        ["gatsby"] = new()
        {
            ["gatsby-config.js"] = """
            module.exports = {
              siteMetadata: { title: 'SSG Bench' },
              plugins: [
                { resolve: 'gatsby-source-filesystem', options: { path: `${__dirname}/content` } },
                'gatsby-transformer-remark',
              ],
            };
            """ + "\n",
            ["gatsby-node.js"] = """
            const path = require('path');

            exports.createPages = async ({ graphql, actions }) => {
              const { createPage } = actions;
              const result = await graphql(`
                {
                  allMarkdownRemark {
                    nodes {
                      id
                    }
                  }
                }
              `);
              if (result.errors) throw result.errors;
              result.data.allMarkdownRemark.nodes.forEach((node, idx) => {
                createPage({
                  path: `/post-${idx}/`,
                  component: path.resolve('./src/templates/post.js'),
                  context: { id: node.id },
                });
              });
            };
            """ + "\n",
            ["package.json"] = """
            {
              "name": "ssg-matrix-gatsby",
              "private": true,
              "type": "commonjs",
              "dependencies": {
                "gatsby": "5.16.1",
                "gatsby-source-filesystem": "5.16.0",
                "gatsby-transformer-remark": "6.16.0",
                "react": "18.3.1",
                "react-dom": "18.3.1"
              }
            }
            """ + "\n",
            ["src/pages/index.js"] = """
            import React from 'react';
            import { graphql } from 'gatsby';

            export default function Home({ data }) {
              return (
                <div>
                  <h1>Home</h1>
                  <ul>
                    {data.allMarkdownRemark.nodes.map((n, i) => (
                      <li key={i}>{n.frontmatter.title}</li>
                    ))}
                  </ul>
                </div>
              );
            }

            export const query = graphql`
              {
                allMarkdownRemark {
                  nodes {
                    frontmatter {
                      title
                    }
                  }
                }
              }
            `;
            """ + "\n",
            ["src/templates/post.js"] = """
            import React from 'react';
            import { graphql } from 'gatsby';

            export default function Post({ data }) {
              const p = data.markdownRemark;
              return (
                <article>
                  <h1>{p.frontmatter.title}</h1>
                  <div dangerouslySetInnerHTML={{ __html: p.html }} />
                </article>
              );
            }

            export const query = graphql`
              query ($id: String!) {
                markdownRemark(id: { eq: $id }) {
                  frontmatter {
                    title
                  }
                  html
                }
              }
            `;
            """ + "\n",
        },
        ["hexo"] = new()
        {
            ["_config.yml"] = """
            title: SSG Bench
            theme: minimal
            index_generator:
              path: ''
              per_page: 0
              order_by: -date
            """ + "\n",
            ["package.json"] = """
            {
              "name": "ssg-matrix-hexo",
              "private": true,
              "type": "commonjs",
              "dependencies": {
                "hexo": "8.1.2",
                "hexo-generator-index": "4.0.0",
                "hexo-renderer-ejs": "2.0.0",
                "hexo-renderer-marked": "7.0.1"
              }
            }
            """ + "\n",
            ["run-hexo.js"] = """
            // Hexo 构建启动器：API 直调（hexo-cli 的本地命令装载在本环境异常，API 等价且少一层壳）
            const Hexo = require('hexo');
            const h = new Hexo(process.cwd(), { silent: true });
            h.env.init = true;
            h.init()
              .then(() => h.call('generate', {}))
              .then(() => process.exit(0))
              .catch(e => { console.error('ERR', e.message); process.exit(1); });
            """ + "\n",
            ["themes/minimal/layout/index.ejs"] = """
            <h1>Home</h1><ul><% site.posts.each(function(p){ %><li><%= p.title %></li><% }) %></ul>
            """ + "\n",
            ["themes/minimal/layout/layout.ejs"] = """
            <%- body %>
            """ + "\n",
            ["themes/minimal/layout/post.ejs"] = """
            <article><h1><%= page.title %></h1><%- page.content %></article>
            """ + "\n",
        },
        ["jekyll"] = new()
        {
            ["_config.yml"] = """
            title: SSG Bench
            collections:
              docs:
                output: true
            """ + "\n",
            ["_layouts/default.html"] = """
            <article><h1>{{ page.title }}</h1>{{ content }}</article>
            """ + "\n",
            ["index.html"] = """
            ---
            ---
            <h1>Home</h1><ul>{% for p in site.docs %}<li>{{ p.title }}</li>{% endfor %}</ul>
            """ + "\n",
        },
        ["mkdocs"] = new()
        {
            ["docs/index.md"] = """
            # Home
            """,
            ["mkdocs.yml"] = """
            site_name: SSG Bench
            site_url: http://localhost:1313/
            # 导航裁剪版：nav 只列首页，其余 1 万页仍全部渲染，但不进入每页侧栏。
            # 不配置 nav 时 MkDocs 会把整棵文件树导航渲染进每一页，万页单页约 1.65MB。
            nav:
              - Home: index.md
            # 关闭默认搜索插件：其余引擎默认不建搜索索引，保留搜索属单侧惩罚。
            # 万页搜索索引会对全部页面分词并写出 search_index.json。
            plugins: []
            """ + "\n",
        },
        ["vitepress"] = new()
        {
            [".vitepress/config.js"] = """
            import { defineConfig } from 'vitepress';

            // VitePress 的 .vitepress 必须位于项目根（本目录），srcDir 指向 docs/
            // 之前把 config 放在 docs/.vitepress 下，结果 config 未被读取、产物也落在根下
            export default defineConfig({
              title: 'SSG Bench',
              description: 'bench',
              srcDir: 'docs',
              // 体积治理（生产合理）：把站点级路由哈希表合并成单个 chunk，并去掉每页预加载链接。
              // minify 保持默认开启（生产压缩），2026-11-19 起「minify off 换速度」的调优已移除。
              metaChunk: true,
              shouldPreload: false,
            });
            """,
            ["docs/.vitepress/posts.data.js"] = """
            import { createContentLoader } from 'vitepress';

            export default createContentLoader('posts/*.md');
            """ + "\n",
            ["docs/index.md"] = """
            ---
            title: Home
            ---

            <script setup>
            import { data } from './.vitepress/posts.data.js';
            </script>

            <h1>Home</h1>
            <ul>
              <li v-for="p in data" :key="p.url">{{ p.frontmatter.title }}</li>
            </ul>
            """ + "\n",
            ["package.json"] = """
            {
              "name": "ssg-matrix-vitepress",
              "private": true,
              "type": "module",
              "dependencies": {
                "vitepress": "1.6.4"
              }
            }
            """ + "\n",
        },
    };

    // 写出缺失或与内嵌模板不一致的脚手架文件；已一致的不重写（比较前统一换行符）
    public static void Ensure(string root, HashSet<string>? only)
    {
        var written = 0;
        foreach (var (arm, files) in Arms)
        {
            if (only is not null && !only.Contains(arm)) continue;
            foreach (var (rel, content) in files)
            {
                var path = Path.Combine(root, arm, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && Normalize(File.ReadAllText(path)) == content) continue;
                File.WriteAllText(path, content, new UTF8Encoding(false));
                written++;
            }
        }
        if (written > 0) Console.WriteLine($"脚手架：写入 {written} 个文件（9 个第三方引擎臂，不入库）");
    }

    static string Normalize(string text) => text.Replace("\r\n", "\n");
}
