using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GhostCodeOverlay.Native;
using GhostCodeOverlay.Services;
using Microsoft.Win32;

namespace GhostCodeOverlay;

public partial class CodeEditorWindow : Window
{
    private const long MaxCodeFileBytes = 512 * 1024;

    public string ResultingCode { get; private set; } = string.Empty;
    public string ResultingLabel { get; private set; } = "custom.code";
    private readonly DispatcherTimer _shieldWatchdog;
    private bool _suppressPresetEvent;

    public CodeEditorWindow(string currentCode)
    {
        InitializeComponent();

        TitleText.Text = UiStrings.EditorTitle;
        SubtitleText.Text = UiStrings.EditorSubtitle;
        PresetsLabel.Text = UiStrings.EditorPresets;
        OpenFileBtn.Content = UiStrings.EditorOpenFile;
        PasteBtn.Content = UiStrings.EditorPaste;
        ClearBtn.Content = UiStrings.EditorClear;
        HintText.Text = UiStrings.EditorHint;
        CancelBtn.Content = UiStrings.EditorCancel;
        ApplyBtn.Content = UiStrings.EditorApply;

        _suppressPresetEvent = true;
        foreach (var preset in CodePresets.All)
        {
            PresetCombo.Items.Add(preset.Name);
        }
        _suppressPresetEvent = false;

        CodeInputBox.Text = currentCode;
        UpdateCodeStats();

        _shieldWatchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _shieldWatchdog.Tick += (_, _) =>
        {
            var (ok, _, _) = Win32Helper.EnsureCaptureExclusionActive(this);
            if (!ok) Hide();
        };

        Loaded += OnLoaded;
        Closed += (_, _) => _shieldWatchdog.Stop();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32Helper.HideFromAltTab(this);
        var (ok, _, _) = Win32Helper.ApplyCaptureExclusion(this);
        if (!ok) Hide();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Win32Helper.HideFromAltTab(this);
        Win32Helper.ApplyCaptureExclusion(this);
        _shieldWatchdog.Start();
        CodeInputBox.Focus();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ApplyAndClose();
            e.Handled = true;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPresetEvent) return;
        int idx = PresetCombo.SelectedIndex;
        if (idx >= 0 && idx < CodePresets.All.Count)
        {
            CodeInputBox.Text = CodePresets.All[idx].Content;
            ResultingLabel = CodePresets.All[idx].FileHint;
        }
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = UiStrings.OpenFileDialogTitle,
            Filter = UiStrings.OpenFileDialogFilter
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                var info = new FileInfo(dlg.FileName);
                if (info.Length > MaxCodeFileBytes)
                {
                    MessageBox.Show(this, UiStrings.ToastFileTooLarge, UiStrings.EditorTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                byte[] raw = File.ReadAllBytes(dlg.FileName);
                if (raw.Take(Math.Min(raw.Length, 4096)).Any(b => b == 0))
                {
                    MessageBox.Show(this, UiStrings.ToastFileBinary, UiStrings.EditorTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                CodeInputBox.Text = File.ReadAllText(dlg.FileName);
                ResultingLabel = Path.GetFileName(dlg.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"{UiStrings.ToastFileFailed}: {ex.Message}", UiStrings.EditorTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                CodeInputBox.Text = Clipboard.GetText();
                ResultingLabel = "clipboard.code";
            }
        }
        catch { }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        CodeInputBox.Clear();
        CodeInputBox.Focus();
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => ApplyAndClose();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ApplyAndClose()
    {
        ResultingCode = CodeInputBox.Text;
        DialogResult = true;
        Close();
    }

    private void CodeInputBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateCodeStats();

    private void UpdateCodeStats()
    {
        string txt = CodeInputBox.Text ?? string.Empty;
        int lines = string.IsNullOrEmpty(txt) ? 0 : txt.Count(c => c == '\n') + 1;
        StatsText.Text = UiStrings.EditorStats(lines, txt.Length);
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        Height = Math.Max(MinHeight, Height + e.VerticalChange);
    }
}
