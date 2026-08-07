using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SapExplorer.Models;
using SapExplorer.ViewModels;

namespace SapExplorer.Views.Pages;

/// <summary>
/// Fiori 应用浏览页面
/// </summary>
public partial class FioriAppsPage : UserControl
{
    public FioriAppsPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// TreeView 节点选中事件 - 更新 ViewModel 中的 SelectedFile，并对未加载目录触发展开
    /// </summary>
    private void TreeViewItem_Selected(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: AppFile file } && DataContext is FioriAppsViewModel vm)
        {
            vm.SelectedFile = file;
            if (file.IsDirectory && !file.IsLoaded)
            {
                _ = vm.ExpandFolderAsync(file);
            }
        }
    }

    /// <summary>
    /// TreeView 节点展开事件 - 触发目录懒加载
    /// </summary>
    private void TreeViewItem_Expanded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: AppFile folder } && DataContext is FioriAppsViewModel vm)
        {
            _ = vm.ExpandFolderAsync(folder);
        }
    }

    /// <summary>
    /// 搜索框文本变化事件 - 确保筛选可靠触发
    /// 作为 WPF UI TextBox PropertyChanged 绑定的兜底机制
    /// </summary>
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox textBox && DataContext is FioriAppsViewModel vm)
        {
            // 仅当 ViewModel 的 SearchText 与实际文本不一致时才触发
            // 避免与 PropertyChanged 绑定重复触发
            if (vm.SearchText != textBox.Text)
            {
                vm.SearchText = textBox.Text;
            }
        }
    }

    /// <summary>
    /// 双击应用列表项 - 导航到编辑器页面
    /// </summary>
    private void ListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is FioriAppsViewModel vm && vm.SelectedApp is not null)
        {
            var mainVm = (MainViewModel)((MainWindow)Application.Current.MainWindow).DataContext;
            mainVm.NavigateToEditorCommand.Execute(vm.SelectedApp);
        }
    }
}
