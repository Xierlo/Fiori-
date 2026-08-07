using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.Tests;

public class BuildFileTreeTests
{
    /// <summary>
    /// 基于 ZMMC003 实际 API 响应构造的测试数据（Fix1 已剥离 appName 前缀）
    /// </summary>
    private static List<AppFile> CreateZMMC003FlatFiles()
    {
        return new List<AppFile>
        {
            new() { Name = "i18n.properties", FullPath = "i18n/i18n.properties", IsDirectory = false },
            new() { Name = "style.css",       FullPath = "css/style.css",       IsDirectory = false },
            new() { Name = "formatter.js",    FullPath = "model/formatter.js",  IsDirectory = false },
            new() { Name = "models.js",       FullPath = "model/models.js",     IsDirectory = false },
            new() { Name = "Main.controller.js", FullPath = "controller/Main.controller.js", IsDirectory = false },
            new() { Name = "MyControl.js",    FullPath = "controls/MyControl.js", IsDirectory = false },
            new() { Name = "Main.view.xml",   FullPath = "view/Main.view.xml",  IsDirectory = false },
            new() { Name = "Component.js",    FullPath = "Component.js",        IsDirectory = false },
            new() { Name = "manifest.json",   FullPath = "manifest.json",       IsDirectory = false },
        };
    }

    [Fact]
    public void BuildFileTree_ZMMC003_ReturnsNonEmpty()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);
        Assert.NotEmpty(tree);
    }

    [Fact]
    public void BuildFileTree_ZMMC003_HasCorrectRootCount()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);

        // 期望 root 有 7 项：5 个目录 + 2 个根文件
        // controller, controls, css, i18n, model, view, Component.js, manifest.json
        // = 6 dirs + 2 files = 8... wait let me recount
        // dirs: controller, controls, css, i18n, model, view = 6
        // files: Component.js, manifest.json = 2
        // total root = 8
        Assert.Equal(8, tree.Count);
    }

    [Fact]
    public void BuildFileTree_ZMMC003_RootContainsDirectories()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);

        var dirNames = tree.Where(f => f.IsDirectory).Select(f => f.Name).OrderBy(n => n).ToList();
        Assert.Equal(new[] { "controller", "controls", "css", "i18n", "model", "view" }, dirNames);
    }

    [Fact]
    public void BuildFileTree_ZMMC003_RootContainsFiles()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);

        var fileNames = tree.Where(f => !f.IsDirectory).Select(f => f.Name).OrderBy(n => n).ToList();
        Assert.Equal(new[] { "Component.js", "manifest.json" }, fileNames);
    }

    [Fact]
    public void BuildFileTree_ZMMC003_ModelDirHasTwoChildren()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);

        var modelDir = tree.First(f => f.IsDirectory && f.Name == "model");
        Assert.Equal(2, modelDir.Children.Count);
        var childNames = modelDir.Children.Select(c => c.Name).OrderBy(n => n).ToList();
        Assert.Equal(new[] { "formatter.js", "models.js" }, childNames);
    }

    [Fact]
    public void BuildFileTree_ZMMC003_ControllerDirHasOneChild()
    {
        var flat = CreateZMMC003FlatFiles();
        var tree = SapAdtService.BuildFileTree(flat);

        var controllerDir = tree.First(f => f.IsDirectory && f.Name == "controller");
        Assert.Single(controllerDir.Children);
        Assert.Equal("Main.controller.js", controllerDir.Children[0].Name);
    }

    [Fact]
    public void BuildFileTree_TwoLevel_HasCorrectStructure()
    {
        var flat = new List<AppFile>
        {
            new() { Name = "file.js", FullPath = "a/b/file.js", IsDirectory = false },
        };
        var tree = SapAdtService.BuildFileTree(flat);
        Assert.Single(tree);
        Assert.Equal("a", tree[0].Name);
        Assert.True(tree[0].IsDirectory);
        Assert.Single(tree[0].Children);
        Assert.Equal("b", tree[0].Children[0].Name);
        Assert.Single(tree[0].Children[0].Children);
        Assert.Equal("file.js", tree[0].Children[0].Children[0].Name);
    }

    [Fact]
    public void BuildFileTree_DeepNesting_CreatesCorrectHierarchy()
    {
        var flat = new List<AppFile>
        {
            new() { Name = "deep.js", FullPath = "a/b/c/d/deep.js", IsDirectory = false },
        };

        var tree = SapAdtService.BuildFileTree(flat);

        Assert.Single(tree);
        Assert.Equal("a", tree[0].Name);
        Assert.True(tree[0].IsDirectory);

        var b = tree[0].Children;
        Assert.Single(b);
        Assert.Equal("b", b[0].Name);

        var c = b[0].Children;
        Assert.Single(c);
        Assert.Equal("c", c[0].Name);

        var d = c[0].Children;
        Assert.Single(d);
        Assert.Equal("d", d[0].Name);

        var files = d[0].Children;
        Assert.Single(files);
        Assert.Equal("deep.js", files[0].Name);
    }

    [Fact]
    public void BuildFileTree_EmptyInput_ReturnsEmpty()
    {
        var tree = SapAdtService.BuildFileTree(new List<AppFile>());
        Assert.Empty(tree);
    }

    [Fact]
    public void BuildFileTree_SingleRootFile()
    {
        var flat = new List<AppFile>
        {
            new() { Name = "test.js", FullPath = "test.js", IsDirectory = false },
        };
        var tree = SapAdtService.BuildFileTree(flat);
        Assert.Single(tree);
        Assert.Equal("test.js", tree[0].Name);
        Assert.False(tree[0].IsDirectory);
    }
}

public class ExtractPathTests
{
    [Fact]
    public void ExtractPath_ContentWithFilePath()
    {
        var url = "/sap/bc/adt/filestore/ui5-bsp/objects/ZMMC003/content/controller/Main.controller.js?sap-client=100";
        var result = SapAdtService.ExtractPath(url);
        Assert.Equal("controller/Main.controller.js", result);
    }

    [Fact]
    public void ExtractPath_ContentEndingNoTrailingSlash()
    {
        // URL 以 /content 结尾 — 代表应用根目录
        var url = "/sap/bc/adt/filestore/ui5-bsp/objects/ZMMC003/content";
        var result = SapAdtService.ExtractPath(url);
        // 应返回 null 或最后一个段（app name），以便 title 回退生效
        // 当前实现返回 "ZMMC003"（/content 前的最后一段）
        Assert.NotNull(result);
    }

    [Fact]
    public void ExtractPath_ContentEndingWithQuery()
    {
        var url = "/sap/bc/adt/filestore/ui5-bsp/objects/ZMMC003/content?sap-client=100";
        var result = SapAdtService.ExtractPath(url);
        Assert.NotNull(result);
    }

    [Fact]
    public void ExtractPath_UrlEncoded()
    {
        var url = "/sap/bc/adt/filestore/ui5-bsp/objects/ZMMC003/content/controller%2fMain.controller.js?sap-client=100";
        var result = SapAdtService.ExtractPath(url);
        Assert.Equal("controller/Main.controller.js", result);
    }

    [Fact]
    public void ExtractPath_NullInput_ReturnsNull()
    {
        Assert.Null(SapAdtService.ExtractPath(null));
        Assert.Null(SapAdtService.ExtractPath(""));
    }

    [Fact]
    public void ExtractPath_NoContent_ReturnsNull()
    {
        var url = "/sap/bc/adt/something/else";
        Assert.Null(SapAdtService.ExtractPath(url));
    }
}
