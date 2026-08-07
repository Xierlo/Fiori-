using System.IO;
using System.Text.Json;
using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// 工作区状态持久化服务 - 保存/恢复应用关闭时的工作区状态
/// 状态文件路径：<exe-dir>\data\workspace_state.json（与缓存同目录）
/// </summary>
public class WorkspaceStateService
{
    /// <summary>
    /// 状态文件目录，与 LocalCacheService 的缓存根路径一致
    /// 使用 EXE 所在目录下的 data 子文件夹，支持自包含单文件发布
    /// </summary>
    private static readonly string StateDirectory = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "data");

    /// <summary>
    /// 状态文件完整路径
    /// </summary>
    private static readonly string StateFilePath = Path.Combine(StateDirectory, "workspace_state.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    /// <summary>
    /// 内存中的当前状态（启动时从文件加载，运行期间持续更新）
    /// </summary>
    public WorkspaceState? CurrentState { get; private set; }

    public WorkspaceStateService()
    {
        Directory.CreateDirectory(StateDirectory);
    }

    /// <summary>
    /// 从磁盘加载工作区状态
    /// </summary>
    public WorkspaceState? LoadState()
    {
        try
        {
            if (!File.Exists(StateFilePath))
                return null;

            var json = File.ReadAllText(StateFilePath);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            CurrentState = JsonSerializer.Deserialize<WorkspaceState>(json, JsonOpts);
            return CurrentState;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WorkspaceStateService] 加载状态失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 保存完整的工作区状态到磁盘
    /// </summary>
    public void SaveState(WorkspaceState state)
    {
        CurrentState = state;
        Persist();
    }

    /// <summary>
    /// 增量更新工作区状态并持久化到磁盘
    /// 用于运行期间（切换应用/文件时）实时保存，防止意外崩溃丢失
    /// </summary>
    public void UpdateState(Action<WorkspaceState> updateAction)
    {
        CurrentState ??= new WorkspaceState();
        updateAction(CurrentState);
        Persist();
    }

    /// <summary>
    /// 将当前内存状态写入磁盘文件
    /// </summary>
    private void Persist()
    {
        try
        {
            if (CurrentState == null)
                return;

            var json = JsonSerializer.Serialize(CurrentState, JsonOpts);
            File.WriteAllText(StateFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WorkspaceStateService] 保存状态失败: {ex.Message}");
        }
    }
}
