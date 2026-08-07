using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SapExplorer.Models;

/// <summary>
/// UI5 应用文件 / 目录节点模型
/// </summary>
public class AppFile : ObservableObject
{
    private bool _isExpanded;

    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long FileSize { get; set; }
    public ObservableCollection<AppFile> Children { get; set; } = [];

    /// <summary>
    /// 标识该目录节点的子项是否已从服务器加载
    /// </summary>
    public bool IsLoaded { get; set; }

    /// <summary>
    /// 控制 TreeView 节点的展开/折叠状态
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>
    /// 用于 TreeView 显示的图标文本
    /// </summary>
    public string Icon => IsDirectory ? "📁" : "📄";
}
