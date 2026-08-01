using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace RareDropPatcher;

public partial class MainWindow : Window
{
    private static readonly Brush NeutralBrush = new SolidColorBrush(Color.FromRgb(0x77, 0x83, 0x8C));
    private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x78, 0xA0));
    private static readonly Brush AppliedBrush = new SolidColorBrush(Color.FromRgb(0x22, 0x7A, 0x49));
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xB2, 0x42, 0x3A));
    private static readonly Brush InfoTextBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x4D, 0x5A));

    private string _exePath = string.Empty;

    public MainWindow()
    {
        InitializeComponent();
        _exePath = GameExePatcher.ResolveGameExecutable(AppContext.BaseDirectory);
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var inspection = GameExePatcher.Inspect(_exePath);
        TargetText.Text = $"目标文件：{_exePath}";
        TargetText.ToolTip = _exePath;

        var backupPath = GameExePatcher.GetBackupPath(_exePath);
        PatchInspection? backupInspection = null;
        if (File.Exists(backupPath))
        {
            backupInspection = GameExePatcher.Inspect(backupPath);
            var isValidBackup = backupInspection.State == PatchState.Original;
            BackupText.Text = isValidBackup
                ? "安全备份：已验证 FF4A.exe.rare-drop.bak"
                : "安全备份：现有文件校验失败";
            BackupText.Foreground = isValidBackup ? InfoTextBrush : ErrorBrush;
        }
        else
        {
            BackupText.Text = "安全备份：首次应用时自动创建";
            BackupText.Foreground = InfoTextBrush;
        }

        BackupText.ToolTip = backupPath;

        switch (inspection.State)
        {
            case PatchState.Original:
                var hasInvalidBackup = backupInspection is not null &&
                    backupInspection.State != PatchState.Original;
                SetStatus(
                    hasInvalidBackup ? "当前状态：备份异常" : "当前状态：尚未应用",
                    hasInvalidBackup
                        ? $"现有 FF4A.exe.rare-drop.bak 未通过校验：{backupInspection!.Detail}"
                        : "基础掉落率大于 0 的怪物将必定掉落第 4 个稀有槽；无掉落配置的怪物不受影响。",
                    hasInvalidBackup ? ErrorBrush : ReadyBrush);
                ApplyButton.IsEnabled = !hasInvalidBackup;
                RestoreButton.IsEnabled = false;
                break;

            case PatchState.Patched:
                SetStatus(
                    "当前状态：补丁已应用",
                    "符合掉落资格的怪物会固定掉落第 4 个稀有槽。Rare Band 的加成不再改变结果。",
                    AppliedBrush);
                ApplyButton.IsEnabled = false;
                RestoreButton.IsEnabled = true;
                break;

            case PatchState.Missing:
                SetStatus(
                    "当前状态：未找到游戏程序",
                    "请将补丁程序放到 FF4A.exe 所在的游戏根目录后重新运行。",
                    NeutralBrush);
                ApplyButton.IsEnabled = false;
                RestoreButton.IsEnabled = false;
                break;

            case PatchState.Unsupported:
                SetStatus("当前状态：版本不受支持", inspection.Detail, ErrorBrush);
                ApplyButton.IsEnabled = false;
                RestoreButton.IsEnabled = false;
                break;

            default:
                SetStatus("当前状态：读取失败", inspection.Detail, ErrorBrush);
                ApplyButton.IsEnabled = false;
                RestoreButton.IsEnabled = false;
                break;
        }
    }

    private void SetStatus(string status, string detail, Brush indicatorBrush)
    {
        StatusText.Text = status;
        DetailText.Text = detail;
        StatusIndicator.Fill = indicatorBrush;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var result = GameExePatcher.Apply(_exePath);
            RefreshStatus();

            var backupMessage = result.BackupCreated
                ? "\n已创建安全备份：FF4A.exe.rare-drop.bak"
                : string.Empty;
            MessageBox.Show(
                $"稀有道具 100% 掉落补丁已应用。{backupMessage}",
                "完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            RefreshStatus();
            MessageBox.Show(
                $"应用失败：{ex.Message}\n\n请确认游戏已经关闭。",
                "失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            GameExePatcher.Restore(_exePath);
            RefreshStatus();
            MessageBox.Show(
                "本补丁修改的 11 字节已恢复。其他补丁和汉化内容保持不变。",
                "完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            RefreshStatus();
            MessageBox.Show(
                $"恢复失败：{ex.Message}\n\n请确认游戏已经关闭。",
                "失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
