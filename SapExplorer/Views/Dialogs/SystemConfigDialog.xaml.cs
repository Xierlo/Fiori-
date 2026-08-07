using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SapExplorer.Models;

namespace SapExplorer.Views.Dialogs;

/// <summary>
/// SAP 系统配置对话框：管理 appsettings.json 中的系统列表
/// </summary>
public partial class SystemConfigDialog : Window
{
    private ObservableCollection<SapSystem> _systems = [];
    private bool _isUpdatingSelection;

    public SystemConfigDialog(IEnumerable<SapSystem> systems)
    {
        InitializeComponent();

        _systems = new ObservableCollection<SapSystem>(systems);
        SystemsListBox.ItemsSource = _systems;

        if (_systems.Count > 0)
        {
            SystemsListBox.SelectedIndex = 0;
        }
        else
        {
            SetFormEnabled(false);
        }
    }

    /// <summary>
    /// 列表选中项变化时，将选中系统数据加载到右侧表单
    /// </summary>
    private void SystemsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingSelection) return;

        var system = SystemsListBox.SelectedItem as SapSystem;
        if (system is null)
        {
            ClearForm();
            SetFormEnabled(false);
            return;
        }

        _isUpdatingSelection = true;
        try
        {
            IdTextBox.Text = system.Id;
            NameTextBox.Text = system.Name;
            UrlTextBox.Text = system.Url;
            ClientTextBox.Text = system.Client;
            LanguageTextBox.Text = system.Language;
            SetFormEnabled(true);
            StatusTextBlock.Text = string.Empty;
        }
        finally
        {
            _isUpdatingSelection = false;
        }
    }

    /// <summary>
    /// 表单文本变化时同步回当前选中的系统对象
    /// </summary>
    private void FormTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSelection) return;

        var system = SystemsListBox.SelectedItem as SapSystem;
        if (system is null) return;

        system.Id = IdTextBox.Text;
        system.Name = NameTextBox.Text;
        system.Url = UrlTextBox.Text;
        system.Client = ClientTextBox.Text;
        system.Language = LanguageTextBox.Text;

        // 刷新列表显示（Id / Name 可能已变化）
        SystemsListBox.Items.Refresh();
    }

    /// <summary>
    /// 添加新系统
    /// </summary>
    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var newSystem = new SapSystem
        {
            Id = "NEW",
            Name = "新系统",
            Url = "",
            Client = "",
            Language = "ZH"
        };

        _systems.Add(newSystem);
        SystemsListBox.SelectedItem = newSystem;
        IdTextBox.Focus();
        IdTextBox.SelectAll();
    }

    /// <summary>
    /// 删除选中系统
    /// </summary>
    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var system = SystemsListBox.SelectedItem as SapSystem;
        if (system is null) return;

        var result = MessageBox.Show(
            $"确定要删除系统 \"{system.Name}\" 吗？",
            "删除确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        var index = _systems.IndexOf(system);
        _systems.Remove(system);

        if (_systems.Count > 0)
        {
            SystemsListBox.SelectedIndex = Math.Min(index, _systems.Count - 1);
        }
        else
        {
            ClearForm();
            SetFormEnabled(false);
        }
    }

    /// <summary>
    /// 测试当前选中系统的连接可达性
    /// </summary>
    private async void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        var system = SystemsListBox.SelectedItem as SapSystem;
        if (system is null)
        {
            ShowStatus("请先选择一个有效的系统", false);
            return;
        }

        if (!ValidateSystem(system, out var error))
        {
            ShowStatus(error ?? "系统配置无效", false);
            return;
        }

        SetButtonsEnabled(false);
        ShowStatus("正在测试连接...", false);

        try
        {
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
                UseProxy = false
            };

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            var url = $"{system.Url.TrimEnd('/')}/sap/bc/adt/discovery?sap-client={system.Client}&sap-language={system.Language}";
            var response = await client.GetAsync(url);

            if (response.StatusCode == System.Net.HttpStatusCode.OK ||
                response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                ShowStatus($"连接成功：{response.StatusCode}", true);
            }
            else
            {
                ShowStatus($"连接异常：{(int)response.StatusCode} {response.StatusCode}", false);
            }
        }
        catch (TaskCanceledException)
        {
            ShowStatus("连接超时，请检查网络或服务器地址", false);
        }
        catch (Exception ex)
        {
            ShowStatus($"连接失败：{ex.Message}", false);
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    /// <summary>
    /// 保存配置到 appsettings.json 并关闭对话框
    /// </summary>
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        foreach (var system in _systems)
        {
            if (!ValidateSystem(system, out var error))
            {
                SystemsListBox.SelectedItem = system;
                ShowStatus(error ?? "系统配置无效", false);
                return;
            }
        }

        try
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            var config = new AppConfiguration { SapSystems = _systems.ToList() };
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(path, json);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus($"保存失败：{ex.Message}", false);
        }
    }

    /// <summary>
    /// 取消并关闭对话框
    /// </summary>
    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    /// <summary>
    /// 校验单个系统配置是否完整
    /// </summary>
    private static bool ValidateSystem(SapSystem system, out string? error)
    {
        if (string.IsNullOrWhiteSpace(system.Id))
        {
            error = "系统 ID 不能为空";
            return false;
        }

        if (string.IsNullOrWhiteSpace(system.Name))
        {
            error = "显示名称不能为空";
            return false;
        }

        if (string.IsNullOrWhiteSpace(system.Url) || !Uri.TryCreate(system.Url, UriKind.Absolute, out _))
        {
            error = "服务器 URL 格式不正确";
            return false;
        }

        if (string.IsNullOrWhiteSpace(system.Client))
        {
            error = "客户端号不能为空";
            return false;
        }

        if (string.IsNullOrWhiteSpace(system.Language))
        {
            error = "语言不能为空";
            return false;
        }

        error = null;
        return true;
    }

    private void ClearForm()
    {
        _isUpdatingSelection = true;
        try
        {
            IdTextBox.Clear();
            NameTextBox.Clear();
            UrlTextBox.Clear();
            ClientTextBox.Clear();
            LanguageTextBox.Clear();
        }
        finally
        {
            _isUpdatingSelection = false;
        }
    }

    private void SetFormEnabled(bool enabled)
    {
        IdTextBox.IsEnabled = enabled;
        NameTextBox.IsEnabled = enabled;
        UrlTextBox.IsEnabled = enabled;
        ClientTextBox.IsEnabled = enabled;
        LanguageTextBox.IsEnabled = enabled;
        TestButton.IsEnabled = enabled;
    }

    private void SetButtonsEnabled(bool enabled)
    {
        AddButton.IsEnabled = enabled;
        DeleteButton.IsEnabled = enabled;
        TestButton.IsEnabled = enabled;
        // 保存/取消始终可用，避免测试时无法退出
    }

    private void ShowStatus(string message, bool success)
    {
        StatusTextBlock.Text = message;
        StatusTextBlock.Foreground = success
            ? Application.Current.Resources["SuccessColor"] as System.Windows.Media.Brush
            : Application.Current.Resources["ErrorColor"] as System.Windows.Media.Brush;
    }
}
