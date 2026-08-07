using System.Windows;
using SapExplorer.Models;

namespace SapExplorer.Views.Dialogs;

/// <summary>
/// SAP 系统登录对话框
/// </summary>
public partial class LoginDialog : Window
{
    private readonly SapSystem _system;

    /// <summary>
    /// 用户输入的用户名
    /// </summary>
    public string Username => UsernameTextBox.Text;

    /// <summary>
    /// 用户输入的密码
    /// </summary>
    public string Password => PasswordBox.Password;

    /// <summary>
    /// 是否记住密码
    /// </summary>
    public bool RememberPassword => RememberPasswordCheckBox.IsChecked == true;

    /// <summary>
    /// 创建登录对话框，可传入已保存的凭据进行预填充
    /// </summary>
    /// <param name="system">目标 SAP 系统</param>
    /// <param name="savedUsername">已保存的用户名（可为空）</param>
    /// <param name="savedPassword">已保存的密码（可为空）</param>
    /// <param name="savedRemember">上次是否勾选了记住密码</param>
    public LoginDialog(SapSystem system, string savedUsername = "", string savedPassword = "", bool savedRemember = false)
    {
        _system = system;
        InitializeComponent();

        SystemInfoText.Text = $"{system.Name} ({system.Url})";
        ClientTextBox.Text = system.Client;

        // 自动填充已保存的凭据
        if (!string.IsNullOrEmpty(savedUsername))
        {
            UsernameTextBox.Text = savedUsername;
        }

        if (!string.IsNullOrEmpty(savedPassword))
        {
            PasswordBox.Password = savedPassword;
        }

        RememberPasswordCheckBox.IsChecked = savedRemember;

        // 如果有保存的用户名，焦点到密码框；否则焦点到用户名
        if (!string.IsNullOrEmpty(savedUsername))
        {
            PasswordBox.Focus();
        }
        else
        {
            UsernameTextBox.Focus();
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UsernameTextBox.Text))
        {
            ErrorText.Text = "请输入用户名";
            ErrorText.Visibility = Visibility.Visible;
            UsernameTextBox.Focus();
            return;
        }

        if (string.IsNullOrEmpty(PasswordBox.Password))
        {
            ErrorText.Text = "请输入密码";
            ErrorText.Visibility = Visibility.Visible;
            PasswordBox.Focus();
            return;
        }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
