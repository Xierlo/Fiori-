# Fiori 客户端（SAP Explorer）

一款基于 **.NET 8.0 WPF** 的 SAP Fiori 开发辅助工具，帮助开发者在桌面端浏览 SAP 系统中的 Fiori 应用、OData 服务，并支持查看与编辑 ABAP 源码。

## ✨ 功能特性

- **多环境连接**：通过 ADT (ABAP Development Tools) 协议连接 SAP 系统，支持配置多个环境（开发 / 测试 / 生产），凭据使用 Windows DPAPI 加密存储
- **Fiori 应用浏览**：加载 SAP 系统中的 Fiori 应用列表，支持关键字搜索、查看应用文件树与源码内容（内置 ABAP/JavaScript/HTML/CSS/XML/JSON 语法高亮）
- **OData 服务管理**：浏览 OData 服务、查看 Metadata XML、查看实体（Entity）集合及对应的 ABAP 实现类源码
- **代码编辑体验**：基于 AvalonEdit 的编辑器，支持代码折叠、语法高亮（含暗色主题）、本地保存
- **外观自定义**：可设置自定义背景图片、背景/面板/代码块透明度、面板模糊（Acrylic 风格）、文字颜色，并支持根据背景亮度**自动反色**；所有设置实时预览并持久化
- **随包背景图**：内置默认背景图（`Assets\Backgrounds\default-background.png`），配置中使用相对路径即可随应用分发，克隆仓库即可开箱即用
- **深色/浅色主题**：支持 Dark / Light / GreenLight 主题切换

## 🛠 技术栈

| 技术 | 说明 |
| --- | --- |
| .NET 8.0 / WPF | 应用框架 |
| WPF-UI 3.0.5 | Fluent 风格 UI 控件库 |
| CommunityToolkit.Mvvm | MVVM 框架 |
| AvalonEdit 6.3 | 代码编辑器 |
| Microsoft.Extensions.Hosting | 依赖注入与托管 |
| System.Security.Cryptography.ProtectedData | 凭据加密存储 |

## 📁 项目结构

```
SapExplorer/
├── Assets/Backgrounds/    # 随应用打包的背景图素材
├── Controls/              # 自定义控件（CodeViewer）
├── Highlighting/          # 语法高亮定义（*.xshd）
├── Models/                # 数据模型（SapSystem / FioriApp / ODataService 等）
├── Services/              # 业务服务（ADT 连接 / 凭据 / 缓存 / 预览 / 外观设置）
├── Styles/                # 全局样式资源
├── ViewModels/            # MVVM 视图模型
├── Views/                 # 页面与对话框（登录 / 系统配置 / 外观设置）
└── appsettings.json       # SAP 系统连接配置
```

## 🚀 构建与运行

环境要求：Windows 10/11、.NET 8.0 SDK

```bash
# 还原并构建
dotnet restore
dotnet build

# 运行
dotnet run --project SapExplorer
```

发布单文件可执行程序（含背景图素材）：

```bash
dotnet publish SapExplorer -c Release -r win-x64 --self-contained
```

## ⚙️ 配置说明

### SAP 系统连接（`SapExplorer/appsettings.json`）

```json
{
  "SapSystems": [
    {
      "Id": "DEV",
      "Name": "DEV - 开发系统",
      "Url": "https://your-sap-host.example.com:44300",
      "Client": "000",
      "Language": "ZH"
    }
  ]
}
```

> 仓库中为示例配置，请替换为实际 SAP 系统地址与客户端号。

### 外观设置（`data/appearance_settings.json`，首次运行自动生成）

```json
{
  "backgroundImagePath": "Assets\\Backgrounds\\default-background.png",
  "backgroundColor": "#F0F7F0",
  "backgroundOpacity": 1,
  "panelOpacity": 0.72,
  "codeBlockOpacity": 0.74,
  "autoInvertTextColor": false,
  "panelBackgroundBlur": false
}
```

- 背景图路径支持**绝对路径**与**相对路径**；相对路径优先在应用目录下的 `Assets\Backgrounds` 中查找，随包分发时无需修改配置
- 也可以在该设置界面直接选择任意本地图片作为背景

## 📜 使用流程

1. 启动应用，在系统配置中维护 SAP 系统连接信息
2. 选择环境并登录（凭据可选记住，加密保存）
3. 在 **Fiori 应用** 页加载应用列表，查看源码
4. 在 **OData 服务** 页浏览服务元数据与实体实现
5. 在 **外观设置** 中自定义背景图与透明度，实时预览

## 🔒 安全说明

- 用户凭据通过 Windows DPAPI（`ProtectedData`）加密存储，不会明文落盘
- 仓库 `.gitignore` 已排除 `publish/`、`data/`、`credentials.json` 等运行产物，避免敏感信息泄露

## 📄 许可

本项目仅供学习与内部开发使用，未经授权请勿用于商业用途。
